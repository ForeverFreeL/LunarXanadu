// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/AuthService.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Application.Common;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

/// <summary>
/// AuthService：应用服务/处理器（src/backend/LunarXanadu.Application/Services/AuthService.cs）
/// </summary>
public class AuthService
{
    private readonly ISqlSugarClient _db;
    private readonly IPasswordHasher _passwordHasher;
    private readonly ITokenService _tokenService;
    private readonly PermissionService _permissionService;
    private readonly LogService _logService;
    private readonly JwtSettings _jwtSettings;
    private readonly PasswordPolicyService _passwordPolicy;
    private readonly CaptchaService _captchaService;
    private readonly SecuritySettings _securitySettings;
    private readonly OnlineSessionService _onlineSessionService;
    private readonly IEventBus _eventBus;
    private readonly TotpService _totpService;
    private readonly TenantMenuScopeService _tenantMenuScope;

    /// <summary>
    /// 构造函数：初始化 AuthService 实例及其依赖
    /// </summary>
    public AuthService(
        ISqlSugarClient db,
        IPasswordHasher passwordHasher,
        ITokenService tokenService,
        PermissionService permissionService,
        LogService logService,
        JwtSettings jwtSettings,
        PasswordPolicyService passwordPolicy,
        CaptchaService captchaService,
        SecuritySettings securitySettings,
        OnlineSessionService onlineSessionService,
        IEventBus eventBus,
        TotpService totpService,
        TenantMenuScopeService tenantMenuScope)
    {
        _eventBus = eventBus;
        _totpService = totpService;
        _tenantMenuScope = tenantMenuScope;
        _db = db;
        _passwordHasher = passwordHasher;
        _tokenService = tokenService;
        _permissionService = permissionService;
        _logService = logService;
        _jwtSettings = jwtSettings;
        _passwordPolicy = passwordPolicy;
        _captchaService = captchaService;
        _securitySettings = securitySettings;
        _onlineSessionService = onlineSessionService;
    }

    /// <summary>
    /// 获取验证码（AuthService.GetCaptchaAsync）
    /// </summary>
    public async Task<CaptchaResultDto> GetCaptchaAsync()
        => await _captchaService.CreateResultAsync();

    /// <summary>
    /// 登录（AuthService.LoginAsync）
    /// </summary>
    public async Task<LoginResult> LoginAsync(LoginRequest request, string? ip, string? userAgent, string? traceId)
    {
        var account = request.Account.Trim();

        if (await _captchaService.IsEnabledAsync() && !_captchaService.Validate(request.CaptchaId, request.CaptchaCode))
        {
            await _logService.WriteLoginAsync(account, null, ip, userAgent, false, "验证码错误或已过期", traceId);
            throw new BusinessException("验证码错误或已过期");
        }

        var user = await _db.Queryable<SysUser>()
            .Where(x => x.Account == account && !x.IsDeleted)
            .FirstAsync();

        if (user is null)
        {
            await _logService.WriteLoginAsync(account, null, ip, userAgent, false, "账号或密码错误", traceId);
            throw new BusinessException("账号或密码错误");
        }

        if (user.LockoutEndTime.HasValue && user.LockoutEndTime.Value <= DateTime.Now)
        {
            user.LockoutEndTime = null;
            user.FailedLoginCount = 0;
        }

        if (user.LockoutEndTime.HasValue && user.LockoutEndTime.Value > DateTime.Now)
        {
            var remainingMinutes = Math.Max(1, (int)Math.Ceiling((user.LockoutEndTime.Value - DateTime.Now).TotalMinutes));
            await _logService.WriteLoginAsync(account, user.Name, ip, userAgent, false, "账号已锁定", traceId);
            throw new BusinessException($"账号已锁定，请 {remainingMinutes} 分钟后重试", 423);
        }

        if (!_passwordHasher.Verify(request.Password, user.PasswordHash))
        {
            user.FailedLoginCount++;
            var maxAttempts = Math.Max(1, _securitySettings.Login.MaxFailedAttempts);
            var message = "账号或密码错误";
            var isLocked = user.FailedLoginCount >= maxAttempts;
            if (isLocked)
            {
                user.LockoutEndTime = DateTime.Now.AddMinutes(Math.Max(1, _securitySettings.Login.LockoutMinutes));
                message = $"密码错误次数过多，账号已锁定 {_securitySettings.Login.LockoutMinutes} 分钟";
            }

            await _db.Updateable(user).ExecuteCommandAsync();
            await _logService.WriteLoginAsync(account, user.Name, ip, userAgent, false, message, traceId);
            throw new BusinessException(message, isLocked ? 423 : 400);
        }

        if (user.Status != 1)
        {
            await _logService.WriteLoginAsync(account, user.Name, ip, userAgent, false, "账号已被禁用", traceId);
            throw new BusinessException("账号已被禁用", 403);
        }

        if (!await _totpService.VerifyUserCodeAsync(user.Id, request.TotpCode))
        {
            await _logService.WriteLoginAsync(account, user.Name, ip, userAgent, false, "动态验证码错误", traceId);
            throw new BusinessException("动态验证码错误或已过期", 401);
        }

        var result = await IssueTokensAsync(user, ip, userAgent, null);
        result.PasswordExpired = IsPasswordExpired(user);

        user.FailedLoginCount = 0;
        user.LockoutEndTime = null;
        user.LastLoginTime = DateTime.Now;
        user.LastLoginIp = ip;
        await _db.Updateable(user).ExecuteCommandAsync();

        await _logService.WriteLoginAsync(account, user.Name, ip, userAgent, true, "登录成功", traceId);
        await _eventBus.PublishAsync(new LoginSucceededEvent
        {
            UserId = user.Id,
            Account = user.Account,
            Ip = ip,
            LoginTime = DateTime.Now
        });
        return result;
    }

