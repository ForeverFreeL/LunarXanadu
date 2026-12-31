// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Program.cs
// 主要职责：Web API 应用入口与组合根（Composition Root）。
//   1. 读取并校验各业务模块配置节，将配置对象注册为单例供各层注入；
//   2. 注册控制器、模型验证错误格式、Swagger（加载三套程序集 XML 注释）、SignalR、CORS、
//      健康检查、限流策略、JWT 认证与授权、HTTP 客户端及全部应用/基础设施服务；
//   3. 配置 JWT 事件：支持 SignalR 查询参数取令牌、按租户声明设置租户上下文、校验在线会话有效性，
//      并统一以 JSON 返回 401/429；
//   4. 构建应用后执行数据库迁移/种子数据初始化与启用插件加载；
//   5. 按固定顺序挂载中间件管道（TraceId → 异常处理 → 安全响应头 → CORS → 限流 → 认证 →
//      租户上下文 → API Key → 授权），并映射控制器、SignalR 通知中心和健康检查端点；
//   6. 注册后台任务队列/消费者、定时任务调度器、RabbitMQ 与 MQTT 消费者等托管服务。
// ------------------------------------------------------------
using System.Text;
using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.SignalR;
using Microsoft.IdentityModel.Tokens;
using LunarXanadu.Api.BackgroundServices;
using LunarXanadu.Api.Filters;
using LunarXanadu.Api.Hubs;
using LunarXanadu.Api.Middleware;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Infrastructure.Cache;
using LunarXanadu.Infrastructure.Clients;
using LunarXanadu.Infrastructure.Data;
using LunarXanadu.Infrastructure.Security;
using SqlSugar;
using StackExchange.Redis;
using CacheService = LunarXanadu.Core.Abstractions.ICacheService;

var builder = WebApplication.CreateBuilder(args);

// 如配置了 Urls 则显式指定监听地址，覆盖默认的 localhost:5000/5001 绑定。
var configuredUrls = builder.Configuration["Urls"];
if (!string.IsNullOrWhiteSpace(configuredUrls))
{
    builder.WebHost.UseUrls(configuredUrls);
}

// 逐项读取 Jwt 配置并提供默认值，供令牌签发与 JwtBearer 验证共用同一份配置对象。
var jwtSection = builder.Configuration.GetSection("Jwt");
var jwtSettings = new JwtSettings
{
    Issuer = jwtSection["Issuer"] ?? "LunarXanadu",
    Audience = jwtSection["Audience"] ?? "LunarXanadu.Client",
    SecretKey = jwtSection["SecretKey"] ?? string.Empty,
    AccessTokenMinutes = int.TryParse(jwtSection["AccessTokenMinutes"], out var accessMinutes) ? accessMinutes : 120,
    RefreshTokenDays = int.TryParse(jwtSection["RefreshTokenDays"], out var refreshDays) ? refreshDays : 7
};

// HMAC-SHA256 对称密钥至少需要 32 字节（256 位），启动时即失败可避免运行期签发弱令牌。
if (Encoding.UTF8.GetByteCount(jwtSettings.SecretKey) < 32)
{
    throw new InvalidOperationException("Jwt:SecretKey 长度不足，至少需要 32 字节。");
}

// 安全策略与文件存储配置；文件存储的相对根路径在启动时转换为基于内容根的绝对路径，
// 避免工作目录变化导致上传文件定位不一致。
var securitySettings = builder.Configuration.GetSection("Security").Get<SecuritySettings>() ?? new SecuritySettings();
var fileStorageSection = builder.Configuration.GetSection("FileStorage");
var fileStorageSettings = new FileStorageSettings
{
    RootPath = fileStorageSection["RootPath"] ?? "Data/uploads",
    MaxSizeMb = long.TryParse(fileStorageSection["MaxSizeMb"], out var maxSizeMb) ? maxSizeMb : 10,
    Provider = fileStorageSection["Provider"] ?? "Local",
    MinioEndpoint = fileStorageSection["MinioEndpoint"] ?? "http://localhost:9000",
    MinioAccessKey = fileStorageSection["MinioAccessKey"] ?? "minioadmin",
    MinioSecretKey = fileStorageSection["MinioSecretKey"] ?? "minioadmin",
    MinioBucket = fileStorageSection["MinioBucket"] ?? "lunarxanadu",
    MinioUseSsl = bool.TryParse(fileStorageSection["MinioUseSsl"], out var minioSsl) && minioSsl,
    AllowedExtensions = fileStorageSection.GetSection("AllowedExtensions").Get<string[]>() ?? new FileStorageSettings().AllowedExtensions
};
if (!Path.IsPathRooted(fileStorageSettings.RootPath))
{
    fileStorageSettings.RootPath = Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, fileStorageSettings.RootPath));
}

