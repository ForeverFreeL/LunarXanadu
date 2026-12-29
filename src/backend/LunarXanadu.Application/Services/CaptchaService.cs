using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

public class CaptchaService
{
    private const string ConfigKey = "system.login.captcha.enabled";
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private readonly ConcurrentDictionary<string, CaptchaEntry> _store = new();
    private readonly ISqlSugarClient _db;
    private readonly SecuritySettings _settings;

    public CaptchaService(ISqlSugarClient db, SecuritySettings settings)
    {
        _db = db;
        _settings = settings;
    }

    public async Task<bool> IsEnabledAsync()
    {
        var config = await _db.Queryable<SysConfig>()
            .Where(x => x.ConfigKey == ConfigKey && !x.IsDeleted)
            .FirstAsync();

        return config?.ConfigValue?.Trim().Equals("true", StringComparison.OrdinalIgnoreCase) == true;
    }

    public async Task<CaptchaResultDto> CreateResultAsync()
    {
        if (!await IsEnabledAsync())
        {
            return new CaptchaResultDto { Enabled = false };
        }

        CleanupExpired();
        var captchaId = Guid.NewGuid().ToString("N");
        var code = GenerateCode(4);
        var expiresAt = DateTime.UtcNow.AddSeconds(_settings.Login.CaptchaExpireSeconds);
        _store[captchaId] = new CaptchaEntry(code, expiresAt);

        var svg = BuildSvg(code);
        var image = "data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(svg));
        return new CaptchaResultDto
        {
            Enabled = true,
            CaptchaId = captchaId,
            Image = image
        };
    }

    public bool Validate(string? captchaId, string? captchaCode)
    {
        if (string.IsNullOrWhiteSpace(captchaId) || string.IsNullOrWhiteSpace(captchaCode))
        {
            return false;
        }

        // 验证码一次性使用：无论校验成功与否都移除，避免被重复尝试。
        if (!_store.TryRemove(captchaId.Trim(), out var entry))
        {
            return false;
        }

        if (entry.ExpiresAt < DateTime.UtcNow)
        {
            return false;
        }

        return string.Equals(entry.Code, captchaCode.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private static string GenerateCode(int length)
    {
        var chars = new char[length];
        for (var i = 0; i < length; i++)
        {
            chars[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        }

        return new string(chars);
    }

    private static string BuildSvg(string code)
    {
        var palette = new[] { "#1677ff", "#13a8a8", "#52c41a", "#722ed1", "#fa8c16", "#eb2f96" };
        var sb = new StringBuilder();
        sb.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"120\" height=\"40\" viewBox=\"0 0 120 40\">");
        sb.Append("<rect width=\"120\" height=\"40\" rx=\"6\" fill=\"#f4f7fb\"/>");

        for (var i = 0; i < 5; i++)
        {
            var x1 = RandomNumberGenerator.GetInt32(0, 120);
            var y1 = RandomNumberGenerator.GetInt32(0, 40);
            var x2 = RandomNumberGenerator.GetInt32(0, 120);
            var y2 = RandomNumberGenerator.GetInt32(0, 40);
            var color = palette[RandomNumberGenerator.GetInt32(palette.Length)];
            sb.Append($"<line x1=\"{x1}\" y1=\"{y1}\" x2=\"{x2}\" y2=\"{y2}\" stroke=\"{color}\" stroke-width=\"1\" opacity=\"0.35\"/>");
        }

        for (var i = 0; i < 3; i++)
        {
            var cx = RandomNumberGenerator.GetInt32(10, 110);
            var cy = RandomNumberGenerator.GetInt32(8, 32);
            var r = RandomNumberGenerator.GetInt32(2, 5);
            var color = palette[RandomNumberGenerator.GetInt32(palette.Length)];
            sb.Append($"<circle cx=\"{cx}\" cy=\"{cy}\" r=\"{r}\" fill=\"{color}\" opacity=\"0.25\"/>");
        }

        for (var i = 0; i < code.Length; i++)
        {
            var x = 14 + i * 25 + RandomNumberGenerator.GetInt32(-2, 3);
            var y = 27 + RandomNumberGenerator.GetInt32(-3, 4);
            var angle = RandomNumberGenerator.GetInt32(-16, 17);
            var color = palette[RandomNumberGenerator.GetInt32(palette.Length)];
            sb.Append($"<text x=\"{x}\" y=\"{y}\" font-size=\"24\" font-family=\"Arial, sans-serif\" font-weight=\"700\" fill=\"{color}\" transform=\"rotate({angle} {x} {y})\">{code[i]}</text>");
        }

        sb.Append("</svg>");
        return sb.ToString();
    }

    private void CleanupExpired()
    {
        var now = DateTime.UtcNow;
        foreach (var pair in _store)
        {
            if (pair.Value.ExpiresAt < now)
            {
                _store.TryRemove(pair.Key, out _);
            }
        }
    }

    private sealed record CaptchaEntry(string Code, DateTime ExpiresAt);
}