    /// <summary>
    /// 刷新（AuthService.RefreshAsync）
    /// </summary>
    public async Task<LoginResult> RefreshAsync(RefreshTokenRequest request)
    {
        var rawToken = request.RefreshToken.Trim();
        if (string.IsNullOrWhiteSpace(rawToken))
        {
            throw new BusinessException("refreshToken 不能为空", 401);
        }

        var hash = _tokenService.HashRefreshToken(rawToken);
        var token = await _db.Queryable<SysRefreshToken>()
            .Where(x => x.TokenHash == hash)
            .FirstAsync();

        if (token is null || token.IsRevoked || token.ExpiresAt <= DateTime.Now)
        {
            throw new BusinessException("登录已过期，请重新登录", 401);
        }

        var user = await _db.Queryable<SysUser>()
            .Where(x => x.Id == token.UserId && !x.IsDeleted)
            .FirstAsync();

        if (user is null || user.Status != 1)
        {
            await RevokeTokenAsync(token);
            throw new BusinessException("账号已被禁用或不存在", 401);
        }

        var session = await _db.Queryable<SysOnlineSession>()
            .Where(x => x.RefreshTokenHash == hash)
            .FirstAsync();
        if (session is null || await _onlineSessionService.IsRevokedAsync(session.SessionId))
        {
            await RevokeTokenAsync(token);
            throw new BusinessException("登录已失效，请重新登录", 401);
        }

        // 条件更新保证并发刷新时只有一个请求能成功，避免 Refresh Token 重放。
        var affected = await _db.Updateable<SysRefreshToken>()
            .SetColumns(x => new SysRefreshToken { IsRevoked = true, RevokedAt = DateTime.Now })
            .Where(x => x.Id == token.Id && !x.IsRevoked)
            .ExecuteCommandAsync();

        if (affected == 0)
        {
            throw new BusinessException("登录已过期，请重新登录", 401);
        }

        return await IssueTokensAsync(user, null, null, session.SessionId);
    }