// 缓存与远程 HTTP 出站配置：BaseAddress 必须为绝对 URI，避免运行时才暴露配置错误。
var cacheSettings = builder.Configuration.GetSection("Cache").Get<CacheSettings>() ?? new CacheSettings();
var remoteHttpSettings = builder.Configuration.GetSection("RemoteHttp").Get<RemoteHttpSettings>() ?? new RemoteHttpSettings();
if (string.IsNullOrWhiteSpace(remoteHttpSettings.BaseAddress)
    || !Uri.TryCreate(remoteHttpSettings.BaseAddress, UriKind.Absolute, out _))
{
    throw new InvalidOperationException("RemoteHttp:BaseAddress 必须是有效的绝对地址。");
}

if (remoteHttpSettings.AllowedHosts is null)
{
    remoteHttpSettings.AllowedHosts = new RemoteHttpSettings().AllowedHosts;
}

// 雪花 ID 与代码生成配置；代码生成输出目录的相对路径统一解析到内容根下，便于部署后定位产物。
var snowflakeSettings = builder.Configuration.GetSection("Snowflake").Get<SnowflakeSettings>() ?? new SnowflakeSettings();
var codeGenSettings = builder.Configuration.GetSection("CodeGen").Get<CodeGenSettings>() ?? new CodeGenSettings();
if (!Path.IsPathRooted(codeGenSettings.OutputPath))
{
    codeGenSettings.OutputPath = Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, codeGenSettings.OutputPath));
}

// 日志归档与数据库备份的输出目录同样解析为绝对路径，防止因进程工作目录不同写入错误位置。
var emailSettings = builder.Configuration.GetSection("Email").Get<EmailSettings>() ?? new EmailSettings();
var logArchiveSettings = builder.Configuration.GetSection("LogArchive").Get<LogArchiveSettings>() ?? new LogArchiveSettings();
if (!Path.IsPathRooted(logArchiveSettings.OutputPath))
{
    logArchiveSettings.OutputPath = Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, logArchiveSettings.OutputPath));
}

var backupSettings = builder.Configuration.GetSection("Backup").Get<BackupSettings>() ?? new BackupSettings();
if (!Path.IsPathRooted(backupSettings.OutputPath))
{
    backupSettings.OutputPath = Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, backupSettings.OutputPath));
}

// 读取各外部集成/第三方能力配置节；缺失时回退为各配置类型的默认值，使对应功能默认关闭或使用本地默认参数。
var rabbitMqSettings = builder.Configuration.GetSection("RabbitMQ").Get<RabbitMqSettings>() ?? new RabbitMqSettings();
var elasticsearchSettings = builder.Configuration.GetSection("Elasticsearch").Get<ElasticsearchSettings>() ?? new ElasticsearchSettings();
var smsSettings = builder.Configuration.GetSection("Sms").Get<SmsSettings>() ?? new SmsSettings();
var oauthSettings = builder.Configuration.GetSection("OAuth").Get<OAuthSettings>() ?? new OAuthSettings();
var robotNotifySettings = builder.Configuration.GetSection("RobotNotify").Get<RobotNotifySettings>() ?? new RobotNotifySettings();
var paymentSettings = builder.Configuration.GetSection("Payment").Get<PaymentSettings>() ?? new PaymentSettings();
var wechatSettings = builder.Configuration.GetSection("WeChat").Get<WeChatSettings>() ?? new WeChatSettings();
var mqttSettings = builder.Configuration.GetSection("Mqtt").Get<MqttSettings>() ?? new MqttSettings();
var k3CloudSettings = builder.Configuration.GetSection("K3Cloud").Get<K3CloudSettings>() ?? new K3CloudSettings();
var reZeroSettings = builder.Configuration.GetSection("ReZero").Get<ReZeroSettings>() ?? new ReZeroSettings();
var shardingSettings = builder.Configuration.GetSection("Sharding").Get<ShardingSettings>() ?? new ShardingSettings();
var qrLoginSettings = builder.Configuration.GetSection("QrLogin").Get<QrLoginSettings>() ?? new QrLoginSettings();
var ldapSettings = builder.Configuration.GetSection("Ldap").Get<LdapSettings>() ?? new LdapSettings();
var dingTalkSettings = builder.Configuration.GetSection("DingTalk").Get<DingTalkSettings>() ?? new DingTalkSettings();
var weComSettings = builder.Configuration.GetSection("WeCom").Get<WeComSettings>() ?? new WeComSettings();
var pluginsSettings = builder.Configuration.GetSection("Plugins").Get<PluginsSettings>() ?? new PluginsSettings();
var pdfSettings = builder.Configuration.GetSection("Pdf").Get<PdfSettings>() ?? new PdfSettings();

