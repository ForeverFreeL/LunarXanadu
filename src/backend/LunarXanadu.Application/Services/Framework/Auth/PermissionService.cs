// ------------------------------------------------------------
// 文件说明：PermissionService.cs 负责用户权限计算与缓存：按用户生效角色汇总菜单权限码，
//          叠加租户套餐菜单范围过滤，并以 "perm:user:{userId}" 为键缓存认证条目；
//          同时提供单用户与全量权限缓存失效方法，供角色/菜单/用户权限变更后调用。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Entities;
using CacheService = LunarXanadu.Core.Abstractions.ICacheService;

namespace LunarXanadu.Application.Services.Framework.Auth;

/// <summary>
/// 用户认证权限缓存条目。IsValid 表示用户在当前租户下是否有效（存在、启用且租户匹配），无效条目同样会被缓存以避免缓存穿透；
/// IsSuperAdmin 为 true 时表示拥有全部权限，无需逐项匹配 Permissions；
/// Permissions 为去重后的权限码集合（通常来自启用菜单的 PermissionCode，忽略大小写比较）。
/// </summary>
public sealed record UserAuthEntry(bool IsValid, bool IsSuperAdmin, string[] Permissions);

/// <summary>
/// 权限计算与缓存服务。根据用户有效角色关联的菜单计算权限码，并由租户套餐菜单范围进一步收窄；
/// 结果以 UserAuthEntry 形式按用户 ID 缓存（TTL 取缓存配置默认过期秒数，最低 10 秒），
/// 提供单用户精确失效和按前缀全量失效能力，确保角色、菜单、用户或租户权限变更后能及时刷新。
/// 超级管理员被识别为拥有全部权限；租户不匹配或已禁用的用户返回无效条目。
/// </summary>
public class PermissionService
{
    /// <summary>用户权限缓存键前缀，完整键为 "perm:user:" + userId，便于按前缀批量失效。</summary>
    private const string CacheKeyPrefix = "perm:user:";
    /// <summary>数据库访问入口，用于读取用户、用户角色、角色、角色菜单与菜单权限码。</summary>
    private readonly ISqlSugarClient _db;
    /// <summary>缓存服务，保存用户权限条目并支持按键删除和按前缀批量删除。</summary>
    private readonly CacheService _cache;
    /// <summary>缓存配置，提供权限缓存默认过期时间。</summary>
    private readonly CacheSettings _cacheSettings;
    /// <summary>租户菜单范围服务，返回当前租户套餐允许的菜单 ID 集合（null 表示不限制）。</summary>
    private readonly TenantMenuScopeService _tenantMenuScope;
    /// <summary>当前登录用户上下文：超级管理员直接按 JWT 超管标记放行，避免切换到独立库租户后在目标库误查超管身份。</summary>
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 注入数据库、缓存、缓存配置、租户菜单范围服务与当前登录用户上下文；构造阶段不加载任何用户权限也不预热缓存。
    /// </summary>
    public PermissionService(
        ISqlSugarClient db,
        CacheService cache,
        CacheSettings cacheSettings,
        TenantMenuScopeService tenantMenuScope,
        ICurrentUser currentUser)
    {
        _db = db;
        _cache = cache;
        _cacheSettings = cacheSettings;
        _tenantMenuScope = tenantMenuScope;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 获取用户的认证权限条目，优先读缓存。缓存未命中时执行 LoadAsync 计算角色权限与租户菜单范围，
    /// 并以至少 10 秒的 TTL 写回缓存；无效用户也会缓存无效条目，防止高频无效请求反复击穿数据库。
    /// </summary>
    public async Task<UserAuthEntry> GetAuthEntryAsync(long userId)
    {
        // 超级管理员不参与按钮/接口权限校验：平台超管账号存放在默认主库，切换到共享库或独立库租户后
        // 当前请求作用域数据库可能查不到超管记录或查到目标租户同名管理员，因此直接依据 JWT 超管标记放行。
        if (_currentUser.IsSuperAdmin && _currentUser.UserId == userId)
        {
            return new UserAuthEntry(true, true, []);
        }

        var cacheKey = CacheKeyPrefix + userId;
        var cached = await _cache.GetAsync<UserAuthEntry>(cacheKey);
        if (cached is not null)
        {
            // 命中缓存直接返回，包括 IsValid=false 的负缓存条目。
            return cached;
        }

        var entry = await LoadAsync(userId);
        var ttl = TimeSpan.FromSeconds(Math.Max(10, _cacheSettings.DefaultExpirationSeconds));
        await _cache.SetAsync(cacheKey, entry, ttl);
        return entry;
    }

    /// <summary>
    /// 判断用户是否拥有指定权限码。无效用户一律返回 false；超级管理员短路返回 true；
    /// 普通用户在缓存的权限码集合中按忽略大小写匹配。permissionCode 为空时不会命中任何权限码。
    /// </summary>
    public async Task<bool> HasPermissionAsync(long userId, string permissionCode)
    {
        var entry = await GetAuthEntryAsync(userId);
        if (!entry.IsValid)
        {
            return false;
        }

        // 超级管理员不依赖菜单授权明细，直接放行全部权限判断。
        if (entry.IsSuperAdmin)
        {
            return true;
        }

        return entry.Permissions.Contains(permissionCode, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 查询用户当前实际生效的角色 ID 列表：先取 SysUserRole 关联的全部角色 ID，
    /// 再过滤出角色未删除且状态为启用（Status=1）的角色；无关联角色或全部失效时返回空列表。
    /// </summary>
    public async Task<List<long>> GetActiveRoleIdsAsync(long userId)
    {
        var roleIds = await _db.Queryable<SysUserRole>()
            .Where(x => x.UserId == userId)
            .Select(x => x.RoleId)
            .ToListAsync();

        if (roleIds.Count == 0)
        {
            return [];
        }

        // 仅保留未删除且启用的角色，禁用/软删除角色不再贡献任何权限。
        return await _db.Queryable<SysRole>()
            .Where(r => roleIds.Contains(r.Id) && !r.IsDeleted && r.Status == 1)
            .Select(r => r.Id)
            .ToListAsync();
    }

    /// <summary>
    /// 失效指定用户的权限缓存（删除 "perm:user:{userId}" 键），在修改该用户角色、状态或直接授权后调用。
    /// </summary>
    public Task InvalidateUserAsync(long userId) => _cache.RemoveAsync(CacheKeyPrefix + userId);

    /// <summary>
    /// 按 "perm:user:" 前缀批量移除全部用户权限缓存，用于菜单权限、角色授权或租户套餐等影响面较大的变更。
    /// </summary>
    public Task InvalidateAllAsync() => _cache.RemoveByPrefixAsync(CacheKeyPrefix);

    /// <summary>
    /// 从数据库实时计算用户的认证权限条目。先跨租户过滤器读取用户并按“存在且启用、租户匹配”校验有效性，
    /// 超级管理员直接标记为全权限；普通用户经“角色 -> 角色菜单 -> 租户套餐允许菜单”求交集后，
    /// 读取启用且未删除菜单上的非空 PermissionCode，去除首尾空白并忽略大小写去重。
    /// 任意环节无有效数据时返回合法但权限为空的条目（IsValid=true），用户无效或跨租户时返回 IsValid=false。
    /// </summary>
    private async Task<UserAuthEntry> LoadAsync(long userId)
    {
        // 平台超级管理员可切换租户，需要跨租户按用户 ID 校验身份；普通用户必须与当前租户一致。
        var user = await _db.Queryable<SysUser>()
            .ClearFilter()
            .Where(x => x.Id == userId && !x.IsDeleted)
            .FirstAsync();

        if (user is null || user.Status != 1)
        {
            return new UserAuthEntry(false, false, []);
        }

        if (user.IsSuperAdmin)
        {
            return new UserAuthEntry(true, true, []);
        }

        // 普通用户若与当前请求租户不一致，视为无效身份，防止跨租户越权。
        if (user.TenantId != TenantContext.CurrentTenantId)
        {
            return new UserAuthEntry(false, false, []);
        }

        var activeRoleIds = await GetActiveRoleIdsAsync(userId);
        if (activeRoleIds.Count == 0)
        {
            return new UserAuthEntry(true, false, []);
        }

        var menuIds = await _db.Queryable<SysRoleMenu>()
            .Where(x => activeRoleIds.Contains(x.RoleId))
            .Select(x => x.MenuId)
            .Distinct()
            .ToListAsync();

        if (menuIds.Count == 0)
        {
            return new UserAuthEntry(true, false, []);
        }

        // 角色授权菜单需再与当前租户套餐允许的菜单取交集，套餐外的菜单不产生权限。
        var allowedMenuIds = await _tenantMenuScope.GetAllowedMenuIdsAsync();
        if (allowedMenuIds is not null)
        {
            menuIds = menuIds.Where(allowedMenuIds.Contains).ToList();
            if (menuIds.Count == 0)
            {
                return new UserAuthEntry(true, false, []);
            }
        }

        // 只收集未删除且启用菜单上的非空权限码，已禁用菜单不参与授权。
        var permissions = await _db.Queryable<SysMenu>()
            .Where(m => menuIds.Contains(m.Id) && !m.IsDeleted && m.Status == 1 && m.PermissionCode != null && m.PermissionCode != "")
            .Select(m => m.PermissionCode!)
            .ToListAsync();

        var distinct = permissions
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return new UserAuthEntry(true, false, distinct);
    }
}
