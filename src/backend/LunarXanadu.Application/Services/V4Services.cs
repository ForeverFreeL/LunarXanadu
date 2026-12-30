// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/V4Services.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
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

namespace LunarXanadu.Application.Services;

/// <summary>
/// SmsService：应用服务/处理器（src/backend/LunarXanadu.Application/Services/V4Services.cs）
/// </summary>
public class SmsService
{
    private readonly ISqlSugarClient _db;
    private readonly SmsSettings _settings;
    private readonly ILogger<SmsService> _logger;
    private readonly SecuritySettings _securitySettings;

    /// <summary>
    /// 构造函数：初始化 SmsService 实例及其依赖
    /// </summary>
    public SmsService(ISqlSugarClient db, SmsSettings settings, ILogger<SmsService> logger, SecuritySettings securitySettings)
    {
        _db = db;
        _settings = settings;
        _logger = logger;
        _securitySettings = securitySettings;
    }

    /// <summary>
    /// 获取配置（SmsService.GetConfig）
    /// </summary>
    public SmsConfigDto GetConfig() => new() { Mode = NormalizeMode(_settings.Mode), HttpUrl = _settings.HttpUrl, Signature = _settings.Signature };

    /// <summary>
    /// 分页查询（SmsService.GetPageAsync）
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
    /// 发送（SmsService.SendAsync）
    /// </summary>
    public async Task<SmsLogDto> SendAsync(SendSmsRequest req, string account)
    {
        var phone = req.Phone.Trim();
        if (!System.Text.RegularExpressions.Regex.IsMatch(phone, @"^\d{6,20}$")) throw new BusinessException("手机号格式不正确");
        var mode = NormalizeMode(_settings.Mode);
        var signName = string.IsNullOrWhiteSpace(_settings.SignName) ? _settings.Signature : _settings.SignName;
        var content = $"{signName}：{req.Content.Trim()}";
        var now = DateTime.Now;
        var entity = new SysSmsLog
        {
            Phone = phone, TemplateCode = req.TemplateCode?.Trim(), Content = content,
            Provider = mode, Status = 0, CreateBy = account, CreateTime = now
        };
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
    /// 发送 http（SmsService.SendHttpAsync）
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
    /// 发送阿里云（SmsService.SendAliyunAsync）
    /// </summary>
    private async Task SendAliyunAsync(string phone, string? templateCode, List<string> parameters)
    {
        if (string.IsNullOrWhiteSpace(_settings.AccessKeyId) || string.IsNullOrWhiteSpace(_settings.AccessKeySecret))
            throw new BusinessException("阿里云短信未配置 AccessKeyId / AccessKeySecret");
        var signName = string.IsNullOrWhiteSpace(_settings.SignName) ? _settings.Signature : _settings.SignName;
        var tmplCode = string.IsNullOrWhiteSpace(templateCode) ? _settings.TemplateCode : templateCode;
        if (string.IsNullOrWhiteSpace(tmplCode)) throw new BusinessException("阿里云短信未配置模板编码 TemplateCode");
        var templateParam = new Dictionary<string, string>();
        if (parameters.Count > 0) templateParam["code"] = parameters[0];
        for (var i = 1; i < parameters.Count; i++) templateParam[$"param{i}"] = parameters[i];
        var endpoint = string.IsNullOrWhiteSpace(_settings.Endpoint) ? "https://dysmsapi.aliyuncs.com/" : _settings.Endpoint;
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
        var code = doc.RootElement.TryGetProperty("Code", out var codeEl) ? codeEl.GetString() : null;
        if (!string.Equals(code, "OK", StringComparison.OrdinalIgnoreCase))
        {
            var message = doc.RootElement.TryGetProperty("Message", out var msgEl) ? msgEl.GetString() : text;
            throw new BusinessException($"阿里云短信发送失败：{message}");
        }
    }

    /// <summary>
    /// 发送腾讯（SmsService.SendTencentAsync）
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
            PhoneNumberSet = new[] { phone.StartsWith("+") ? phone : "+86" + phone },
            SmsSdkAppId = _settings.SdkAppId,
            SignName = signName,
            TemplateId = templateId,
            TemplateParamSet = parameters
        });
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var date = DateTimeOffset.FromUnixTimeSeconds(timestamp).UtcDateTime.ToString("yyyy-MM-dd");
        var contentType = "application/json; charset=utf-8";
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
        if (responseEl.TryGetProperty("Error", out var errEl))
        {
            var msg = errEl.TryGetProperty("Message", out var m) ? m.GetString() : text;
            throw new BusinessException($"腾讯云短信发送失败：{msg}");
        }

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
    /// 阿里云 Encode（SmsService.AliyunEncode）
    /// </summary>
    private static string AliyunEncode(string value)
        => Uri.EscapeDataString(value).Replace("+", "%20").Replace("*", "%2A").Replace("%7E", "~");

    /// <summary>
    /// 处理 Sha256Hex 相关业务逻辑（SmsService.Sha256Hex）
    /// </summary>
    private static string Sha256Hex(string text)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();

    /// <summary>
    /// 处理 HmacSha256Bytes 相关业务逻辑（SmsService.HmacSha256Bytes）
    /// </summary>
    private static byte[] HmacSha256Bytes(byte[] key, string text)
    {
        using var hmac = new HMACSHA256(key);
        return hmac.ComputeHash(Encoding.UTF8.GetBytes(text));
    }

    /// <summary>
    /// 规范化模式（SmsService.NormalizeMode）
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
    /// 转列表 DTO（SmsService.ToListDto）
    /// </summary>
    private SmsLogDto ToListDto(SysSmsLog x)
    {
        var dto = ToDto(x);
        if (_securitySettings.Masking.Enabled) dto.Phone = PiiMasker.MaskPhone(dto.Phone) ?? dto.Phone;
        return dto;
    }

    /// <summary>
    /// 转换为 DTO（SmsService.ToDto）
    /// </summary>
    private static SmsLogDto ToDto(SysSmsLog x) => new()
    {
        Id = x.Id, Phone = x.Phone, TemplateCode = x.TemplateCode, Content = x.Content, Provider = x.Provider,
        Status = x.Status, Error = x.Error, SentTime = x.SentTime, CreateBy = x.CreateBy, CreateTime = x.CreateTime
    };
}

