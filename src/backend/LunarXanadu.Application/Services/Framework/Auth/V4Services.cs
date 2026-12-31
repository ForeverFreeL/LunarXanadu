// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/Auth/V4Services.cs
// 主要职责：基础安全与通知能力应用服务集合。包含 SmsService（短信配置摘要、发送日志分页与手机号脱敏，
//           按 log/http/aliyun/tencent 模式发送短信并回写成功/失败状态与错误原因，内置阿里云 RPC 签名
//           与腾讯云 TC3-HMAC-SHA256 签名实现）以及 TotpService（基于 RFC 6238 TOTP 的
//           两步验证密钥生成、Base32 编解码、动态码校验、启用/禁用与登录二次验证）。
// ------------------------------------------------------------
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Framework.Auth;

/// <summary>
/// 短信发送与日志服务：读取归一化后的短信通道配置（log/http/aliyun/tencent），分页查询并脱敏展示
/// <c>SysSmsLog</c> 发送记录，以及执行短信发送。发送时先写入一条未成功日志，再按当前模式调用
/// 自定义 HTTP 网关（Bearer 认证）、阿里云短信（RPC 风格 HMAC-SHA1 签名）或腾讯云短信
/// （TC3-HMAC-SHA256 签名）；log 模式仅落库不实际外发。发送后回写成功状态/发送时间或失败状态/
/// 截断后的错误信息并抛业务异常；列表查询按安全配置决定是否对手机号做 PII 脱敏。
/// </summary>
public class SmsService
{
    /// <summary>SqlSugar 数据库客户端：读写短信日志表 SysSmsLog，用于分页查询与发送状态回写。</summary>
    private readonly ISqlSugarClient _db;
    /// <summary>短信配置：模式、HTTP 网关地址与 ApiKey、签名/模板、以及阿里云和腾讯云凭据与 Endpoint/Region。</summary>
    private readonly SmsSettings _settings;
    /// <summary>日志记录器：短信发送失败时记录告警（含手机号与提供方），便于排障。</summary>
    private readonly ILogger<SmsService> _logger;
    /// <summary>安全配置：读取 Masking.Enabled 决定短信日志列表是否对手机号做脱敏显示。</summary>
    private readonly SecuritySettings _securitySettings;

    /// <summary>
    /// 注入数据库客户端、短信配置、日志记录器与安全配置，供配置摘要、日志查询、短信发送与脱敏展示使用。
    /// </summary>
    public SmsService(ISqlSugarClient db, SmsSettings settings, ILogger<SmsService> logger, SecuritySettings securitySettings)
    {
        _db = db;
        _settings = settings;
        _logger = logger;
        _securitySettings = securitySettings;
    }

    /// <summary>
    /// 返回当前短信通道的脱敏配置摘要：包含归一化后的模式（log/http/aliyun/tencent）、
    /// HTTP 网关地址与短信签名，不暴露 ApiKey、AccessKeySecret、SecretKey、SdkAppId 等任何敏感凭据。
    /// </summary>
    public SmsConfigDto GetConfig() => new() { Mode = NormalizeMode(_settings.Mode), HttpUrl = _settings.HttpUrl, Signature = _settings.Signature };

