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

public class SmsService
{
    private readonly ISqlSugarClient _db;
    private readonly SmsSettings _settings;
    private readonly ILogger<SmsService> _logger;

    public SmsService(ISqlSugarClient db, SmsSettings settings, ILogger<SmsService> logger)
    {
        _db = db;
        _settings = settings;
        _logger = logger;
    }

    public SmsConfigDto GetConfig() => new() { Mode = _settings.Mode, HttpUrl = _settings.HttpUrl, Signature = _settings.Signature };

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
            Items = list.Select(ToDto).ToList(), Total = total, PageIndex = q.NormalizedPageIndex, PageSize = q.NormalizedPageSize
        };
    }

    public async Task<SmsLogDto> SendAsync(SendSmsRequest req, string account)
    {
        var phone = req.Phone.Trim();
        if (!System.Text.RegularExpressions.Regex.IsMatch(phone, @"^\d{6,20}$")) throw new BusinessException("手机号格式不正确");
        var content = $"{_settings.Signature}：{req.Content.Trim()}";
        var now = DateTime.Now;
        var entity = new SysSmsLog
        {
            Phone = phone, TemplateCode = req.TemplateCode?.Trim(), Content = content,
            Provider = string.Equals(_settings.Mode, "Http", StringComparison.OrdinalIgnoreCase) ? "http" : "log",
            Status = 0, CreateBy = account, CreateTime = now
        };
        entity.Id = await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
        Exception? error = null;
        if (entity.Provider == "http")
        {
            try
            {
                if (string.IsNullOrWhiteSpace(_settings.HttpUrl)) throw new BusinessException("未配置 Sms:HttpUrl");
                using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
                if (!string.IsNullOrWhiteSpace(_settings.ApiKey)) client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _settings.ApiKey);
                var payload = JsonSerializer.Serialize(new { phone, templateCode = entity.TemplateCode, content, signature = _settings.Signature });
                using var response = await client.PostAsync(_settings.HttpUrl, new StringContent(payload, Encoding.UTF8, "application/json"));
                if (!response.IsSuccessStatusCode) throw new BusinessException($"短信网关返回 {(int)response.StatusCode}");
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
            _logger.LogWarning(error, "短信发送失败 Phone={Phone}", phone);
        }

        entity.UpdateBy = account;
        entity.UpdateTime = DateTime.Now;
        await _db.Updateable(entity).ExecuteCommandAsync();
        if (error is not null) throw new BusinessException($"短信发送失败：{error.Message}");
        return ToDto(entity);
    }

    private static SmsLogDto ToDto(SysSmsLog x) => new()
    {
        Id = x.Id, Phone = x.Phone, TemplateCode = x.TemplateCode, Content = x.Content, Provider = x.Provider,
        Status = x.Status, Error = x.Error, SentTime = x.SentTime, CreateBy = x.CreateBy, CreateTime = x.CreateTime
    };
}

public class TotpService
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
    private readonly ISqlSugarClient _db;

    public TotpService(ISqlSugarClient db) => _db = db;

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

    public async Task EnableAsync(long userId, string code, string account)
    {
        var entity = await _db.Queryable<SysUserTotp>().Where(x => x.UserId == userId && !x.IsDeleted).FirstAsync()
            ?? throw new BusinessException("请先生成两步验证密钥");
        if (!VerifyCode(entity.Secret, code)) throw new BusinessException("动态验证码错误");
        entity.Enabled = true; entity.UpdateBy = account; entity.UpdateTime = DateTime.Now;
        await _db.Updateable(entity).ExecuteCommandAsync();
    }

    public async Task DisableAsync(long userId, string code, string account)
    {
        var entity = await _db.Queryable<SysUserTotp>().Where(x => x.UserId == userId && !x.IsDeleted).FirstAsync();
        if (entity is null || !entity.Enabled) throw new BusinessException("两步验证未启用");
        if (!VerifyCode(entity.Secret, code)) throw new BusinessException("动态验证码错误");
        entity.Enabled = false; entity.UpdateBy = account; entity.UpdateTime = DateTime.Now;
        await _db.Updateable(entity).ExecuteCommandAsync();
    }

    public async Task<bool> VerifyUserCodeAsync(long userId, string? code)
    {
        var entity = await _db.Queryable<SysUserTotp>().Where(x => x.UserId == userId && !x.IsDeleted && x.Enabled).FirstAsync();
        if (entity is null) return true;
        return VerifyCode(entity.Secret, code);
    }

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