    /// <summary>
    /// 登录按 OAuth（AuthService.LoginByOAuthAsync）
    /// </summary>
    public async Task<LoginResult> LoginByOAuthAsync(long userId, string? ip, string? userAgent, string? traceId)
    {
        var user = await _db.Queryable<SysUser>().Where(x => x.Id == userId && !x.IsDeleted).FirstAsync();
        if (user is null || user.Status != 1) throw new BusinessException("账号已被禁用或不存在", 401);
        var result = await IssueTokensAsync(user, ip, userAgent, null);
        result.PasswordExpired = IsPasswordExpired(user);
        await _logService.WriteLoginAsync(user.Account, user.Name, ip, userAgent, true, "第三方登录成功", traceId);
        await _eventBus.PublishAsync(new LoginSucceededEvent { UserId = user.Id, Account = user.Account, Ip = ip, LoginTime = DateTime.Now });
        return result;
    }

    /// <summary>
    /// 登录按 Scan（AuthService.LoginByScanAsync）
    /// </summary>
    public async Task<LoginResult> LoginByScanAsync(long userId, string? ip, string? userAgent, string? traceId)
    {
        var user = await _db.Queryable<SysUser>().Where(x => x.Id == userId && !x.IsDeleted).FirstAsync();
        if (user is null || user.Status != 1) throw new BusinessException("账号已被禁用或不存在", 401);
        var result = await IssueTokensAsync(user, ip, userAgent, null);
        result.PasswordExpired = IsPasswordExpired(user);
        await _logService.WriteLoginAsync(user.Account, user.Name, ip, userAgent, true, "扫码登录成功", traceId);
        await _eventBus.PublishAsync(new LoginSucceededEvent { UserId = user.Id, Account = user.Account, Ip = ip, LoginTime = DateTime.Now });
        return result;
    }

    /// <summary>
    /// 登录按 External（AuthService.LoginByExternalAsync）
    /// </summary>
    public async Task<LoginResult> LoginByExternalAsync(long userId, string? ip, string? userAgent, string? traceId, string successMessage)
    {
        var user = await _db.Queryable<SysUser>().Where(x => x.Id == userId && !x.IsDeleted).FirstAsync();
        if (user is null || user.Status != 1) throw new BusinessException("账号已被禁用或不存在", 401);
        var result = await IssueTokensAsync(user, ip, userAgent, null);
        result.PasswordExpired = IsPasswordExpired(user);
        await _logService.WriteLoginAsync(user.Account, user.Name, ip, userAgent, true, successMessage, traceId);
        await _eventBus.PublishAsync(new LoginSucceededEvent { UserId = user.Id, Account = user.Account, Ip = ip, LoginTime = DateTime.Now });
        return result;
    }

    /// <summary>
    /// Is 密码 Expired（AuthService.IsPasswordExpired）
    /// </summary>
    private bool IsPasswordExpired(SysUser user)
    {
        var expireDays = _securitySettings.Password.ExpireDays;
        if (expireDays <= 0) return false;
        var changedAt = user.PasswordChangedTime ?? user.CreateTime;
        return changedAt.AddDays(expireDays) < DateTime.Now;
    }

    /// <summary>
    /// 退出登录（AuthService.LogoutAsync）
    /// </summary>
    public async Task LogoutAsync(long userId, string? sessionId)
    {
        await RevokeAllRefreshTokensAsync(userId);
        await _onlineSessionService.RevokeUserSessionsAsync(userId, "您已退出登录", notify: false);
    }

    /// <summary>
    /// 修改密码（AuthService.ChangePasswordAsync）
    /// </summary>
    public async Task ChangePasswordAsync(long userId, ChangePasswordRequest request)
    {
        var user = await _db.Queryable<SysUser>()
            .Where(x => x.Id == userId && !x.IsDeleted)
            .FirstAsync();

        if (user is null)
        {
            throw new BusinessException("用户不存在或已删除", 401);
        }

        if (user.Status != 1)
        {
            throw new BusinessException("账号已被禁用", 403);
        }

        if (!_passwordHasher.Verify(request.OldPassword, user.PasswordHash))
        {
            throw new BusinessException("原密码错误");
        }

        if (_passwordHasher.Verify(request.NewPassword, user.PasswordHash))
        {
            throw new BusinessException("新密码不能与原密码相同");
        }

        _passwordPolicy.ValidateOrThrow(request.NewPassword);

        user.PasswordHash = _passwordHasher.Hash(request.NewPassword);
        user.PasswordChangedTime = DateTime.Now;
        user.FailedLoginCount = 0;
        user.LockoutEndTime = null;
        user.UpdateBy = user.Account;
        user.UpdateTime = DateTime.Now;
        await _db.Updateable(user).ExecuteCommandAsync();

        // 修改密码后撤销全部刷新令牌与在线会话，要求重新登录。
        await RevokeAllRefreshTokensAsync(userId);
        await _onlineSessionService.RevokeUserSessionsAsync(userId, "密码已修改，请重新登录", notify: false);
    }