    /// <summary>
    /// 分页查询未删除的短信发送日志，按主键倒序返回 DTO：支持按发送状态（0 未成功、1 成功）筛选，
    /// 关键字模糊匹配手机号、短信内容或模板编码；每条记录的手机号会依据安全配置的 Masking.Enabled
    /// 做掩码脱敏后再返回，分页使用查询对象归一化后的页码和页大小。
    /// </summary>
    public async Task<PageResult<SmsLogDto>> GetPageAsync(SmsLogQuery q)
    {
        var keyword = q.Keyword?.Trim();
        RefAsync<int> total = 0;
        var list = await _db.Queryable<SysSmsLog>()
            .Where(x => !x.IsDeleted)
            .WhereIF(q.Status.HasValue, x => x.Status == q.Status!.Value)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x => x.Phone.Contains(keyword!) || x.Content.Contains(keyword!) || (x.TemplateCode != null && x.TemplateCode.Contains(keyword!)))
            .OrderBy(x => x.Id, OrderByType.Desc).ToPageListAsync(q.NormalizedPageIndex, q.NormalizedPageSize, total);
        return new PageResult<SmsLogDto>
        {
            Items = list.Select(ToListDto).ToList(), Total = total, PageIndex = q.NormalizedPageIndex, PageSize = q.NormalizedPageSize
        };
    }

    /// <summary>
    /// 发送一条短信并记录发送日志：校验手机号为 6 到 20 位纯数字，按配置模式（log/http/aliyun/tencent）处理；
    /// 短信正文自动拼接签名（优先 SignName，其次 Signature）。先以状态 0 落库日志（保证失败也有记录），
    /// log 模式直接视为成功；其他模式调用对应网关，成功则置状态 1 并写发送时间，失败则保存截断到 1000 字符的错误信息、
    /// 记录告警日志并在回写后抛出业务异常。无论成功失败都会更新最后修改人和修改时间；成功返回日志 DTO。
    /// </summary>
    public async Task<SmsLogDto> SendAsync(SendSmsRequest req, string account)
    {
        var phone = req.Phone.Trim();
        // 服务层再次校验手机号格式，防止绕过控制器 DataAnnotations 的直接调用传入非法号码。
        if (!System.Text.RegularExpressions.Regex.IsMatch(phone, @"^\d{6,20}$")) throw new BusinessException("手机号格式不正确");
        var mode = NormalizeMode(_settings.Mode);
        // 优先使用专用签名 SignName，未配置时退回通用 Signature，最终正文带签名落日志以便审计实际发送文案。
        var signName = string.IsNullOrWhiteSpace(_settings.SignName) ? _settings.Signature : _settings.SignName;
        var content = $"{signName}：{req.Content.Trim()}";
        var now = DateTime.Now;
        var entity = new SysSmsLog
        {
            Phone = phone, TemplateCode = req.TemplateCode?.Trim(), Content = content,
            Provider = mode, Status = 0, CreateBy = account, CreateTime = now
        };
        // 先落初始日志再调用外部网关，确保任何后续异常都能保留一条可追踪的失败记录。
        entity.Id = await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
        Exception? error = null;
        if (mode != "log")
        {
            try
            {
                switch (mode)
                {
                    case "http":
                        await SendHttpAsync(phone, entity.TemplateCode, content);
                        break;
                    case "aliyun":
                        await SendAliyunAsync(phone, entity.TemplateCode, req.TemplateParams ?? []);
                        break;
                    case "tencent":
                        await SendTencentAsync(phone, entity.TemplateCode, req.TemplateParams ?? []);
                        break;
                    default:
                        throw new BusinessException($"不支持的短信模式：{_settings.Mode}");
                }
            }
            catch (Exception ex)
            {
                // 捕获网关异常但不在此处提前抛出，先统一回写失败状态和错误信息到日志，再在落库后抛出业务异常。
                error = ex;
            }
        }

        if (error is null)
        {
            entity.Status = 1;
            entity.SentTime = DateTime.Now;
        }
        else
        {
            entity.Status = 0;
            // 错误信息可能包含上游长响应，截断至 1000 字符以适配日志字段并防止存储膨胀。
            entity.Error = error.Message.Length > 1000 ? error.Message[..1000] : error.Message;
            _logger.LogWarning(error, "短信发送失败 Phone={Phone} Provider={Provider}", phone, mode);
        }

        entity.UpdateBy = account;
        entity.UpdateTime = DateTime.Now;
        await _db.Updateable(entity).ExecuteCommandAsync();
        if (error is not null) throw new BusinessException($"短信发送失败：{error.Message}");
        return ToDto(entity);
    }

    /// <summary>
    /// 以自定义 HTTP 短信网关发送短信：校验已配置 <c>Sms:HttpUrl</c>，若配置 ApiKey 则以 Bearer 方式设置
    /// Authorization 头，将 phone、templateCode、content、signature 序列化为 JSON 以 UTF-8 POST 到网关；
    /// 请求超时 10 秒，HTTP 非成功状态码时抛出包含状态码的业务异常。
    /// </summary>
    private async Task SendHttpAsync(string phone, string? templateCode, string content)
    {
        if (string.IsNullOrWhiteSpace(_settings.HttpUrl)) throw new BusinessException("未配置 Sms:HttpUrl");
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        if (!string.IsNullOrWhiteSpace(_settings.ApiKey)) client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _settings.ApiKey);
        var payload = JsonSerializer.Serialize(new { phone, templateCode, content, signature = _settings.Signature });
        using var response = await client.PostAsync(_settings.HttpUrl, new StringContent(payload, Encoding.UTF8, "application/json"));
        if (!response.IsSuccessStatusCode) throw new BusinessException($"短信网关返回 {(int)response.StatusCode}");
    }

    /// <summary>
    /// 通过阿里云短信 SendSms 接口发送短信（RPC 风格、HMAC-SHA1 签名）：校验 AccessKeyId/AccessKeySecret 与
    /// 模板编码（优先请求模板，其次配置 TemplateCode）；模板参数首个映射为 code、其余映射为 param1..paramN 序列化为
    /// TemplateParam JSON。组装排序后的公共与业务参数，按阿里云 RPC 规则构造
    /// POST&amp;%2F&amp;UrlEncode(canonicalQuery) 待签名串，用“AccessKeySecret&amp;”作 HMAC-SHA1 密钥生成 Base64 签名，
    /// 以 application/x-www-form-urlencoded 提交。超时 10 秒；HTTP 失败、返回 JSON 的 Code 不等于 OK 均抛出业务异常并携带错误信息。
    /// </summary>
    private async Task SendAliyunAsync(string phone, string? templateCode, List<string> parameters)
    {
        if (string.IsNullOrWhiteSpace(_settings.AccessKeyId) || string.IsNullOrWhiteSpace(_settings.AccessKeySecret))
            throw new BusinessException("阿里云短信未配置 AccessKeyId / AccessKeySecret");
        var signName = string.IsNullOrWhiteSpace(_settings.SignName) ? _settings.Signature : _settings.SignName;
        var tmplCode = string.IsNullOrWhiteSpace(templateCode) ? _settings.TemplateCode : templateCode;
        if (string.IsNullOrWhiteSpace(tmplCode)) throw new BusinessException("阿里云短信未配置模板编码 TemplateCode");
        // 阿里云短信模板变量约定：第一个参数命名为 code（验证码场景），其余按 param1、param2... 填充。
        var templateParam = new Dictionary<string, string>();
        if (parameters.Count > 0) templateParam["code"] = parameters[0];
        for (var i = 1; i < parameters.Count; i++) templateParam[$"param{i}"] = parameters[i];
        var endpoint = string.IsNullOrWhiteSpace(_settings.Endpoint) ? "https://dysmsapi.aliyuncs.com/" : _settings.Endpoint;
        // SortedDictionary 按 Ordinal 升序保存参数，满足阿里云 RPC 签名对参数名排序的要求。
        var aliyunParams = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["AccessKeyId"] = _settings.AccessKeyId,
            ["Action"] = "SendSms",
            ["Format"] = "JSON",
            ["PhoneNumbers"] = phone,
            ["RegionId"] = string.IsNullOrWhiteSpace(_settings.Region) ? "cn-hangzhou" : _settings.Region,
            ["SignName"] = signName,
            ["SignatureMethod"] = "HMAC-SHA1",
            ["SignatureNonce"] = Guid.NewGuid().ToString("N"),
            ["SignatureVersion"] = "1.0",
            ["TemplateCode"] = tmplCode,
            ["TemplateParam"] = JsonSerializer.Serialize(templateParam),
            ["Timestamp"] = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"),
            ["Version"] = "2017-05-25"
        };
        var canonical = string.Join("&", aliyunParams.Select(kv => $"{AliyunEncode(kv.Key)}={AliyunEncode(kv.Value)}"));
        // 阿里云 RPC 签名：StringToSign = HTTPMethod + "&" + percentEncode("/") + "&" + percentEncode(CanonicalizedQueryString)。
        var stringToSign = "POST&%2F&" + AliyunEncode(canonical);
        using var hmac = new HMACSHA1(Encoding.UTF8.GetBytes(_settings.AccessKeySecret + "&"));
        var signature = Convert.ToBase64String(hmac.ComputeHash(Encoding.UTF8.GetBytes(stringToSign)));
        aliyunParams["Signature"] = signature;
        var body = string.Join("&", aliyunParams.Select(kv => $"{AliyunEncode(kv.Key)}={AliyunEncode(kv.Value)}"));
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        using var response = await client.PostAsync(endpoint, new StringContent(body, Encoding.UTF8, "application/x-www-form-urlencoded"));
        var text = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode) throw new BusinessException($"阿里云短信请求失败：HTTP {(int)response.StatusCode} {text}");
        using var doc = JsonDocument.Parse(text);
        // 阿里云业务成功以响应 JSON 的 Code == "OK" 为准（忽略大小写），HTTP 200 也可能是业务失败。
        var code = doc.RootElement.TryGetProperty("Code", out var codeEl) ? codeEl.GetString() : null;
        if (!string.Equals(code, "OK", StringComparison.OrdinalIgnoreCase))
        {
            var message = doc.RootElement.TryGetProperty("Message", out var msgEl) ? msgEl.GetString() : text;
            throw new BusinessException($"阿里云短信发送失败：{message}");
        }
    }

    /// <summary>
    /// 通过腾讯云短信 SendSms 接口（API 2021-01-11）发送短信：校验 SecretId/SecretKey、SdkAppId 与模板 ID
    /// （优先请求 templateCode，其次配置 TemplateId），手机号不带国际区号时自动补 +86，模板参数原样放入 TemplateParamSet。
    /// 使用 TC3-HMAC-SHA256 规范请求、凭证范围和三级 HMAC 派生签名密钥计算 Authorization 头，同时设置
    /// X-TC-Action/X-TC-Timestamp/X-TC-Version/X-TC-Region 请求头。请求超时 10 秒；校验 HTTP 状态、
    /// Response 结构、Error 对象及 SendStatusSet 首条状态码必须为 Ok，否则抛出业务异常。
    /// </summary>
    private async Task SendTencentAsync(string phone, string? templateCode, List<string> parameters)
    {
        if (string.IsNullOrWhiteSpace(_settings.SecretId) || string.IsNullOrWhiteSpace(_settings.SecretKey))
            throw new BusinessException("腾讯云短信未配置 SecretId / SecretKey");
        if (string.IsNullOrWhiteSpace(_settings.SdkAppId)) throw new BusinessException("腾讯云短信未配置 SdkAppId");
        var signName = string.IsNullOrWhiteSpace(_settings.SignName) ? _settings.Signature : _settings.SignName;
        var templateId = string.IsNullOrWhiteSpace(templateCode) ? _settings.TemplateId : templateCode;
        if (string.IsNullOrWhiteSpace(templateId)) throw new BusinessException("腾讯云短信未配置模板 ID");
        var endpoint = string.IsNullOrWhiteSpace(_settings.Endpoint) ? "https://sms.tencentcloudapi.com" : _settings.Endpoint;
        var host = new Uri(endpoint).Host;
        var payload = JsonSerializer.Serialize(new
        {
            // 腾讯云要求 E.164 格式；若调用方已传入 + 开头号码则保持原样，否则默认按中国大陆 +86 补全。
            PhoneNumberSet = new[] { phone.StartsWith("+") ? phone : "+86" + phone },
            SmsSdkAppId = _settings.SdkAppId,
            SignName = signName,
            TemplateId = templateId,
            TemplateParamSet = parameters
        });
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var date = DateTimeOffset.FromUnixTimeSeconds(timestamp).UtcDateTime.ToString("yyyy-MM-dd");
        var contentType = "application/json; charset=utf-8";
        // TC3 规范请求只签 content-type 与 host 两个头，顺序和格式必须与下方实际请求头完全一致。
        var canonicalHeaders = $"content-type:{contentType}\nhost:{host}\n";
        var signedHeaders = "content-type;host";
        const string canonicalUri = "/";
        const string action = "SendSms";
        const string version = "2021-01-11";
        const string service = "sms";
        var hashedPayload = Sha256Hex(payload);
        var canonicalRequest = $"POST\n{canonicalUri}\n\n{canonicalHeaders}\n{signedHeaders}\n{hashedPayload}";
        var credentialScope = $"{date}/{service}/tc3_request";
        var stringToSign = $"TC3-HMAC-SHA256\n{timestamp}\n{credentialScope}\n{Sha256Hex(canonicalRequest)}";
        // TC3 签名密钥派生链：HMAC("TC3"+SecretKey, date) -> HMAC(., service) -> HMAC(., "tc3_request")，再对 stringToSign 求 HMAC-SHA256。
        var secretDate = HmacSha256Bytes(Encoding.UTF8.GetBytes("TC3" + _settings.SecretKey), date);
        var secretService = HmacSha256Bytes(secretDate, service);
        var secretSigning = HmacSha256Bytes(secretService, "tc3_request");
        var signature = Convert.ToHexString(HmacSha256Bytes(secretSigning, stringToSign)).ToLowerInvariant();
        var authorization = $"TC3-HMAC-SHA256 Credential={_settings.SecretId}/{credentialScope}, SignedHeaders={signedHeaders}, Signature={signature}";
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint) { Content = new StringContent(payload, Encoding.UTF8, "application/json") };
        request.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };
        request.Headers.TryAddWithoutValidation("Authorization", authorization);
        request.Headers.TryAddWithoutValidation("X-TC-Action", action);
        request.Headers.TryAddWithoutValidation("X-TC-Timestamp", timestamp.ToString());
        request.Headers.TryAddWithoutValidation("X-TC-Version", version);
        request.Headers.TryAddWithoutValidation("X-TC-Region", string.IsNullOrWhiteSpace(_settings.Region) ? "ap-guangzhou" : _settings.Region);
        using var response = await client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode) throw new BusinessException($"腾讯云短信请求失败：HTTP {(int)response.StatusCode} {text}");
        using var doc = JsonDocument.Parse(text);
        if (!doc.RootElement.TryGetProperty("Response", out var responseEl)) throw new BusinessException($"腾讯云短信返回异常：{text}");
        // 腾讯云业务错误通常仍在 HTTP 200 的 Response.Error 中返回，需要单独识别并提取 Message。
        if (responseEl.TryGetProperty("Error", out var errEl))
        {
            var msg = errEl.TryGetProperty("Message", out var m) ? m.GetString() : text;
            throw new BusinessException($"腾讯云短信发送失败：{msg}");
        }

        // SendStatusSet 为逐号码发送状态，当前接口单号码发送，首条状态 Code 不是 Ok 即视为失败。
        if (responseEl.TryGetProperty("SendStatusSet", out var setEl) && setEl.ValueKind == JsonValueKind.Array && setEl.GetArrayLength() > 0)
        {
            var first = setEl[0];
            var statusCode = first.TryGetProperty("Code", out var c) ? c.GetString() : null;
            if (!string.Equals(statusCode, "Ok", StringComparison.OrdinalIgnoreCase))
            {
                var msg = first.TryGetProperty("Message", out var m) ? m.GetString() : statusCode;
                throw new BusinessException($"腾讯云短信发送失败：{msg}");
            }
        }
    }

    /// <summary>
    /// 按阿里云 RPC 签名规范对参数名/值做百分号编码：在 Uri.EscapeDataString 基础上将 + 替换为 %20、
    /// * 替换为 %2A、%7E 还原为 ~，满足阿里云 POP 签名要求的 RFC 3986 编码集合。
    /// </summary>
    private static string AliyunEncode(string value)
        => Uri.EscapeDataString(value).Replace("+", "%20").Replace("*", "%2A").Replace("%7E", "~");

    /// <summary>
    /// 计算输入文本 UTF-8 字节的 SHA-256 摘要并输出小写十六进制字符串，用于腾讯云 TC3 签名的负载哈希与规范请求哈希。
    /// </summary>
    private static string Sha256Hex(string text)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();

    /// <summary>
    /// 使用指定密钥对文本 UTF-8 字节计算 HMAC-SHA256 并返回原始字节数组（不编码），
    /// 用于腾讯云 TC3-HMAC-SHA256 的签名密钥派生和最终签名计算。
    /// </summary>
    private static byte[] HmacSha256Bytes(byte[] key, string text)
    {
        using var hmac = new HMACSHA256(key);
        return hmac.ComputeHash(Encoding.UTF8.GetBytes(text));
    }

    /// <summary>
    /// 将短信配置中的 <c>Mode</c> 归一化为白名单模式名：去空白并转小写后识别 http、aliyun、tencent，
    /// null、空值、log 或其他未知值一律返回 log，避免未知配置触发外部短信发送或导致模式判断分支异常。
    /// </summary>
    private static string NormalizeMode(string? mode)
    {
        var value = (mode ?? "Log").Trim().ToLowerInvariant();
        return value switch
        {
            "http" => "http",
            "aliyun" => "aliyun",
            "tencent" => "tencent",
            _ => "log"
        };
    }

    /// <summary>
    /// 将短信日志实体转换为列表 DTO 并按安全配置脱敏：当 <c>SecuritySettings.Masking.Enabled</c> 为 true 时，
    /// 使用 <see cref="PiiMasker.MaskPhone"/> 对手机号做保留首尾的掩码处理；脱敏失败或返回 null 时回退原号码。
    /// 用于后台列表展示，避免完整手机号批量暴露给非必要页面。
    /// </summary>
    private SmsLogDto ToListDto(SysSmsLog x)
    {
        var dto = ToDto(x);
        if (_securitySettings.Masking.Enabled) dto.Phone = PiiMasker.MaskPhone(dto.Phone) ?? dto.Phone;
        return dto;
    }

    /// <summary>
    /// 将短信日志实体映射为 DTO，完整包含主键、手机号（原文）、模板编码、带签名正文、通道提供方、
    /// 发送状态（0 未成功/1 成功）、失败原因、发送时间及创建人/创建时间；不做脱敏，供发送结果回传使用。
    /// </summary>
    private static SmsLogDto ToDto(SysSmsLog x) => new()
    {
        Id = x.Id, Phone = x.Phone, TemplateCode = x.TemplateCode, Content = x.Content, Provider = x.Provider,
        Status = x.Status, Error = x.Error, SentTime = x.SentTime, CreateBy = x.CreateBy, CreateTime = x.CreateTime
    };
}

