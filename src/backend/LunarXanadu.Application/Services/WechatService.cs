// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/WechatService.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Application.Services;

/// <summary>
/// WechatService：应用服务/处理器（src/backend/LunarXanadu.Application/Services/WechatService.cs）
/// </summary>
public class WechatService
{
    private readonly WeChatSettings _settings;
    private readonly OAuthService _oauthService;

    /// <summary>
    /// 构造函数：初始化 WechatService 实例及其依赖
    /// </summary>
    public WechatService(WeChatSettings settings, OAuthService oauthService)
    {
        _settings = settings;
        _oauthService = oauthService;
    }

    /// <summary>
    /// 获取配置（WechatService.GetConfig）
    /// </summary>
    public WeChatConfigDto GetConfig() => new()
    {
        Enabled = _settings.Enabled,
        Mode = string.Equals(_settings.Mode, "Real", StringComparison.OrdinalIgnoreCase) ? "Real" : "Mock",
        AppIdConfigured = !string.IsNullOrWhiteSpace(_settings.AppId) && !string.IsNullOrWhiteSpace(_settings.AppSecret)
    };

    /// <summary>
    /// 登录（WechatService.LoginAsync）
    /// </summary>
    public async Task<LoginResult> LoginAsync(WeChatLoginRequest request, string? ip, string? userAgent, string? traceId)
    {
        if (!_settings.Enabled) throw new BusinessException("微信登录未启用");
        var code = request.Code.Trim();
        if (code.Length == 0) throw new BusinessException("微信授权 code 不能为空");
        var mode = string.Equals(_settings.Mode, "Real", StringComparison.OrdinalIgnoreCase) ? "Real" : "Mock";
        string openId;
        if (mode == "Mock")
        {
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes("wechat:" + code));
            openId = "mock_" + Convert.ToHexString(bytes)[..24].ToLowerInvariant();
        }
        else
        {
            if (string.IsNullOrWhiteSpace(_settings.AppId) || string.IsNullOrWhiteSpace(_settings.AppSecret))
                throw new BusinessException("微信登录未配置 AppId 或 AppSecret");
            var url = $"https://api.weixin.qq.com/sns/jscode2session?appid={Uri.EscapeDataString(_settings.AppId)}&secret={Uri.EscapeDataString(_settings.AppSecret)}&js_code={Uri.EscapeDataString(code)}&grant_type=authorization_code";
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            using var response = await client.GetAsync(url);
            var body = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode) throw new BusinessException($"微信登录失败：HTTP {(int)response.StatusCode}");
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            if (root.TryGetProperty("errcode", out var errEl) && errEl.TryGetInt32(out var errcode) && errcode != 0)
                throw new BusinessException($"微信登录失败：{body}");
            openId = root.TryGetProperty("openid", out var openIdEl) ? openIdEl.GetString() ?? string.Empty : string.Empty;
            if (string.IsNullOrWhiteSpace(openId)) throw new BusinessException("微信登录未返回 openid");
        }

        return await _oauthService.LoginByThirdPartyAsync(
            "wechat",
            openId,
            request.Nickname?.Trim(),
            request.Avatar?.Trim(),
            ip,
            userAgent,
            traceId);
    }

    /// <summary>微信公众号服务器接入签名校验（sha1 排序 token、timestamp、nonce）。</summary>
    public bool VerifyServerSignature(string? signature, string? timestamp, string? nonce)
    {
        if (string.IsNullOrWhiteSpace(signature) || string.IsNullOrWhiteSpace(timestamp) || string.IsNullOrWhiteSpace(nonce)) return false;
        var token = string.IsNullOrWhiteSpace(_settings.Token) ? "lunarxanadu" : _settings.Token;
        var raw = string.Join("\n", new[] { token, timestamp, nonce }.OrderBy(x => x, StringComparer.Ordinal));
        var hash = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(raw))).ToLowerInvariant();
        return string.Equals(hash, signature, StringComparison.OrdinalIgnoreCase);
    }
}
