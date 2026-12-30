// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/OAuthService.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.Text;
using System.Text.Json;
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;
using CacheService = LunarXanadu.Core.Abstractions.ICacheService;

namespace LunarXanadu.Application.Services;

/// <summary>
/// OAuthService：应用服务/处理器（src/backend/LunarXanadu.Application/Services/OAuthService.cs）
/// </summary>
public class OAuthService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly ISqlSugarClient _db;
    private readonly CacheService _cache;
    private readonly OAuthSettings _settings;
    private readonly IPasswordHasher _passwordHasher;
    private readonly AuthService _authService;

    /// <summary>
    /// 构造函数：初始化 OAuthService 实例及其依赖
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
    /// 获取提供方（OAuthService.GetProviders）
    /// </summary>
    public List<OAuthProviderDto> GetProviders()
        => _settings.Providers.Select(x => new OAuthProviderDto { Name = x.Key.ToLowerInvariant(), Enabled = x.Value.Enabled && !string.IsNullOrWhiteSpace(x.Value.ClientId) }).ToList();

    /// <summary>
    /// 构建授权链接（OAuthService.BuildAuthorizeUrlAsync）
    /// </summary>
    public async Task<OAuthUrlDto> BuildAuthorizeUrlAsync(string provider)
    {
        var (name, cfg) = GetConfig(provider);
        if (string.IsNullOrWhiteSpace(cfg.ClientId) || string.IsNullOrWhiteSpace(cfg.RedirectUri))
            throw new BusinessException($"第三方登录 {name} 未配置 ClientId 或 RedirectUri");
        var state = $"{name}:{Guid.NewGuid():N}";
        await _cache.SetAsync($"oauth:state:{state}", name, TimeSpan.FromMinutes(5));
        var url = $"{cfg.AuthorizeUrl}?response_type=code&client_id={Uri.EscapeDataString(cfg.ClientId)}&redirect_uri={Uri.EscapeDataString(cfg.RedirectUri)}&state={Uri.EscapeDataString(state)}&scope={Uri.EscapeDataString(cfg.Scope)}";
        return new OAuthUrlDto { Url = url };
    }

    /// <summary>
    /// 回调（OAuthService.CallbackAsync）
    /// </summary>
    public async Task<LoginResult> CallbackAsync(string provider, string code, string state, string? ip, string? userAgent, string? traceId)
    {
        var (name, cfg) = GetConfig(provider);
        var cachedProvider = await _cache.GetAsync<string>($"oauth:state:{state}");
        if (cachedProvider is null || !string.Equals(cachedProvider, name, StringComparison.OrdinalIgnoreCase))
            throw new BusinessException("OAuth state 无效或已过期");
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

        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
        using var userResp = await client.GetAsync(cfg.UserInfoUrl);
        var userBody = await userResp.Content.ReadAsStringAsync();
        if (!userResp.IsSuccessStatusCode) throw new BusinessException($"OAuth 获取用户信息失败：{userBody}");
        using var userDoc = JsonDocument.Parse(userBody);
        var root = userDoc.RootElement;
        var openId = root.TryGetProperty("id", out var idEl) ? idEl.ValueKind == JsonValueKind.String ? idEl.GetString() : idEl.GetRawText() : null;
        var nickname = root.TryGetProperty("name", out var nameEl) && nameEl.ValueKind == JsonValueKind.String ? nameEl.GetString() : null;
        if (string.IsNullOrWhiteSpace(nickname) && root.TryGetProperty("login", out var loginEl)) nickname = loginEl.GetString();
        var avatar = root.TryGetProperty("avatar_url", out var avatarEl) && avatarEl.ValueKind == JsonValueKind.String ? avatarEl.GetString() : null;
        if (string.IsNullOrWhiteSpace(openId)) throw new BusinessException("OAuth 未返回用户标识");

        return await LoginByThirdPartyAsync(name, openId, nickname, avatar, ip, userAgent, traceId);
    }

    /// <summary>
    /// 登录按 Third Party（OAuthService.LoginByThirdPartyAsync）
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
            var account = $"{name}_{openId}";
            if (account.Length > 64) account = account[..64];
            var user = await _db.Queryable<SysUser>().Where(x => x.Account == account && !x.IsDeleted).FirstAsync();
            if (user is null)
            {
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

    private (string Name, OAuthProviderSettings Config) GetConfig(string provider)
    {
        var entry = _settings.Providers.FirstOrDefault(x => string.Equals(x.Key, provider, StringComparison.OrdinalIgnoreCase));
        if (string.IsNullOrWhiteSpace(entry.Key) || !entry.Value.Enabled)
            throw new BusinessException($"第三方登录 {provider} 未启用");
        return (entry.Key.ToLowerInvariant(), entry.Value);
    }
}