/// <summary>
/// 基于 TOTP（RFC 6238，SHA1、6 位、30 秒步长）的两步验证（2FA）服务：
/// 为当前用户生成并持久化随机 Base32 密钥与 otpauth 授权 URI（未启用状态），
/// 在用户输入正确动态码后启用，禁用或登录验证时也要求校验动态码；
/// 登录流程通过 <see cref="VerifyUserCodeAsync"/> 在用户已启用 2FA 时强制校验验证码。
/// 每个用户对应 <c>SysUserTotp</c> 一条未删除记录，密钥以 Base32 明文存储。
/// </summary>
public class TotpService
{
    /// <summary>RFC 4648 Base32 字母表（A-Z、2-7），用于密钥的人类可读编码与解码。</summary>
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
    /// <summary>SqlSugar 数据库客户端：读写 SysUserTotp 表保存用户 TOTP 密钥与启用状态。</summary>
    private readonly ISqlSugarClient _db;

    /// <summary>
    /// 注入数据库客户端，供两步验证密钥的生成保存、启用/禁用状态更新和用户验证码校验使用。
    /// </summary>
    public TotpService(ISqlSugarClient db) => _db = db;

    /// <summary>
    /// 为指定用户生成或重新生成 TOTP 绑定密钥：若用户已启用两步验证则拒绝并要求先关闭；
    /// 使用密码学随机数生成 20 字节密钥并编码为 Base32，首次配置时新增未启用记录，已有未启用记录时覆盖密钥并重置为未启用状态，
    /// 写入操作人审计。返回密钥及标准 otpauth://totp 授权 URI（发行方 LunarXanadu、SHA1、6 位、30 秒），
    /// 供前端生成二维码由认证器扫码；此时尚未启用，需用户输入动态码调用 EnableAsync 完成绑定。
    /// </summary>
    /// <summary>
    /// 查询指定用户是否已启用两步验证：仅统计未删除且 Enabled=true 的绑定记录，返回启用状态布尔值。
    /// </summary>
    /// <param name="userId">当前登录用户主键。</param>
    /// <returns>两步验证状态 DTO。</returns>
    public async Task<TotpStatusDto> GetStatusAsync(long userId)
    {
        var enabled = await _db.Queryable<SysUserTotp>()
            .Where(x => x.UserId == userId && !x.IsDeleted && x.Enabled)
            .AnyAsync();
        return new TotpStatusDto { Enabled = enabled };
    }