// 配置对象不可变且被多个请求共享，统一注册为单例，避免重复绑定配置节。
builder.Services.AddSingleton(jwtSettings);
builder.Services.AddSingleton(securitySettings);
builder.Services.AddSingleton(fileStorageSettings);
builder.Services.AddSingleton(cacheSettings);
builder.Services.AddSingleton(remoteHttpSettings);
builder.Services.AddSingleton(snowflakeSettings);
builder.Services.AddSingleton(codeGenSettings);
builder.Services.AddSingleton(emailSettings);
builder.Services.AddSingleton(logArchiveSettings);
builder.Services.AddSingleton(backupSettings);
builder.Services.AddSingleton(rabbitMqSettings);
builder.Services.AddSingleton(elasticsearchSettings);
builder.Services.AddSingleton(smsSettings);
builder.Services.AddSingleton(oauthSettings);
builder.Services.AddSingleton(robotNotifySettings);
builder.Services.AddSingleton(paymentSettings);
builder.Services.AddSingleton(wechatSettings);
builder.Services.AddSingleton(mqttSettings);
builder.Services.AddSingleton(k3CloudSettings);
builder.Services.AddSingleton(reZeroSettings);
builder.Services.AddSingleton(shardingSettings);
builder.Services.AddSingleton(qrLoginSettings);
builder.Services.AddSingleton(ldapSettings);
builder.Services.AddSingleton(dingTalkSettings);
builder.Services.AddSingleton(weComSettings);
builder.Services.AddSingleton(pluginsSettings);
builder.Services.AddSingleton(pdfSettings);
// 注册 MVC 控制器并全局挂载 TraceId 结果过滤器，为每个响应回写链路追踪标识。
builder.Services.AddControllers(options =>
{
    options.Filters.Add<TraceIdResultFilter>();
});

// 统一模型验证失败响应：把 DataAnnotations 校验错误包装为 ApiResult 结构，前端无需分别解析 ProblemDetails。
builder.Services.Configure<ApiBehaviorOptions>(options =>
{
    options.InvalidModelStateResponseFactory = context =>
    {
        var errors = context.ModelState
            .Where(kv => kv.Value?.Errors.Count > 0)
            .SelectMany(kv => kv.Value!.Errors.Select(e =>
                string.IsNullOrWhiteSpace(e.ErrorMessage) ? "参数格式不正确" : e.ErrorMessage))
            .ToList();

        var message = errors.FirstOrDefault() ?? "参数校验失败";
        return new BadRequestObjectResult(ApiResult<object?>.Fail(400, message));
    };
});

