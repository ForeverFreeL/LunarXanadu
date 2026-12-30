// ------------------------------------------------------------
// 文件说明：OAuthService.cs 负责第三方 OAuth（授权码模式）登录：列出可用提供方、生成带一次性 state 的授权链接、
//          回调时校验并消费 state、用授权码换取 access_token、拉取用户信息，
//          并按 openId 查找或自动创建本地绑定用户，最终交由 AuthService 签发系统令牌。
// ------------------------------------------------------------
using System.Text;
using System.Text.Json;
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;
using CacheService = LunarXanadu.Core.Abstractions.ICacheService;

namespace LunarXanadu.Application.Services.Framework.Auth;

/// <summary>
/// 第三方 OAuth 授权码登录服务。负责按配置生成带随机 state 的授权地址并将 state 与提供方写入缓存（5 分钟有效），
/// 回调时校验 state 归属并立即删除以防跨站请求伪造与重放；随后调用提供方令牌端点与用户信息端点，
/// 解析 openId、昵称与头像，再通过 LoginByThirdPartyAsync 完成绑定用户查找/自动注册并签发系统登录令牌。
/// </summary>
public class OAuthService
{
    /// <summary>JSON 反序列化配置，采用 Web 默认命名策略（驼峰匹配、属性名忽略大小写）。</summary>
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    /// <summary>数据库访问入口，用于读写 SysOAuthUser 绑定表和 SysUser 用户表。</summary>
    private readonly ISqlSugarClient _db;
    /// <summary>缓存服务，用于保存并一次性消费 OAuth state 与提供方的映射。</summary>
    private readonly CacheService _cache;
    /// <summary>OAuth 配置，包含各提供方的启用状态、ClientId/Secret、授权/令牌/用户信息地址与回调地址。</summary>
    private readonly OAuthSettings _settings;
    /// <summary>密码哈希器，自动创建本地用户时为其生成不可知的随机密码哈希，禁止本地密码登录冒用。</summary>
    private readonly IPasswordHasher _passwordHasher;
    /// <summary>认证服务，第三方身份落库后统一签发令牌、写登录日志并发布登录成功事件。</summary>
    private readonly AuthService _authService;

    /// <summary>
    /// 注入数据库、缓存、OAuth 配置、密码哈希器与认证服务，供授权地址生成、回调换取令牌及第三方用户绑定流程使用。
    /// </summary>
    public OAuthService(ISqlSugarClient db, CacheService cache, OAuthSettings settings, IPasswordHasher passwordHasher, AuthService authService)
    {
        _db = db;
        _cache = cache;
        _settings = settings;
        _passwordHasher = passwordHasher;
        _authService = authService;
    }

    /// <summary>
    /// 返回配置中的第三方登录提供方列表供登录页展示。提供方名称统一转为小写，Enabled 仅在配置启用
    /// 且已填写 ClientId 时为 true，未配置凭据的提供方即使启用也不可用。
    /// </summary>
    public List<OAuthProviderDto> GetProviders()
        => _settings.Providers.Select(x => new OAuthProviderDto { Name = x.Key.ToLowerInvariant(), Enabled = x.Value.Enabled && !string.IsNullOrWhiteSpace(x.Value.ClientId) }).ToList();

