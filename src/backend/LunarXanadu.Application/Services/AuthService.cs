using SqlSugar;
using LunarXanadu.Application.Common;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

public class AuthService
{
    private readonly ISqlSugarClient _db;
    private readonly IPasswordHasher _passwordHasher;
    private readonly ITokenService _tokenService;
    private readonly PermissionService _permissionService;
    private readonly LogService _logService;
    private readonly JwtSettings _jwtSettings;

    public AuthService(
        ISqlSugarClient db,
        IPasswordHasher passwordHasher,
        ITokenService tokenService,
        PermissionService permissionService,
        LogService logService,
        JwtSettings jwtSettings)
    {
        _db = db;
        _passwordHasher = passwordHasher;
        _tokenService = tokenService;
        _permissionService = permissionService;
        _logService = logService;
        _jwtSettings = jwtSettings;
    }

    public async Task<LoginResult> LoginAsync(LoginRequest request, string? ip, string? userAgent, string? traceId)
    {
        var account = request.Account.Trim();
        var user = await _db.Queryable<SysUser>()
            .Where(x => x.Account == account && !x.IsDeleted)
            .FirstAsync();

        if (user is null || !_passwordHasher.Verify(request.Password, user.PasswordHash))
        {
            await _logService.WriteLoginAsync(account, user?.Name, ip, userAgent, false, "账号或密码错误", traceId);
            throw new BusinessException("账号或密码错误");
        }

        if (user.Status != 1)
        {
            await _logService.WriteLoginAsync(account, user.Name, ip, userAgent, false, "账号已被禁用", traceId);
            throw new BusinessException("账号已被禁用", 403);
        }

        var result = await IssueTokensAsync(user);

        user.LastLoginTime = DateTime.Now;
        user.LastLoginIp = ip;
        await _db.Updateable(user).ExecuteCommandAsync();

        await _logService.WriteLoginAsync(account, user.Name, ip, userAgent, true, "登录成功", traceId);
        return result;
    }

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

        // 条件更新保证并发刷新时只有一个请求能成功，避免 Refresh Token 重放。
        var affected = await _db.Updateable<SysRefreshToken>()
            .SetColumns(x => new SysRefreshToken { IsRevoked = true, RevokedAt = DateTime.Now })
            .Where(x => x.Id == token.Id && !x.IsRevoked)
            .ExecuteCommandAsync();

        if (affected == 0)
        {
            throw new BusinessException("登录已过期，请重新登录", 401);
        }

        return await IssueTokensAsync(user);
    }

    public async Task LogoutAsync(long userId)
    {
        await _db.Updateable<SysRefreshToken>()
            .SetColumns(x => new SysRefreshToken { IsRevoked = true, RevokedAt = DateTime.Now })
            .Where(x => x.UserId == userId && !x.IsRevoked)
            .ExecuteCommandAsync();
    }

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
            Permissions = permissionArray.ToList()
        };
    }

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

            menus = await _db.Queryable<SysMenu>()
                .Where(x => menuIds.Contains(x.Id) && !x.IsDeleted && x.Status == 1 && x.Visible && x.Type != 3)
                .OrderBy(x => x.Sort)
                .OrderBy(x => x.Id)
                .ToListAsync();
        }

        return TreeBuilder.BuildMenuTree(menus);
    }

    private async Task<LoginResult> IssueTokensAsync(SysUser user)
    {
        var (accessToken, expiresInSeconds) = _tokenService.CreateAccessToken(user);
        var refreshToken = _tokenService.CreateRefreshToken();
        var refreshTokenHash = _tokenService.HashRefreshToken(refreshToken);

        await _db.Insertable(new SysRefreshToken
        {
            UserId = user.Id,
            TokenHash = refreshTokenHash,
            ExpiresAt = DateTime.Now.AddDays(_jwtSettings.RefreshTokenDays),
            IsRevoked = false,
            CreatedAt = DateTime.Now
        }).ExecuteCommandAsync();

        return new LoginResult
        {
            AccessToken = accessToken,
            RefreshToken = refreshToken,
            ExpiresIn = expiresInSeconds,
            TokenType = "Bearer"
        };
    }

    private async Task RevokeTokenAsync(SysRefreshToken token)
    {
        await _db.Updateable<SysRefreshToken>()
            .SetColumns(x => new SysRefreshToken { IsRevoked = true, RevokedAt = DateTime.Now })
            .Where(x => x.Id == token.Id)
            .ExecuteCommandAsync();
    }
}