// Swagger 接口文档：依次尝试加载 Api/Core/Application 三个程序集的 XML 文档，
// 使控制器、DTO 与枚举在文档页面展示中文业务说明；文件不存在时静默跳过以兼容未开启文档生成的构建。
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    // 加载各程序集生成的 XML 注释文件，使 Swagger 页面展示控制器与数据模型的注释说明
    foreach (var xmlName in new[] { "LunarXanadu.Api.xml", "LunarXanadu.Core.xml", "LunarXanadu.Application.xml" })
    {
        var xmlPath = System.IO.Path.Combine(AppContext.BaseDirectory, xmlName);
        if (System.IO.File.Exists(xmlPath))
        {
            options.IncludeXmlComments(xmlPath, includeControllerXmlComments: true);
        }
    }
});
// SignalR 实时通知中心、HttpContext 访问器与跨域策略；未配置允许来源时仅放行本地前端开发端口。
builder.Services.AddSignalR();
builder.Services.AddHttpContextAccessor();
builder.Services.AddCors(options =>
{
    var origins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? ["http://localhost:5173"];
    options.AddPolicy("Default", policy => policy
        .WithOrigins(origins)
        .AllowAnyHeader()
        .AllowAnyMethod());
});

// 基础设施核心服务注册。SqlSugar 客户端与当前用户绑定请求作用域，避免跨请求复用连接或身份；
// 密码哈希、令牌签发、对象映射与雪花 ID 生成器无请求状态，注册为单例以复用实例。
builder.Services.AddScoped<ISqlSugarClient>(SqlSugarSetup.Create);
builder.Services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
builder.Services.AddSingleton<ITokenService, JwtTokenService>();
builder.Services.AddScoped<ICurrentUser, HttpContextCurrentUser>();
builder.Services.AddSingleton<IObjectMapper, ObjectMapper>();
builder.Services.AddSingleton<ISnowflakeIdGenerator>(_ => new SnowflakeIdGenerator(snowflakeSettings));
// 租户目录：读取主库租户清单、跨库按账号检索用户并按租户创建 SqlSugar 客户端，登录解析与账号唯一性校验共用。
builder.Services.AddSingleton<ITenantDirectory, TenantDirectory>();