    /// <summary>
    /// 为指定提供方构造 OAuth 授权跳转地址。先确认提供方存在且启用、ClientId 与 RedirectUri 已配置，
    /// 生成“提供方:随机GUID”格式的 state 并与提供方名一起写入缓存 5 分钟用于回调校验，
    /// 最终拼接 response_type=code、client_id、redirect_uri、state、scope 等参数并做 URL 编码。
    /// </summary>
    public async Task<OAuthUrlDto> BuildAuthorizeUrlAsync(string provider)
    {
        var (name, cfg) = GetConfig(provider);
        if (string.IsNullOrWhiteSpace(cfg.ClientId) || string.IsNullOrWhiteSpace(cfg.RedirectUri))
            throw new BusinessException($"第三方登录 {name} 未配置 ClientId 或 RedirectUri");
        // state 绑定提供方名称与随机 GUID，既防 CSRF 又能校验回调确实返回给同一提供方流程。
        var state = $"{name}:{Guid.NewGuid():N}";
        await _cache.SetAsync($"oauth:state:{state}", name, TimeSpan.FromMinutes(5));
        var url = $"{cfg.AuthorizeUrl}?response_type=code&client_id={Uri.EscapeDataString(cfg.ClientId)}&redirect_uri={Uri.EscapeDataString(cfg.RedirectUri)}&state={Uri.EscapeDataString(state)}&scope={Uri.EscapeDataString(cfg.Scope)}";
        return new OAuthUrlDto { Url = url };
    }