/// <summary>
/// TotpService：应用服务/处理器（src/backend/LunarXanadu.Application/Services/V4Services.cs）
/// </summary>
public class TotpService
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
    private readonly ISqlSugarClient _db;

    /// <summary>
    /// 构造函数：初始化 TotpService 实例及其依赖
    /// </summary>
    public TotpService(ISqlSugarClient db) => _db = db;

    /// <summary>
    /// 处理 SetupAsync 相关业务逻辑（TotpService.SetupAsync）
    /// </summary>
    public async Task<TotpSetupDto> SetupAsync(long userId, string account)
    {
        var entity = await _db.Queryable<SysUserTotp>().Where(x => x.UserId == userId && !x.IsDeleted).FirstAsync();
        if (entity?.Enabled == true) throw new BusinessException("已启用两步验证，请先关闭");
        var secret = Base32Encode(RandomNumberGenerator.GetBytes(20));
        if (entity is null)
        {
            await _db.Insertable(new SysUserTotp { UserId = userId, Secret = secret, Enabled = false, CreateBy = account, CreateTime = DateTime.Now }).ExecuteCommandAsync();
        }
        else
        {
            entity.Secret = secret; entity.Enabled = false; entity.UpdateBy = account; entity.UpdateTime = DateTime.Now;
            await _db.Updateable(entity).ExecuteCommandAsync();
        }

        var uri = $"otpauth://totp/{Uri.EscapeDataString("LunarXanadu")}:{Uri.EscapeDataString(account)}?secret={secret}&issuer={Uri.EscapeDataString("LunarXanadu")}&algorithm=SHA1&digits=6&period=30";
        return new TotpSetupDto { Secret = secret, OtpauthUri = uri };
    }

    /// <summary>
    /// 启用（TotpService.EnableAsync）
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
    /// 禁用（TotpService.DisableAsync）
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
    /// 验证用户编码（TotpService.VerifyUserCodeAsync）
    /// </summary>
    public async Task<bool> VerifyUserCodeAsync(long userId, string? code)
    {
        var entity = await _db.Queryable<SysUserTotp>().Where(x => x.UserId == userId && !x.IsDeleted && x.Enabled).FirstAsync();
        if (entity is null) return true;
        return VerifyCode(entity.Secret, code);
    }

    /// <summary>
    /// 验证编码（TotpService.VerifyCode）
    /// </summary>
    public static bool VerifyCode(string secret, string? code)
    {
        if (string.IsNullOrWhiteSpace(code) || code.Trim().Length != 6 || !int.TryParse(code.Trim(), out _)) return false;
        var key = Base32Decode(secret);
        var counter = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30;
        for (var offset = -1; offset <= 1; offset++)
        {
            if (GenerateCode(key, counter + offset) == code.Trim()) return true;
        }

        return false;
    }

    /// <summary>
    /// 生成编码（TotpService.GenerateCode）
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
        var offset = hash[^1] & 0x0F;
        var binary = ((hash[offset] & 0x7F) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
        return (binary % 1_000_000).ToString("D6");
    }

    /// <summary>
    /// 处理 Base32Encode 相关业务逻辑（TotpService.Base32Encode）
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

        if (bits > 0) sb.Append(Alphabet[(buffer << (5 - bits)) & 31]);
        return sb.ToString();
    }

    /// <summary>
    /// 处理 Base32Decode 相关业务逻辑（TotpService.Base32Decode）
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