    public async Task<TotpSetupDto> SetupAsync(long userId, string account)
    {
        var entity = await _db.Queryable<SysUserTotp>().Where(x => x.UserId == userId && !x.IsDeleted).FirstAsync();
        if (entity?.Enabled == true) throw new BusinessException("已启用两步验证，请先关闭");
        // 20 字节（160 位）随机密钥符合 RFC 4226/6238 推荐长度，经 Base32 编码后便于认证器解析。
        var secret = Base32Encode(RandomNumberGenerator.GetBytes(20));
        if (entity is null)
        {
            await _db.Insertable(new SysUserTotp { UserId = userId, Secret = secret, Enabled = false, CreateBy = account, CreateTime = DateTime.Now }).ExecuteCommandAsync();
        }
        else
        {
            // 未启用状态下重复绑定视为重新生成密钥，旧二维码立即失效，Enabled 保持 false 直至动态码验证通过。
            entity.Secret = secret; entity.Enabled = false; entity.UpdateBy = account; entity.UpdateTime = DateTime.Now;
            await _db.Updateable(entity).ExecuteCommandAsync();
        }

        // otpauth URI 标准参数：label 为 issuer:account，issuer/账号做 URL 转义，算法与位数和 VerifyCode 实现保持一致。
        var uri = $"otpauth://totp/{Uri.EscapeDataString("LunarXanadu")}:{Uri.EscapeDataString(account)}?secret={secret}&issuer={Uri.EscapeDataString("LunarXanadu")}&algorithm=SHA1&digits=6&period=30";
        return new TotpSetupDto { Secret = secret, OtpauthUri = uri };
    }