    /// <summary>
    /// 处理第三方 OAuth 授权回调。先校验提供方启用且缓存中存在与提供方匹配的 state（不匹配或过期即拒绝），
    /// 并立即删除 state 防止重放；随后用授权码向提供方换取 access_token，再携带 Bearer 令牌拉取用户信息，
    /// 解析 id（openId）、name/login（昵称）与 avatar_url（头像）；缺少 openId 则失败，
    /// 最终调用 LoginByThirdPartyAsync 完成本地用户绑定/创建并返回系统登录令牌。
    /// </summary>
    public async Task<LoginResult> CallbackAsync(string provider, string code, string state, string? ip, string? userAgent, string? traceId)
    {
        var (name, cfg) = GetConfig(provider);
        // 校验 state 必须存在且归属当前提供方，防止攻击者用自己的授权码/回调地址伪造登录请求。
        var cachedProvider = await _cache.GetAsync<string>($"oauth:state:{state}");
        if (cachedProvider is null || !string.Equals(cachedProvider, name, StringComparison.OrdinalIgnoreCase))
            throw new BusinessException("OAuth state 无效或已过期");
        // state 一次性消费：回调无论后续成功与否都先移除，避免同一 state 被重复使用。
        await _cache.RemoveAsync($"oauth:state:{state}");

        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("LunarXanadu");
        var tokenContent = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = cfg.ClientId,
            ["client_secret"] = cfg.ClientSecret,
            ["code"] = code,
            ["redirect_uri"] = cfg.RedirectUri,
            ["grant_type"] = "authorization_code"
        });
        using var tokenResp = await client.PostAsync(cfg.TokenUrl, tokenContent);
        var tokenBody = await tokenResp.Content.ReadAsStringAsync();
        if (!tokenResp.IsSuccessStatusCode) throw new BusinessException($"OAuth 获取令牌失败：{tokenBody}");
        using var tokenDoc = JsonDocument.Parse(tokenBody);
        var accessToken = tokenDoc.RootElement.TryGetProperty("access_token", out var at) ? at.GetString() : null;
        if (string.IsNullOrWhiteSpace(accessToken)) throw new BusinessException("OAuth 未返回 access_token");

        // 复用带超时的 HttpClient 发起用户信息请求，访问令牌只放在本次请求的 Authorization 头中。
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
        using var userResp = await client.GetAsync(cfg.UserInfoUrl);
        var userBody = await userResp.Content.ReadAsStringAsync();
        if (!userResp.IsSuccessStatusCode) throw new BusinessException($"OAuth 获取用户信息失败：{userBody}");
        using var userDoc = JsonDocument.Parse(userBody);
        var root = userDoc.RootElement;
        // openId 兼容字符串和数字两种返回格式；数字型 id 转为原始文本保存，确保绑定键稳定。
        var openId = root.TryGetProperty("id", out var idEl) ? idEl.ValueKind == JsonValueKind.String ? idEl.GetString() : idEl.GetRawText() : null;
        var nickname = root.TryGetProperty("name", out var nameEl) && nameEl.ValueKind == JsonValueKind.String ? nameEl.GetString() : null;
        if (string.IsNullOrWhiteSpace(nickname) && root.TryGetProperty("login", out var loginEl)) nickname = loginEl.GetString();
        var avatar = root.TryGetProperty("avatar_url", out var avatarEl) && avatarEl.ValueKind == JsonValueKind.String ? avatarEl.GetString() : null;
        if (string.IsNullOrWhiteSpace(openId)) throw new BusinessException("OAuth 未返回用户标识");

        return await LoginByThirdPartyAsync(name, openId, nickname, avatar, ip, userAgent, traceId);
    }

    /// <summary>
    /// 完成第三方身份到本地用户的绑定与登录。提供方名转小写后按 Provider+OpenId 查询未删除的 SysOAuthUser：
    /// 已绑定则直接使用其 UserId；未绑定则按“提供方_openId”（截断至 64 字符）生成账号，若同账号本地用户已存在则复用，
    /// 否则创建已启用、非超级管理员、随机不可知密码的本地用户，再写入 SysOAuthUser 绑定记录。
    /// 最后调用 AuthService.LoginByOAuthAsync 签发令牌、写登录日志并发布登录成功事件。
    /// </summary>
    public async Task<LoginResult> LoginByThirdPartyAsync(
        string provider,
        string openId,
        string? nickname,
        string? avatar,
        string? ip,
        string? userAgent,
        string? traceId)
    {
        var name = provider.Trim().ToLowerInvariant();
        var binding = await _db.Queryable<SysOAuthUser>().Where(x => x.Provider == name && x.OpenId == openId && !x.IsDeleted).FirstAsync();
        long userId;
        if (binding is null)
        {
            // 账号由提供方前缀与 openId 组成，超长时截断以满足账号字段长度限制。
            var account = $"{name}_{openId}";
            if (account.Length > 64) account = account[..64];
            var user = await _db.Queryable<SysUser>().Where(x => x.Account == account && !x.IsDeleted).FirstAsync();
            if (user is null)
            {
                // 自动注册用户不设置可用的本地密码（随机占位并立即哈希），并固定在默认租户、默认启用状态。
                user = new SysUser
                {
                    Account = account, PasswordHash = _passwordHasher.Hash(Guid.NewGuid().ToString("N") + "Aa1!"),
                    Name = string.IsNullOrWhiteSpace(nickname) ? account : nickname!, Avatar = avatar,
                    Gender = 0, Status = 1, TenantId = 1, CreateBy = "oauth", CreateTime = DateTime.Now
                };
                user.Id = await _db.Insertable(user).ExecuteReturnBigIdentityAsync();
            }

            userId = user.Id;
            await _db.Insertable(new SysOAuthUser
            {
                Provider = name, OpenId = openId, UserId = userId, Nickname = nickname, Avatar = avatar,
                TenantId = 1, CreateBy = "oauth", CreateTime = DateTime.Now
            }).ExecuteCommandAsync();
        }
        else
        {
            userId = binding.UserId;
        }

        return await _authService.LoginByOAuthAsync(userId, ip, userAgent, traceId);
    }

    /// <summary>
    /// 按提供方名称忽略大小写查找 OAuth 配置并校验其已启用。若未找到配置或 Enabled 为 false，
    /// 抛出 BusinessException 拒绝登录；找到时返回规范化为小写的提供方名称及对应配置对象。
    /// </summary>
    private (string Name, OAuthProviderSettings Config) GetConfig(string provider)
    {
        var entry = _settings.Providers.FirstOrDefault(x => string.Equals(x.Key, provider, StringComparison.OrdinalIgnoreCase));
        // 未配置或配置禁用均按“未启用”处理，避免调用方绕过启用开关发起授权或回调。
        if (string.IsNullOrWhiteSpace(entry.Key) || !entry.Value.Enabled)
            throw new BusinessException($"第三方登录 {provider} 未启用");
        return (entry.Key.ToLowerInvariant(), entry.Value);
    }
}