// 缓存提供者在启动时按 Cache:Provider 二选一：Redis 模式注册共享连接复用器（AbortOnConnectFail=false
// 允许启动时 Redis 暂不可用而不直接崩溃），否则使用本地内存缓存。
if (string.Equals(cacheSettings.Provider, "Redis", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddSingleton<IConnectionMultiplexer>(_ =>
    {
        var options = ConfigurationOptions.Parse(cacheSettings.RedisConfiguration);
        options.AbortOnConnectFail = false;
        return ConnectionMultiplexer.Connect(options);
    });
    builder.Services.AddSingleton<CacheService, RedisCacheService>();
}
else
{
    builder.Services.AddSingleton<CacheService, MemoryCacheService>();
}

// 远程 HTTP 客户端使用 IHttpClientFactory 管理连接池与生命周期，超时时间限制在 1~120 秒防止配置异常。
builder.Services.AddHttpClient<IHttpClientService, RemoteHttpClient>(client =>
{
    client.BaseAddress = new Uri(remoteHttpSettings.BaseAddress);
    client.Timeout = TimeSpan.FromSeconds(Math.Clamp(remoteHttpSettings.TimeoutSeconds, 1, 120));
});

// 应用业务服务注册：绝大多数服务依赖请求级 SqlSugar 客户端或当前用户上下文，使用 Scoped；
// 无状态工具类（如 Excel 导出、插件运行时、服务器监控）注册为 Singleton 以减少重复初始化开销。
builder.Services.AddSingleton<ExcelService>();
builder.Services.AddScoped<PermissionService>();
builder.Services.AddScoped<CaptchaService>();
builder.Services.AddScoped<LogService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<LoginTenantResolver>();
builder.Services.AddScoped<AccountUniquenessService>();
builder.Services.AddScoped<TenantMenuScopeService>();
builder.Services.AddScoped<LoginQrService>();
builder.Services.AddScoped<LdapService>();
builder.Services.AddScoped<ContactsService>();
builder.Services.AddScoped<DbViewService>();
builder.Services.AddScoped<ApiJsonService>();
builder.Services.AddScoped<PdfService>();
// 插件任务处理器目录为单例：PluginRuntimeService 加载/卸载插件时登记/移除插件任务处理器，
// 供 TaskHandlerRegistry 合并到定时任务与后台任务的处理器列表。
builder.Services.AddSingleton<PluginTaskHandlerCatalog>();
builder.Services.AddSingleton<PluginRuntimeService>();
builder.Services.AddScoped<DataScopeService>();
builder.Services.AddScoped<UserService>();
builder.Services.AddScoped<RoleService>();
builder.Services.AddScoped<MenuCodeRuleService>();
builder.Services.AddScoped<MenuService>();
builder.Services.AddScoped<OrgService>();
builder.Services.AddScoped<PositionService>();
builder.Services.AddScoped<FileService>();
builder.Services.AddScoped<DictService>();
builder.Services.AddScoped<ConfigService>();
builder.Services.AddScoped<DashboardService>();
builder.Services.AddScoped<CodeGenService>();
builder.Services.AddScoped<OnlineSessionService>();
builder.Services.AddScoped<LoginIpBlacklistService>();
builder.Services.AddScoped<NoticeService>();
builder.Services.AddScoped<MessageService>();
builder.Services.AddScoped<SensitiveWordService>();
builder.Services.AddScoped<ToolService>();
builder.Services.AddScoped<DomainEventService>();
builder.Services.AddScoped<EmailService>();
builder.Services.AddScoped<EmailTemplateService>();
builder.Services.AddScoped<IpLocationService>();
builder.Services.AddScoped<LogArchiveService>();
builder.Services.AddScoped<BackupService>();
builder.Services.AddScoped<IFileStorageProvider, DynamicFileStorageProvider>();
builder.Services.AddScoped<TenantService>();
builder.Services.AddScoped<PluginService>();
builder.Services.AddScoped<IntegrationConfigService>();
builder.Services.AddScoped<TotpService>();
builder.Services.AddScoped<SmsService>();
builder.Services.AddScoped<OAuthService>();
builder.Services.AddScoped<RobotNotifyService>();
builder.Services.AddScoped<ApprovalService>();
builder.Services.AddScoped<FormService>();
builder.Services.AddScoped<PrintDataSourceService>();
builder.Services.AddScoped<PrintTemplateService>();
builder.Services.AddScoped<WechatService>();
builder.Services.AddScoped<PaymentService>();
builder.Services.AddScoped<MqttService>();
builder.Services.AddScoped<ScreenService>();
builder.Services.AddScoped<K3CloudService>();
builder.Services.AddScoped<ReZeroService>();
builder.Services.AddScoped<ApiKeyService>();
builder.Services.AddScoped<PluginMarketService>();
// 消息与事件基础设施：RabbitMQ 发布器、事件总线为单例；领域事件处理器按事件类型注册为 Scoped，
// 供 InMemoryEventBus 通过 GetServices<IEventHandler<TEvent>> 解析。后台任务队列为进程内单例，
// 多个任务处理器以同一接口注册，BackgroundTaskService 按任务类型键选择具体处理器执行。
builder.Services.AddSingleton<RabbitMqEventPublisher>();
builder.Services.AddScoped<ElasticsearchService>();
builder.Services.AddSingleton<IEventBus, InMemoryEventBus>();
builder.Services.AddScoped<IEventHandler<LoginSucceededEvent>, LoginSucceededEventHandler>();
builder.Services.AddSingleton<ServerMonitorService>();
builder.Services.AddSingleton<IBackgroundTaskQueue, BackgroundTaskQueue>();
builder.Services.AddScoped<ITaskHandler, NoopTaskHandler>();
builder.Services.AddScoped<ITaskHandler, CleanupOnlineSessionsHandler>();
builder.Services.AddScoped<ITaskHandler, CleanupFinishedTasksHandler>();
builder.Services.AddScoped<ITaskHandler, SimulateErrorTaskHandler>();
builder.Services.AddScoped<ITaskHandler, SendEmailTaskHandler>();
builder.Services.AddScoped<ITaskHandler, SendEmailTemplateTaskHandler>();
// 配置化通用任务处理器：HTTP 请求、SQL 执行、多步骤编排、插件动作调用与本地命令执行，配合字段 Schema 实现无代码配置。
builder.Services.AddScoped<ITaskHandler, HttpRequestTaskHandler>();
builder.Services.AddScoped<ITaskHandler, SqlTaskHandler>();
builder.Services.AddScoped<ITaskHandler, WorkflowTaskHandler>();
builder.Services.AddScoped<ITaskHandler, PluginTaskHandler>();
builder.Services.AddScoped<ITaskHandler, ShellCommandTaskHandler>();
// 任务处理器注册表、权限/参数守卫、自定义处理器服务与运行支撑服务（安全开关、密钥解析）均为 Scoped，跟随请求或任务作用域。
builder.Services.AddScoped<TaskHandlerRegistry>();
// 后台任务取消令牌注册表为单例，确保取消接口与后台任务执行线程共享同一任务的取消源。
builder.Services.AddSingleton<BackgroundTaskCancellationRegistry>();
builder.Services.AddScoped<CustomJobHandlerService>();
builder.Services.AddScoped<TaskHandlerGuardService>();
builder.Services.AddScoped<JobSecuritySettingsService>();
builder.Services.AddScoped<TaskSecretService>();
builder.Services.AddScoped<BackgroundTaskService>();
builder.Services.AddScoped<JobService>();
// 托管后台服务随应用宿主启动/优雅停止：任务队列消费者、定时任务调度、RabbitMQ 与 MQTT 消费者。
builder.Services.AddHostedService<BackgroundTaskWorker>();
builder.Services.AddHostedService<JobSchedulerHostedService>();
builder.Services.AddHostedService<RabbitMqConsumerHostedService>();
builder.Services.AddHostedService<MqttConsumerHostedService>();
// SignalR 用户标识映射与实时通知器，使推送消息可定向到具体登录用户。
builder.Services.AddSingleton<IUserIdProvider, SubUserIdProvider>();
builder.Services.AddSingleton<IRealtimeNotifier, SignalRRealtimeNotifier>();

// 限流：登录接口按客户端 IP 做固定窗口限流，触发限制时统一返回 429 与 ApiResult JSON 结构。
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, token) =>
    {
        context.HttpContext.Response.ContentType = "application/json; charset=utf-8";
        var result = ApiResult<object?>.Fail(429, "请求过于频繁，请稍后再试");
        result.TraceId = context.HttpContext.TraceIdentifier;
        await context.HttpContext.Response.WriteAsJsonAsync(result, new JsonSerializerOptions(JsonSerializerDefaults.Web), token);
    };
    // 以远程 IP 为分区键独立计数，队列长度设为 0 使超限请求立即被拒绝而非排队等待；
    // PermitLimit 与窗口秒数至少为 1，防止配置为 0 导致所有登录请求被拒绝。
    options.AddPolicy("LoginRateLimit", context =>
    {
        var partitionKey = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter(partitionKey, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = Math.Max(1, securitySettings.RateLimit.LoginPermitLimit),
            Window = TimeSpan.FromSeconds(Math.Max(1, securitySettings.RateLimit.WindowSeconds)),
            QueueLimit = 0,
            AutoReplenishment = true
        });
    });
});