    /// <summary>
    /// 启用用户的两步验证：查找未删除的 TOTP 记录（不存在提示先生成密钥），使用当前绑定的密钥校验用户输入的
    /// 6 位动态码（允许前后 1 个时间窗口容差），验证通过才置 Enabled=true 并写入修改审计信息；
    /// 验证码错误抛出业务异常，未启用成功前不会改变状态。
    /// </summary>
    public async Task EnableAsync(long userId, string code, string account)
    {
        var entity = await _db.Queryable<SysUserTotp>().Where(x => x.UserId == userId && !x.IsDeleted).FirstAsync()
            ?? throw new BusinessException("请先生成两步验证密钥");
        if (!VerifyCode(entity.Secret, code)) throw new BusinessException("动态验证码错误");
        entity.Enabled = true; entity.UpdateBy = account; entity.UpdateTime = DateTime.Now;
        await _db.Updateable(entity).ExecuteCommandAsync();
    }

    /// <summary>
    /// 禁用用户的两步验证：要求存在未删除且已启用（Enabled=true）的 TOTP 记录，
    /// 并校验当前 6 位动态码正确后才将 Enabled 置为 false；用于防止仅凭登录会话直接关闭二次验证。
    /// 未启用状态或验证码错误均抛出业务异常。
    /// </summary>
    public async Task DisableAsync(long userId, string code, string account)
    {
        var entity = await _db.Queryable<SysUserTotp>().Where(x => x.UserId == userId && !x.IsDeleted).FirstAsync();
        if (entity is null || !entity.Enabled) throw new BusinessException("两步验证未启用");
        if (!VerifyCode(entity.Secret, code)) throw new BusinessException("动态验证码错误");
        entity.Enabled = false; entity.UpdateBy = account; entity.UpdateTime = DateTime.Now;
        await _db.Updateable(entity).ExecuteCommandAsync();
    }

