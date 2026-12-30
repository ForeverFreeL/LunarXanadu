// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Program.cs（Web API 控制器、中间件、过滤器与后台服务）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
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
using LunarXanadu.Application.Services;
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

var configuredUrls = builder.Configuration["Urls"];
if (!string.IsNullOrWhiteSpace(configuredUrls))
{
    builder.WebHost.UseUrls(configuredUrls);
}

var jwtSection = builder.Configuration.GetSection("Jwt");
var jwtSettings = new JwtSettings
{
    Issuer = jwtSection["Issuer"] ?? "LunarXanadu",
    Audience = jwtSection["Audience"] ?? "LunarXanadu.Client",
    SecretKey = jwtSection["SecretKey"] ?? string.Empty,
    AccessTokenMinutes = int.TryParse(jwtSection["AccessTokenMinutes"], out var accessMinutes) ? accessMinutes : 120,
    RefreshTokenDays = int.TryParse(jwtSection["RefreshTokenDays"], out var refreshDays) ? refreshDays : 7
};

if (Encoding.UTF8.GetByteCount(jwtSettings.SecretKey) < 32)
{
    throw new InvalidOperationException("Jwt:SecretKey 长度不足，至少需要 32 字节。");
}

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

var snowflakeSettings = builder.Configuration.GetSection("Snowflake").Get<SnowflakeSettings>() ?? new SnowflakeSettings();
var codeGenSettings = builder.Configuration.GetSection("CodeGen").Get<CodeGenSettings>() ?? new CodeGenSettings();
if (!Path.IsPathRooted(codeGenSettings.OutputPath))
{
    codeGenSettings.OutputPath = Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, codeGenSettings.OutputPath));
}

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
builder.Services.AddControllers(options =>
{
    options.Filters.Add<TraceIdResultFilter>();
});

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

builder.Services.AddScoped<ISqlSugarClient>(SqlSugarSetup.Create);
builder.Services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
builder.Services.AddSingleton<ITokenService, JwtTokenService>();
builder.Services.AddScoped<ICurrentUser, HttpContextCurrentUser>();
builder.Services.AddSingleton<IObjectMapper, ObjectMapper>();
builder.Services.AddSingleton<ISnowflakeIdGenerator>(_ => new SnowflakeIdGenerator(snowflakeSettings));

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

builder.Services.AddHttpClient<IHttpClientService, RemoteHttpClient>(client =>
{
    client.BaseAddress = new Uri(remoteHttpSettings.BaseAddress);
    client.Timeout = TimeSpan.FromSeconds(Math.Clamp(remoteHttpSettings.TimeoutSeconds, 1, 120));
});

builder.Services.AddSingleton<ExcelService>();
builder.Services.AddScoped<PermissionService>();
builder.Services.AddSingleton<PasswordPolicyService>();
builder.Services.AddScoped<CaptchaService>();
builder.Services.AddScoped<LogService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<TenantMenuScopeService>();
builder.Services.AddScoped<LoginQrService>();
builder.Services.AddScoped<LdapService>();
builder.Services.AddScoped<ContactsService>();
builder.Services.AddScoped<DbViewService>();
builder.Services.AddScoped<ApiJsonService>();
builder.Services.AddScoped<PdfService>();
builder.Services.AddSingleton<PluginRuntimeService>();
builder.Services.AddScoped<DataScopeService>();
builder.Services.AddScoped<UserService>();
builder.Services.AddScoped<RoleService>();
builder.Services.AddScoped<MenuService>();
builder.Services.AddScoped<OrgService>();
builder.Services.AddScoped<PositionService>();
builder.Services.AddScoped<FileService>();
builder.Services.AddScoped<DictService>();
builder.Services.AddScoped<ConfigService>();
builder.Services.AddScoped<DashboardService>();
builder.Services.AddScoped<CodeGenService>();
builder.Services.AddScoped<OnlineSessionService>();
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
builder.Services.AddScoped<DemoDynamicApiService>();
builder.Services.AddScoped<TotpService>();
builder.Services.AddScoped<SmsService>();
builder.Services.AddScoped<OAuthService>();
builder.Services.AddScoped<RobotNotifyService>();
builder.Services.AddScoped<ApprovalService>();
builder.Services.AddScoped<FormService>();
builder.Services.AddScoped<PrintTemplateService>();
builder.Services.AddScoped<WechatService>();
builder.Services.AddScoped<PaymentService>();
builder.Services.AddScoped<MqttService>();
builder.Services.AddScoped<ScreenService>();
builder.Services.AddScoped<K3CloudService>();
builder.Services.AddScoped<ReZeroService>();
builder.Services.AddScoped<ApiKeyService>();
builder.Services.AddScoped<PluginMarketService>();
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
builder.Services.AddScoped<BackgroundTaskService>();
builder.Services.AddScoped<JobService>();
builder.Services.AddHostedService<BackgroundTaskWorker>();
builder.Services.AddHostedService<JobSchedulerHostedService>();
builder.Services.AddHostedService<RabbitMqConsumerHostedService>();
builder.Services.AddHostedService<MqttConsumerHostedService>();
builder.Services.AddSingleton<IUserIdProvider, SubUserIdProvider>();
builder.Services.AddSingleton<IRealtimeNotifier, SignalRRealtimeNotifier>();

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
            ClockSkew = TimeSpan.FromSeconds(30)
        };
        options.Events = new JwtBearerEvents
        {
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
                var sid = context.Principal?.FindFirst("sid")?.Value;
                var onlineSessionService = context.HttpContext.RequestServices.GetRequiredService<OnlineSessionService>();
                if (!await onlineSessionService.IsSessionActiveAsync(sid))
                {
                    context.Fail("登录已失效，请重新登录");
                }
            },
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

await DbInitializer.InitializeAsync(app.Services);
await app.Services.GetRequiredService<PluginRuntimeService>().LoadEnabledAsync();

app.UseMiddleware<TraceIdMiddleware>();
app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseCors("Default");
app.UseRateLimiter();
app.UseAuthentication();
app.UseMiddleware<TenantContextMiddleware>();
app.UseMiddleware<ApiKeyAuthMiddleware>();
app.UseAuthorization();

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
app.MapControllers();
app.MapHub<NotificationHub>("/hubs/notifications");
app.MapGet("/health", () => Results.Ok(new
{
    status = "healthy",
    application = "LunarXanadu",
    timestamp = DateTimeOffset.UtcNow
}));

app.Run();