// JWT 认证：校验签发者、受众、签名密钥与有效期，并关闭默认入站声明映射以保留原始声明名（如 tid、sid）。
// 令牌有效时恢复租户上下文并校验在线会话；质询失败时统一返回 401 JSON 而非空响应体。
var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings.SecretKey));
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtSettings.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtSettings.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = signingKey,
            ValidateLifetime = true,
            // 允许 30 秒时钟偏差，容忍服务端与客户端/认证节点之间的微小时间误差。
            ClockSkew = TimeSpan.FromSeconds(30)
        };
        options.Events = new JwtBearerEvents
        {
            // 令牌提取事件：默认读取 Authorization: Bearer 头，额外兼容 SignalR 通过查询串传令牌。
            OnMessageReceived = context =>
            {
                // SignalR WebSocket 握手无法携带 Authorization 请求头，支持从 access_token 查询参数获取令牌。
                var accessToken = context.Request.Query["access_token"].ToString();
                if (!string.IsNullOrWhiteSpace(accessToken)
                    && context.HttpContext.Request.Path.StartsWithSegments("/hubs/notifications"))
                {
                    context.Token = accessToken;
                }

                return Task.CompletedTask;
            },
            OnTokenValidated = async context =>
            {
                // 按令牌租户声明设置租户上下文，确保独立库租户的会话校验与后续请求均路由到对应数据库。
                if (long.TryParse(context.Principal?.FindFirst("tid")?.Value, out var tokenTenantId) && tokenTenantId > 0)
                {
                    TenantContext.Set(tokenTenantId);
                }
                // 会话被登出、修改密码或强制下线后，立即拒绝其 Access Token。
                // 使用独立 DI 作用域解析 OnlineSessionService，避免在请求作用域提前创建 ISqlSugarClient：
                // 此时租户上下文仍是令牌 tid，而超级管理员可能随后通过 X-Tenant-Id 切换目标租户，
                // 若提前固定请求级数据库连接，跨独立库租户的后续操作会错误连接主库。
                var sid = context.Principal?.FindFirst("sid")?.Value;
                using var sessionScope = context.HttpContext.RequestServices.CreateScope();
                var onlineSessionService = sessionScope.ServiceProvider.GetRequiredService<OnlineSessionService>();
                if (!await onlineSessionService.IsSessionActiveAsync(sid))
                {
                    context.Fail("登录已失效，请重新登录");
                }
            },
            // 认证质询事件：接管默认的 401 质询流程，改为输出统一 ApiResult JSON 并携带 TraceId。
            OnChallenge = async context =>
            {
                context.HandleResponse();
                if (!context.Response.HasStarted)
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    context.Response.ContentType = "application/json; charset=utf-8";
                    var result = ApiResult<object?>.Fail(401, "未登录或登录已过期");
                    result.TraceId = context.HttpContext.TraceIdentifier;
                    await context.Response.WriteAsJsonAsync(result, new JsonSerializerOptions(JsonSerializerDefaults.Web));
                }
            }
        };
    });