    /// <summary>
    /// 登录流程的用户级两步验证校验：查询该用户未删除且已启用的 TOTP 记录；
    /// 未启用两步验证（无有效记录）时直接返回 true 放行，已启用时委托 <see cref="VerifyCode"/>
    /// 校验输入的 6 位动态码并返回是否通过。查询仅匹配 Enabled=true 记录，不校验未启用的待绑定密钥。
    /// </summary>
    public async Task<bool> VerifyUserCodeAsync(long userId, string? code)
    {
        var entity = await _db.Queryable<SysUserTotp>().Where(x => x.UserId == userId && !x.IsDeleted && x.Enabled).FirstAsync();
        if (entity is null) return true;
        return VerifyCode(entity.Secret, code);
    }

    /// <summary>
    /// 校验给定 Base32 密钥与 6 位 TOTP 动态码是否匹配：先要求验证码去除空白后恰好 6 位纯数字，
    /// 再解码密钥并按当前 UTC 时间戳除以 30 秒得到时间步长，逐一计算当前及前后各 1 个时间步（共 3 个窗口）
    /// 的 TOTP 码进行比对，命中任一窗口返回 true，否则 false；时间窗口容差用于容忍客户端与服务端时钟偏差。
    /// </summary>
    public static bool VerifyCode(string secret, string? code)
    {
        if (string.IsNullOrWhiteSpace(code) || code.Trim().Length != 6 || !int.TryParse(code.Trim(), out _)) return false;
        var key = Base32Decode(secret);
        var counter = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30;
        // 允许 -1/0/+1 三个 30 秒窗口，最多容忍约 30 秒时钟漂移，同时避免窗口过大降低安全性。
        for (var offset = -1; offset <= 1; offset++)
        {
            if (GenerateCode(key, counter + offset) == code.Trim()) return true;
        }

        return false;
    }

