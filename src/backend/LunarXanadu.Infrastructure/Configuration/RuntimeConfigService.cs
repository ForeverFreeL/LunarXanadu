// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Infrastructure/Configuration/RuntimeConfigService.cs
// 主要职责：运行配置中心服务：为前端提供配置节/字段元数据与当前值（敏感项脱敏），保存时校验并热更新内存配置单例，
//           使用 ISecretProtector 加密持久化到 sys_runtime_config，应用启动时应用已保存覆盖并支持恢复部署默认值。
// ------------------------------------------------------------
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Infrastructure.Configuration;

/// <summary>
/// 运行配置中心应用服务：覆盖邮件、短信、支付、微信、OAuth、机器人、MQTT、K3Cloud、ReZero、LDAP、通讯录、
/// 扫码登录、文件存储、RabbitMQ、Elasticsearch、插件、PDF、分表与安全策略等运行期配置；
/// 保存后直接更新已注册的配置单例对象，使依赖这些配置的服务即时读取新值。
/// </summary>
public class RuntimeConfigService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly ISqlSugarClient _db;
    private readonly IServiceProvider _serviceProvider;
    private readonly IConfiguration _configuration;
    private readonly ISecretProtector _secretProtector;
    private readonly ILogger<RuntimeConfigService> _logger;

    /// <summary>注入数据库、服务提供器、配置源、加密器与日志器。</summary>
    public RuntimeConfigService(
        ISqlSugarClient db,
        IServiceProvider serviceProvider,
        IConfiguration configuration,
        ISecretProtector secretProtector,
        ILogger<RuntimeConfigService> logger)
    {
        _db = db;
        _serviceProvider = serviceProvider;
        _configuration = configuration;
        _secretProtector = secretProtector;
        _logger = logger;
    }

    private sealed record FieldDesc(string Key, string Label, string Type, bool Secret = false, string? Help = null, string[]? Options = null);
    private sealed record SectionDesc(string Key, string Title, string Description, Type SettingsType, FieldDesc[] Fields);

    private static FieldDesc F(string key, string label, string type = "string", bool secret = false, string? help = null, params string[] options)
        => new(key, label, type, secret || type == "secret", help, options.Length == 0 ? null : options);

    private static IReadOnlyList<SectionDesc> BuildDescriptors() =>
    [
        new("Email", "邮件服务", "SMTP 真实发送或 Log 模拟发送配置。", typeof(EmailSettings), [
            F("Mode", "发送模式", "select", false, "Log 仅写模拟日志，Smtp 使用下方 SMTP 参数真实投递", "Log", "Smtp"),
            F("Host", "SMTP 主机"), F("Port", "端口", "int"), F("UseSsl", "启用 SSL", "bool"),
            F("UserName", "账号"), F("Password", "密码/授权码", "secret"),
            F("FromAddress", "发件人地址"), F("FromName", "发件人名称"), F("TimeoutSeconds", "超时秒数", "int")]),
        new("Sms", "短信服务", "Log / Http / 阿里云 / 腾讯云短信通道配置。", typeof(SmsSettings), [
            F("Mode", "发送模式", "select", false, "Log 模拟，Http 自定义网关，Aliyun/Tencent 云短信", "Log", "Http", "Aliyun", "Tencent"),
            F("HttpUrl", "HTTP 网关地址"), F("ApiKey", "HTTP ApiKey", "secret"), F("Signature", "默认签名"),
            F("Endpoint", "云短信端点"), F("Region", "区域"), F("AccessKeyId", "阿里云 AccessKeyId"),
            F("AccessKeySecret", "阿里云 AccessKeySecret", "secret"), F("SecretId", "腾讯云 SecretId"),
            F("SecretKey", "腾讯云 SecretKey", "secret"), F("SdkAppId", "腾讯云 SdkAppId"),
            F("SignName", "短信签名", "string", false, "为空时回退默认签名"), F("TemplateCode", "默认模板编码"), F("TemplateId", "腾讯云模板 ID")]),
        new("Payment", "支付渠道", "微信支付与支付宝渠道参数；Mock 仅模拟，Real 使用真实商户参数。", typeof(PaymentSettings), [
            F("Wechat.Enabled", "微信支付启用", "bool"), F("Wechat.Mode", "微信支付模式", "select", false, null, "Mock", "Real"),
            F("Wechat.AppId", "微信 AppId"), F("Wechat.MchId", "微信商户号"), F("Wechat.SerialNo", "微信证书序列号"),
            F("Wechat.PrivateKeyPem", "微信商户私钥 PEM", "textarea", true), F("Wechat.ApiV3Key", "微信 APIv3 密钥", "secret"),
            F("Wechat.PlatformPublicKeyPem", "微信平台公钥 PEM", "textarea", true), F("Wechat.NotifyUrl", "微信回调地址"), F("Wechat.Gateway", "微信网关"),
            F("Alipay.Enabled", "支付宝启用", "bool"), F("Alipay.Mode", "支付宝模式", "select", false, null, "Mock", "Real"),
            F("Alipay.AppId", "支付宝 AppId"), F("Alipay.PrivateKeyPem", "支付宝应用私钥 PEM", "textarea", true),
            F("Alipay.AlipayPublicKeyPem", "支付宝公钥 PEM", "textarea", true), F("Alipay.NotifyUrl", "支付宝回调地址"), F("Alipay.Gateway", "支付宝网关")]),
        new("WeChat", "微信登录", "微信公众号/开放平台登录配置。", typeof(WeChatSettings), [
            F("Enabled", "启用微信登录", "bool"), F("Mode", "模式", "select", false, null, "Mock", "Real"),
            F("AppId", "AppId"), F("AppSecret", "AppSecret", "secret"), F("Token", "验证 Token")]),
        new("OAuth", "第三方 OAuth 登录", "GitHub / Gitee 授权登录配置；启用需同时填写 ClientId 与 ClientSecret。", typeof(OAuthSettings), [
            F("Providers.github.Enabled", "GitHub 启用", "bool"), F("Providers.github.ClientId", "GitHub ClientId"),
            F("Providers.github.ClientSecret", "GitHub ClientSecret", "secret"), F("Providers.github.RedirectUri", "GitHub 回调地址"),
            F("Providers.github.AuthorizeUrl", "GitHub 授权地址"), F("Providers.github.TokenUrl", "GitHub Token 地址"),
            F("Providers.github.UserInfoUrl", "GitHub 用户信息地址"), F("Providers.github.Scope", "GitHub Scope"),
            F("Providers.gitee.Enabled", "Gitee 启用", "bool"), F("Providers.gitee.ClientId", "Gitee ClientId"),
            F("Providers.gitee.ClientSecret", "Gitee ClientSecret", "secret"), F("Providers.gitee.RedirectUri", "Gitee 回调地址"),
            F("Providers.gitee.AuthorizeUrl", "Gitee 授权地址"), F("Providers.gitee.TokenUrl", "Gitee Token 地址"),
            F("Providers.gitee.UserInfoUrl", "Gitee 用户信息地址"), F("Providers.gitee.Scope", "Gitee Scope")]),
        new("RobotNotify", "群机器人通知", "钉钉/企业微信机器人 Webhook 与加签配置。", typeof(RobotNotifySettings), [
            F("Mode", "发送模式", "select", false, null, "Log", "Http"), F("DingTalkWebhook", "钉钉 Webhook", "secret"),
            F("DingTalkSecret", "钉钉加签密钥", "secret"), F("WeComWebhook", "企业微信 Webhook", "secret")]),
        new("Mqtt", "MQTT 集成", "MQTT Broker 连接与主题配置。", typeof(MqttSettings), [
            F("Enabled", "启用 MQTT", "bool"), F("Mode", "模式", "select", false, null, "Log", "Real"),
            F("Host", "Host"), F("Port", "端口", "int"), F("ClientId", "ClientId"), F("Username", "用户名"),
            F("Password", "密码", "secret"), F("PublishTopic", "发布主题"), F("SubscribeTopic", "订阅主题")]),
        new("K3Cloud", "金蝶 K3Cloud", "金蝶云星空 WebAPI 集成配置。", typeof(K3CloudSettings), [
            F("Enabled", "启用 K3Cloud", "bool"), F("Mode", "模式", "select", false, null, "Mock", "Real"),
            F("BaseUrl", "服务地址"), F("AcctId", "账套 ID"), F("UserName", "登录用户名"), F("Password", "登录密码", "secret"),
            F("AppId", "第三方 AppId"), F("AppSecret", "第三方 AppSecret", "secret"), F("Lcid", "语言 LCID", "int")]),
        new("ReZero", "ReZero 报表", "ReZero 报表服务集成配置。", typeof(ReZeroSettings), [
            F("Enabled", "启用 ReZero", "bool"), F("Mode", "模式", "select", false, null, "Mock", "Real"),
            F("BaseUrl", "服务地址"), F("ApiKey", "API Key", "secret"), F("ListPath", "报表列表路径"), F("RenderPath", "报表渲染路径")]),
        new("Ldap", "LDAP / AD 域登录", "域账号登录与自动建本地用户配置。", typeof(LdapSettings), [
            F("Enabled", "启用 LDAP", "bool"), F("Host", "Host"), F("Port", "端口", "int"), F("UseSsl", "启用 SSL", "bool"),
            F("BaseDn", "BaseDn"), F("BindDn", "BindDn"), F("BindPassword", "BindPassword", "secret"),
            F("UserSearchFilter", "用户搜索过滤器"), F("UserDnTemplate", "用户 DN 模板"), F("AutoCreateUser", "自动创建本地用户", "bool")]),
        new("DingTalk", "钉钉通讯录", "钉钉通讯录同步配置。", typeof(DingTalkSettings), [
            F("Enabled", "启用钉钉", "bool"), F("AppKey", "AppKey"), F("AppSecret", "AppSecret", "secret"), F("BaseUrl", "API 基地址")]),
        new("WeCom", "企业微信通讯录", "企业微信通讯录同步配置。", typeof(WeComSettings), [
            F("Enabled", "启用企业微信", "bool"), F("CorpId", "CorpId"), F("Secret", "Secret", "secret"), F("AgentId", "AgentId"), F("BaseUrl", "API 基地址")]),
        new("QrLogin", "扫码登录", "扫码登录二维码确认页地址与有效期。", typeof(QrLoginSettings), [
            F("ConfirmBaseUrl", "确认页地址"), F("ExpireSeconds", "二维码有效期秒数", "int")]),
        new("FileStorage", "文件存储（兜底）", "文件存储默认配置；平台扩展中的 storage 集成配置在运行时优先覆盖。", typeof(FileStorageSettings), [
            F("RootPath", "本地根目录"), F("MaxSizeMb", "单文件上限 MB", "int"), F("Provider", "提供方", "select", false, null, "Local", "Minio"),
            F("MinioEndpoint", "MinIO 地址"), F("MinioAccessKey", "MinIO AccessKey"), F("MinioSecretKey", "MinIO SecretKey", "secret"),
            F("MinioBucket", "MinIO Bucket"), F("MinioUseSsl", "MinIO SSL", "bool")]),
        new("RabbitMQ", "RabbitMQ（兜底）", "领域事件 RabbitMQ 兜底配置；平台扩展中 mq 集成配置优先。", typeof(RabbitMqSettings), [
            F("Enabled", "启用 RabbitMQ", "bool"), F("Host", "Host"), F("Port", "端口", "int"), F("UserName", "用户名"),
            F("Password", "密码", "secret"), F("VirtualHost", "VirtualHost"), F("Exchange", "交换机"), F("Queue", "队列")]),
        new("Elasticsearch", "Elasticsearch（兜底）", "Elasticsearch 检索兜底配置；平台扩展中 elasticsearch 集成配置优先。", typeof(ElasticsearchSettings), [
            F("Enabled", "启用 Elasticsearch", "bool"), F("Url", "服务地址"), F("Index", "索引"), F("UserName", "用户名"),
            F("Password", "密码", "secret"), F("ApiKey", "ApiKey", "secret")]),
        new("Plugins", "外部插件包", "外部插件包安装目录与大小上限。", typeof(PluginsSettings), [
            F("RootPath", "插件根目录"), F("MaxPackageBytes", "单包字节上限", "int")]),
        new("Pdf", "PDF 导出", "服务端 PDF 导出字体路径。", typeof(PdfSettings), [F("FontPath", "中文字体文件路径")]),
        new("Sharding", "领域事件分表", "领域事件是否按月自动分表。", typeof(ShardingSettings), [F("Enabled", "启用按月分表", "bool")]),
        new("Security", "安全策略", "密码策略（复杂度、历史防复用、首次登录强制改密、有效期）、脱敏、在线会话、登录锁定与登录限流策略。", typeof(SecuritySettings), [
            F("Password.ExpireDays", "密码过期天数（0 永不过期）", "int"),
            F("Password.MinLength", "密码最小长度", "int", false, "默认 8，小于 1 按 1 处理"),
            F("Password.RequireUppercase", "必须包含大写字母", "bool"),
            F("Password.RequireLowercase", "必须包含小写字母", "bool"),
            F("Password.RequireDigit", "必须包含数字", "bool"),
            F("Password.RequireSpecialChar", "必须包含特殊字符", "bool"),
            F("Password.HistoryCount", "密码历史防重复次数", "int", false, "默认 5，0 表示关闭历史校验与记录"),
            F("Password.ForceChangeOnFirstLogin", "首次登录/重置后强制改密", "bool", false, "开启后新建用户或重置密码，下次登录将提示强制修改密码"),
            F("Masking.Enabled", "启用敏感字段脱敏", "bool"),
            F("Online.IdleMinutes", "在线空闲超时分钟", "int"), F("Login.MaxFailedAttempts", "最大登录失败次数", "int"),
            F("Login.LockoutMinutes", "锁定时长分钟", "int"), F("Login.CaptchaExpireSeconds", "验证码有效期秒数", "int"),
            F("RateLimit.LoginPermitLimit", "登录限流次数", "int"), F("RateLimit.WindowSeconds", "登录限流窗口秒数", "int")]),
    ];

    /// <summary>获取全部运行配置节及字段元数据与当前值，敏感字段仅返回是否已配置。</summary>
    public List<RuntimeConfigSectionDto> GetSchema()
    {
        var result = new List<RuntimeConfigSectionDto>();
        foreach (var desc in BuildDescriptors())
        {
            var settings = ResolveSettings(desc);
            if (settings is null) continue;
            var node = JsonSerializer.SerializeToNode(settings, desc.SettingsType, JsonOptions) ?? new JsonObject();
            var section = new RuntimeConfigSectionDto { Key = desc.Key, Title = desc.Title, Description = desc.Description };
            foreach (var field in desc.Fields)
            {
                var valueNode = GetNode(node, field.Key);
                var raw = valueNode is null ? string.Empty : NodeToString(valueNode);
                var isConfigured = valueNode is not null && !string.IsNullOrWhiteSpace(raw) && raw != "false" && raw != "0";
                section.Fields.Add(new RuntimeConfigFieldDto
                {
                    Key = field.Key,
                    Label = field.Label,
                    Type = field.Type,
                    Value = field.Secret ? string.Empty : raw,
                    Configured = field.Secret && isConfigured,
                    Placeholder = field.Secret && isConfigured ? "已配置，留空保持不变" : null,
                    Help = field.Help,
                    Options = field.Options?.ToList(),
                    RestartRequired = desc.Key is "Sharding"
                });
            }
            result.Add(section);
        }
        return result;
    }

    /// <summary>保存指定配置节字段值：敏感字段留空保持不变，校验反序列化成功后热更新单例并加密落库。</summary>
    public async Task<RuntimeConfigSectionDto> SaveAsync(string sectionKey, SaveRuntimeConfigRequest request, string account)
    {
        var desc = BuildDescriptors().FirstOrDefault(x => string.Equals(x.Key, sectionKey, StringComparison.OrdinalIgnoreCase))
            ?? throw new BusinessException($"运行配置节不存在：{sectionKey}", 404);
        var settings = ResolveSettings(desc) ?? throw new BusinessException("运行配置未注册");
        var node = JsonSerializer.SerializeToNode(settings, desc.SettingsType, JsonOptions) as JsonObject ?? new JsonObject();
        foreach (var field in desc.Fields)
        {
            if (!request.Values.TryGetValue(field.Key, out var raw) || raw is null) continue;
            if (field.Secret && string.IsNullOrWhiteSpace(raw)) continue;
            SetNode(node, field.Key, ConvertValue(field, raw));
        }
        object? updated;
        try
        {
            updated = JsonSerializer.Deserialize(node.ToJsonString(), desc.SettingsType, JsonOptions);
        }
        catch (Exception ex)
        {
            throw new BusinessException($"配置校验失败：{ex.Message}");
        }
        if (updated is null) throw new BusinessException("配置校验失败");
        CopyProperties(updated, settings);
        var encrypted = _secretProtector.Protect(JsonSerializer.Serialize(settings, desc.SettingsType, JsonOptions));
        var row = await _db.Queryable<SysRuntimeConfig>().Where(x => x.SectionKey == desc.Key && !x.IsDeleted).FirstAsync();
        if (row is null)
        {
            await _db.Insertable(new SysRuntimeConfig { SectionKey = desc.Key, ConfigJson = encrypted, CreateBy = account, CreateTime = DateTime.Now }).ExecuteCommandAsync();
        }
        else
        {
            row.ConfigJson = encrypted;
            row.UpdateBy = account;
            row.UpdateTime = DateTime.Now;
            await _db.Updateable(row).ExecuteCommandAsync();
        }
        return GetSchema().First(x => x.Key == desc.Key);
    }

    /// <summary>重置指定配置节：删除数据库覆盖记录并重新绑定 appsettings/环境变量中的部署默认值。</summary>
    public async Task ResetAsync(string sectionKey, string account)
    {
        var desc = BuildDescriptors().FirstOrDefault(x => string.Equals(x.Key, sectionKey, StringComparison.OrdinalIgnoreCase))
            ?? throw new BusinessException($"运行配置节不存在：{sectionKey}", 404);
        var settings = ResolveSettings(desc) ?? throw new BusinessException("运行配置未注册");
        var section = _configuration.GetSection(desc.Key);
        // 优先读取 appsettings/环境变量基线；若配置节不存在（或绑定结果为空），使用配置类型默认实例恢复代码默认值，
        // 避免重置后内存中的配置单例仍保留旧覆盖值。
        var baseline = section.Exists() ? section.Get(desc.SettingsType) : null;
        baseline ??= Activator.CreateInstance(desc.SettingsType);
        if (baseline is not null) CopyProperties(baseline, settings);
        await _db.Deleteable<SysRuntimeConfig>().Where(x => x.SectionKey == desc.Key).ExecuteCommandAsync();
        _logger.LogInformation("运行配置节 {Section} 已重置为部署默认值 Operator={Account}", desc.Key, account);
    }

    /// <summary>应用启动时加载数据库中已保存的运行配置覆盖并应用到内存配置单例。</summary>
    public async Task ApplyStoredAsync()
    {
        List<SysRuntimeConfig> rows;
        try
        {
            rows = await _db.Queryable<SysRuntimeConfig>().Where(x => !x.IsDeleted).ToListAsync();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "加载运行配置覆盖失败，使用部署默认配置");
            return;
        }
        foreach (var row in rows)
        {
            var desc = BuildDescriptors().FirstOrDefault(x => string.Equals(x.Key, row.SectionKey, StringComparison.OrdinalIgnoreCase));
            if (desc is null) continue;
            try
            {
                var settings = ResolveSettings(desc);
                if (settings is null) continue;
                var json = _secretProtector.Unprotect(row.ConfigJson);
                var loaded = JsonSerializer.Deserialize(json, desc.SettingsType, JsonOptions);
                if (loaded is not null) CopyProperties(loaded, settings);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "应用运行配置节 {Section} 失败，使用部署默认配置", row.SectionKey);
            }
        }
    }

    private object? ResolveSettings(SectionDesc desc) => _serviceProvider.GetService(desc.SettingsType);

    private static JsonNode? GetNode(JsonNode root, string path)
    {
        var current = root;
        foreach (var part in path.Split('.'))
        {
            if (current is not JsonObject obj || !obj.TryGetPropertyValue(part, out var next)) return null;
            current = next;
        }
        return current;
    }

    private static void SetNode(JsonObject root, string path, JsonNode? value)
    {
        var parts = path.Split('.');
        var current = root;
        for (var i = 0; i < parts.Length - 1; i++)
        {
            if (current[parts[i]] is not JsonObject child)
            {
                child = new JsonObject();
                current[parts[i]] = child;
            }
            current = (JsonObject)child!;
        }
        current[parts[^1]] = value;
    }

    private static JsonNode? ConvertValue(FieldDesc field, string? raw)
    {
        if (field.Type == "bool")
        {
            if (!bool.TryParse(raw, out var b)) throw new BusinessException($"字段「{field.Label}」必须为布尔值");
            return JsonValue.Create(b);
        }
        if (field.Type == "int")
        {
            if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)) throw new BusinessException($"字段「{field.Label}」必须为整数");
            return JsonValue.Create(n);
        }
        return JsonValue.Create(raw ?? string.Empty);
    }

    private static string NodeToString(JsonNode node)
    {
        if (node is JsonValue value)
        {
            if (value.TryGetValue<bool>(out var b)) return b ? "true" : "false";
            if (value.TryGetValue<int>(out var i)) return i.ToString(CultureInfo.InvariantCulture);
            if (value.TryGetValue<long>(out var l)) return l.ToString(CultureInfo.InvariantCulture);
            if (value.TryGetValue<string>(out var s)) return s;
            return value.ToJsonString().Trim('"');
        }
        return node.ToJsonString();
    }

    private static void CopyProperties(object source, object target)
    {
        foreach (var prop in target.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!prop.CanRead || !prop.CanWrite) continue;
            prop.SetValue(target, prop.GetValue(source));
        }
    }
}