builder.Services.AddAuthorization();

var app = builder.Build();

// 启动初始化：先执行数据库结构迁移/种子数据，再加载已启用的插件程序集，
// 确保后续托管服务与请求处理时表结构和插件扩展均已就绪。
await DbInitializer.InitializeAsync(app.Services);
await app.Services.GetRequiredService<PluginRuntimeService>().LoadEnabledAsync();

// 中间件管道顺序至关重要：
// 1) TraceId 最外层，保证异常处理与后续日志都能拿到同一链路标识；
// 2) 异常处理紧邻其后，统一捕获下游所有未处理异常并输出标准错误响应；
// 3) 安全响应头作用于所有响应（含错误页）；
// 4) CORS 需在限流/认证之前，保证预检请求与跨域错误响应带上正确头部；
// 5) 限流在认证之前，避免被限流请求消耗数据库/会话校验资源；
// 6) 认证解析身份后，租户上下文中间件根据已认证用户/令牌初始化租户路由；
// 7) API Key 认证作为 JWT 之外的第二认证方式，在授权前补齐身份；
// 8) 授权必须位于认证与身份补充之后，才能基于完整身份做策略判定。
app.UseMiddleware<TraceIdMiddleware>();
app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseCors("Default");
app.UseRateLimiter();
app.UseAuthentication();
app.UseMiddleware<TenantContextMiddleware>();
// 登录 IP 黑名单拦截位于租户上下文之后、授权之前：使用当前租户数据库判定并阻止黑名单 IP 登录与刷新令牌。
app.UseMiddleware<LoginIpBlacklistMiddleware>();
app.UseMiddleware<ApiKeyAuthMiddleware>();
app.UseAuthorization();

// Swagger 仅在非生产环境开放，或生产环境显式配置 Swagger:Enabled=true 时开启，避免泄露接口细节。
var swaggerEnabled = !app.Environment.IsProduction() || app.Configuration.GetValue("Swagger:Enabled", false);
if (swaggerEnabled)
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "LunarXanadu API v1");
        options.RoutePrefix = "swagger";
    });
}
// 映射控制器路由、SignalR 实时通知集线器与轻量健康检查端点；健康检查无需认证，供探针快速判定进程存活。
app.MapControllers();
app.MapHub<NotificationHub>("/hubs/notifications");
app.MapGet("/health", () => Results.Ok(new
{
    status = "healthy",
    application = "LunarXanadu",
    timestamp = DateTimeOffset.UtcNow
}));

// 启动 Kestrel 并阻塞直到进程收到停止信号，随后由宿主优雅停止各 BackgroundService。
app.Run();
