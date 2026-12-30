// ------------------------------------------------------------
// 文件说明：WechatService.cs 负责微信小程序登录与公众号服务器接入校验：读取微信登录配置，
//          Mock 模式按 code 派生稳定的模拟 openid，Real 模式调用微信 jscode2session 接口换取真实 openid，
//          再委托 OAuthService 完成第三方用户绑定/注册与系统令牌签发；另提供 SHA1 签名校验用于公众号服务器接入。
// ------------------------------------------------------------
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Application.Services.Framework.Auth;

/// <summary>
/// 微信登录集成服务。负责按 WeChatSettings 判断启用状态与运行模式（Real/Mock）：
/// Mock 模式不访问微信服务器，用 SHA-256("wechat:"+code) 前缀生成模拟 openid 便于开发/演示；
/// Real 模式校验 AppId/AppSecret 后请求 jscode2session 获取 openid 并检查微信 errcode。
/// 两种模式最终都调用 OAuthService.LoginByThirdPartyAsync 绑定或自动创建本地用户并签发登录令牌；
/// 同时提供公众号服务器接入的 SHA1 签名验证能力。
/// </summary>
public class WechatService
{
    /// <summary>微信配置，包含总开关、运行模式（Real/Mock）、AppId、AppSecret 与公众号服务器校验 Token。</summary>
    private readonly WeChatSettings _settings;
    /// <summary>OAuth 第三方登录服务，按 "wechat" 提供方和 openid 复用绑定、建号与令牌签发流程。</summary>
    private readonly OAuthService _oauthService;

    /// <summary>
    /// 注入微信配置与 OAuth 服务，构造时不做任何网络请求或配置校验。
    /// </summary>
    public WechatService(WeChatSettings settings, OAuthService oauthService)
    {
        _settings = settings;
        _oauthService = oauthService;
    }

    /// <summary>
    /// 返回供前端使用的微信登录配置快照：是否启用、规范化后的运行模式（仅 Real 字符串识别为 Real，其余一律按 Mock）
    /// 以及 AppId 与 AppSecret 是否均已配置，用于判断前端是否可以展示或发起微信登录。
    /// </summary>
    public WeChatConfigDto GetConfig() => new()
    {
        Enabled = _settings.Enabled,
        Mode = string.Equals(_settings.Mode, "Real", StringComparison.OrdinalIgnoreCase) ? "Real" : "Mock",
        AppIdConfigured = !string.IsNullOrWhiteSpace(_settings.AppId) && !string.IsNullOrWhiteSpace(_settings.AppSecret)
    };

    /// <summary>
    /// 使用微信小程序登录 code 换取系统登录令牌。校验功能已启用且 code 非空；Mock 模式根据 code 计算确定性的模拟 openid，
    /// Real 模式校验 AppId/AppSecret 已配置，调用微信 jscode2session 接口（10 秒超时）并在 HTTP 失败、
    /// errcode 非 0 或缺少 openid 时抛出 BusinessException。成功后携带请求中的昵称、头像调用
    /// OAuthService.LoginByThirdPartyAsync 完成 wechat 绑定用户查找/自动创建并签发令牌。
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
            // Mock 模式不访问微信服务器：对 code 做单向哈希生成稳定 openid，同一 code 重复登录得到同一模拟用户，便于联调。
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes("wechat:" + code));
            openId = "mock_" + Convert.ToHexString(bytes)[..24].ToLowerInvariant();
        }
        else
        {
            // Real 模式必须同时配置 AppId 与 AppSecret，否则直接失败避免发出无效的外部请求。
            if (string.IsNullOrWhiteSpace(_settings.AppId) || string.IsNullOrWhiteSpace(_settings.AppSecret))
                throw new BusinessException("微信登录未配置 AppId 或 AppSecret");
            var url = $"https://api.weixin.qq.com/sns/jscode2session?appid={Uri.EscapeDataString(_settings.AppId)}&secret={Uri.EscapeDataString(_settings.AppSecret)}&js_code={Uri.EscapeDataString(code)}&grant_type=authorization_code";
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            using var response = await client.GetAsync(url);
            var body = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode) throw new BusinessException($"微信登录失败：HTTP {(int)response.StatusCode}");
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            // 微信接口在 HTTP 200 下仍可能通过非零 errcode 表示 code 无效/已使用，必须单独判错。
            if (root.TryGetProperty("errcode", out var errEl) && errEl.TryGetInt32(out var errcode) && errcode != 0)
                throw new BusinessException($"微信登录失败：{body}");
            openId = root.TryGetProperty("openid", out var openIdEl) ? openIdEl.GetString() ?? string.Empty : string.Empty;
            if (string.IsNullOrWhiteSpace(openId)) throw new BusinessException("微信登录未返回 openid");
        }

        // 无论 Mock 还是 Real 都复用 OAuth 第三方登录流程，保证绑定关系、自动建号与令牌签发逻辑一致。
        return await _oauthService.LoginByThirdPartyAsync(
            "wechat",
            openId,
            request.Nickname?.Trim(),
            request.Avatar?.Trim(),
            ip,
            userAgent,
            traceId);
    }

    /// <summary>
    /// 校验微信公众号服务器接入签名。任一参数为空直接返回 false；取配置 Token（未配置时使用默认值 "lunarxanadu"），
    /// 与 timestamp、nonce 按字典序排序后用换行符拼接，计算 SHA1 十六进制小写摘要并与 signature 忽略大小写比较，
    /// 用于确认请求确实来自微信服务器。
    /// </summary>
    public bool VerifyServerSignature(string? signature, string? timestamp, string? nonce)
    {
        if (string.IsNullOrWhiteSpace(signature) || string.IsNullOrWhiteSpace(timestamp) || string.IsNullOrWhiteSpace(nonce)) return false;
        var token = string.IsNullOrWhiteSpace(_settings.Token) ? "lunarxanadu" : _settings.Token;
        // 微信签名规则要求三个参数按字典序排序后以换行拼接，顺序错误会导致合法请求校验失败。
        var raw = string.Join("\n", new[] { token, timestamp, nonce }.OrderBy(x => x, StringComparer.Ordinal));
        var hash = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(raw))).ToLowerInvariant();
        return string.Equals(hash, signature, StringComparison.OrdinalIgnoreCase);
    }
}