    /// <summary>
    /// 按 RFC 4226 HOTP 算法为指定密钥和时间步长生成 6 位动态码：将 64 位计数器按大端序写入 8 字节缓冲区，
    /// 用 HMAC-SHA1 计算摘要，取摘要末字节低 4 位作为动态截断偏移量，提取 31 位正整数后对 1,000,000 取模，
    /// 格式化为左侧补零的 6 位数字字符串。配合 VerifyCode 的当前 UTC 30 秒步长构成 TOTP。
    /// </summary>
    private static string GenerateCode(byte[] key, long counter)
    {
        var buffer = new byte[8];
        for (var i = 7; i >= 0; i--)
        {
            buffer[i] = (byte)(counter & 0xFF);
            counter >>= 8;
        }

        using var hmac = new HMACSHA1(key);
        var hash = hmac.ComputeHash(buffer);
        // 动态截断（Dynamic Truncation）：偏移取最后一个字节低 4 位（0..15），确保读取的 4 字节不越界。
        var offset = hash[^1] & 0x0F;
        // 屏蔽最高位保证结果始终为 31 位非负整数，再对 10^6 取模得到 6 位验证码。
        var binary = ((hash[offset] & 0x7F) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
        return (binary % 1_000_000).ToString("D6");
    }

    /// <summary>
    /// 将字节数组按 RFC 4648 Base32 编码为密钥字符串（不追加 = 填充）：每次累积 8 位输入位、
    /// 每当达到 5 位就输出一个 Alphabet 字符，末尾不足 5 位时左移补齐后再映射；编码结果可直接放入 otpauth URI。
    /// </summary>
    private static string Base32Encode(byte[] data)
    {
        var sb = new StringBuilder();
        var buffer = 0;
        var bits = 0;
        foreach (var b in data)
        {
            buffer = (buffer << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                bits -= 5;
                sb.Append(Alphabet[(buffer >> bits) & 31]);
            }
        }

        // 末尾剩余 1..4 位时左移到 5 位宽度取对应字符，标准认证器可无需填充符号正确解码。
        if (bits > 0) sb.Append(Alphabet[(buffer << (5 - bits)) & 31]);
        return sb.ToString();
    }

    /// <summary>
    /// 将 Base32 字符串解码为原始密钥字节：去除空白与 = 填充并转大写，忽略字母表之外的分隔/容错字符，
    /// 按每 5 位累积、每满 8 位输出一个字节；用于从数据库存储的 Base32 密钥还原 HMAC-SHA1 密钥。
    /// </summary>
    private static byte[] Base32Decode(string input)
    {
        var text = input.Trim().Replace("=", string.Empty).ToUpperInvariant();
        var output = new List<byte>();
        var buffer = 0;
        var bits = 0;
        foreach (var c in text)
        {
            var index = Alphabet.IndexOf(c);
            // 跳过非法字符以容忍用户粘贴认证器密钥时常见的空格、连字符等分隔符。
            if (index < 0) continue;
            buffer = (buffer << 5) | index;
            bits += 5;
            if (bits >= 8)
            {
                bits -= 8;
                output.Add((byte)((buffer >> bits) & 0xFF));
            }
        }

        return output.ToArray();
    }
}