    /// <summary>
    /// 获取个人资料（AuthService.GetProfileAsync）
    /// </summary>
    public async Task<UserProfileDto> GetProfileAsync(long userId)
    {
        var user = await _db.Queryable<SysUser>()
            .Where(x => x.Id == userId && !x.IsDeleted)
            .FirstAsync();

        if (user is null)
        {
            throw new BusinessException("用户不存在或已删除", 401);
        }

        if (user.Status != 1)
        {
            throw new BusinessException("账号已被禁用", 401);
        }

        string? orgName = null;
        if (user.OrgId.HasValue)
        {
            var org = await _db.Queryable<SysOrg>().Where(x => x.Id == user.OrgId.Value && !x.IsDeleted).FirstAsync();
            orgName = org?.Name;
        }

        var activeRoleIds = await _permissionService.GetActiveRoleIdsAsync(user.Id);
        List<SysRole> roles = activeRoleIds.Count == 0
            ? []
            : await _db.Queryable<SysRole>()
                .Where(x => activeRoleIds.Contains(x.Id))
                .OrderBy(x => x.Sort)
                .OrderBy(x => x.Id)
                .ToListAsync();

        string[] permissionArray;
        if (user.IsSuperAdmin)
        {
            var allPermissions = await _db.Queryable<SysMenu>()
                .Where(x => !x.IsDeleted && x.Status == 1 && x.PermissionCode != null && x.PermissionCode != "")
                .Select(x => x.PermissionCode!)
                .ToListAsync();
            permissionArray = allPermissions
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
        else
        {
            var entry = await _permissionService.GetAuthEntryAsync(user.Id);
            permissionArray = entry.IsValid ? entry.Permissions : [];
        }

        var watermarkConfigs = await _db.Queryable<SysConfig>()
            .Where(x => !x.IsDeleted && (x.ConfigKey == "system.watermark.enabled" || x.ConfigKey == "system.watermark.text"))
            .ToListAsync();
        var watermarkEnabled = watermarkConfigs
            .FirstOrDefault(x => x.ConfigKey == "system.watermark.enabled")?.ConfigValue
            ?.Equals("true", StringComparison.OrdinalIgnoreCase) == true;
        var watermarkText = watermarkConfigs
            .FirstOrDefault(x => x.ConfigKey == "system.watermark.text")?.ConfigValue;

        return new UserProfileDto
        {
            Id = user.Id,
            Account = user.Account,
            Name = user.Name,
            Avatar = user.Avatar,
            Email = user.Email,
            Phone = user.Phone,
            OrgId = user.OrgId,
            OrgName = orgName,
            IsSuperAdmin = user.IsSuperAdmin,
            Roles = roles.Select(r => new RoleSimpleDto { Id = r.Id, Code = r.Code, Name = r.Name }).ToList(),
            Permissions = permissionArray.ToList(),
            WatermarkEnabled = watermarkEnabled,
            WatermarkText = string.IsNullOrWhiteSpace(watermarkText) ? "LunarXanadu" : watermarkText
        };
    }

    /// <summary>
    /// 获取菜单（AuthService.GetMenusAsync）
    /// </summary>
    public async Task<List<MenuDto>> GetMenusAsync(long userId)
    {
        var user = await _db.Queryable<SysUser>()
            .Where(x => x.Id == userId && !x.IsDeleted)
            .FirstAsync();

        if (user is null || user.Status != 1)
        {
            throw new BusinessException("用户不存在或已被禁用", 401);
        }

        List<SysMenu> menus;
        if (user.IsSuperAdmin)
        {
            menus = await _db.Queryable<SysMenu>()
                .Where(x => !x.IsDeleted && x.Status == 1 && x.Visible && x.Type != 3)
                .OrderBy(x => x.Sort)
                .OrderBy(x => x.Id)
                .ToListAsync();
        }
        else
        {
            var activeRoleIds = await _permissionService.GetActiveRoleIdsAsync(user.Id);
            if (activeRoleIds.Count == 0)
            {
                return [];
            }

            var menuIds = await _db.Queryable<SysRoleMenu>()
                .Where(x => activeRoleIds.Contains(x.RoleId))
                .Select(x => x.MenuId)
                .Distinct()
                .ToListAsync();

            if (menuIds.Count == 0)
            {
                return [];
            }

            var allowedMenuIds = await _tenantMenuScope.GetAllowedMenuIdsAsync();
            if (allowedMenuIds is not null)
            {
                menuIds = menuIds.Where(allowedMenuIds.Contains).ToList();
                if (menuIds.Count == 0) return [];
            }

            menus = await _db.Queryable<SysMenu>()
                .Where(x => menuIds.Contains(x.Id) && !x.IsDeleted && x.Status == 1 && x.Visible && x.Type != 3)
                .OrderBy(x => x.Sort)
                .OrderBy(x => x.Id)
                .ToListAsync();
        }

        var scopeAllow = await _tenantMenuScope.GetAllowedMenuIdsAsync();
        if (scopeAllow is not null)
        {
            menus = menus.Where(x => scopeAllow.Contains(x.Id)).ToList();
        }

        return TreeBuilder.BuildMenuTree(menus);
    }

    /// <summary>
    /// 处理 IssueTokensAsync 相关业务逻辑（AuthService.IssueTokensAsync）
    /// </summary>
    private async Task<LoginResult> IssueTokensAsync(SysUser user, string? ip, string? userAgent, string? existingSessionId)
    {
        var now = DateTime.Now;
        var createNewSession = string.IsNullOrWhiteSpace(existingSessionId);
        var sessionId = createNewSession ? Guid.NewGuid().ToString("N") : existingSessionId!;
        var (accessToken, expiresInSeconds) = _tokenService.CreateAccessToken(user, sessionId);
        var refreshToken = _tokenService.CreateRefreshToken();
        var refreshTokenHash = _tokenService.HashRefreshToken(refreshToken);
        var refreshExpiresAt = now.AddDays(_jwtSettings.RefreshTokenDays);

        await _onlineSessionService.SaveIssuedSessionAsync(
            user,
            sessionId,
            refreshTokenHash,
            createNewSession,
            ip,
            userAgent,
            now,
            refreshExpiresAt);

        await _db.Insertable(new SysRefreshToken
        {
            UserId = user.Id,
            TokenHash = refreshTokenHash,
            ExpiresAt = refreshExpiresAt,
            IsRevoked = false,
            CreatedAt = now
        }).ExecuteCommandAsync();

        return new LoginResult
        {
            AccessToken = accessToken,
            RefreshToken = refreshToken,
            ExpiresIn = expiresInSeconds,
            TokenType = "Bearer"
        };
    }

    /// <summary>
    /// 撤销令牌（AuthService.RevokeTokenAsync）
    /// </summary>
    private async Task RevokeTokenAsync(SysRefreshToken token)
    {
        await _db.Updateable<SysRefreshToken>()
            .SetColumns(x => new SysRefreshToken { IsRevoked = true, RevokedAt = DateTime.Now })
            .Where(x => x.Id == token.Id)
            .ExecuteCommandAsync();
    }

    /// <summary>
    /// 撤销全部刷新 Tokens（AuthService.RevokeAllRefreshTokensAsync）
    /// </summary>
    private async Task RevokeAllRefreshTokensAsync(long userId)
    {
        await _db.Updateable<SysRefreshToken>()
            .SetColumns(x => new SysRefreshToken { IsRevoked = true, RevokedAt = DateTime.Now })
            .Where(x => x.UserId == userId && !x.IsRevoked)
            .ExecuteCommandAsync();
    }
}
