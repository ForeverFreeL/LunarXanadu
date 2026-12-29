using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Entities;
using CacheService = LunarXanadu.Core.Abstractions.ICacheService;

namespace LunarXanadu.Application.Services;

public sealed record UserAuthEntry(bool IsValid, bool IsSuperAdmin, string[] Permissions);

public class PermissionService
{
    private const string CacheKeyPrefix = "perm:user:";
    private readonly ISqlSugarClient _db;
    private readonly CacheService _cache;
    private readonly CacheSettings _cacheSettings;

    public PermissionService(ISqlSugarClient db, CacheService cache, CacheSettings cacheSettings)
    {
        _db = db;
        _cache = cache;
        _cacheSettings = cacheSettings;
    }

    public async Task<UserAuthEntry> GetAuthEntryAsync(long userId)
    {
        var cacheKey = CacheKeyPrefix + userId;
        var cached = await _cache.GetAsync<UserAuthEntry>(cacheKey);
        if (cached is not null)
        {
            return cached;
        }

        var entry = await LoadAsync(userId);
        var ttl = TimeSpan.FromSeconds(Math.Max(10, _cacheSettings.DefaultExpirationSeconds));
        await _cache.SetAsync(cacheKey, entry, ttl);
        return entry;
    }

    public async Task<bool> HasPermissionAsync(long userId, string permissionCode)
    {
        var entry = await GetAuthEntryAsync(userId);
        if (!entry.IsValid)
        {
            return false;
        }

        if (entry.IsSuperAdmin)
        {
            return true;
        }

        return entry.Permissions.Contains(permissionCode, StringComparer.OrdinalIgnoreCase);
    }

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

        return await _db.Queryable<SysRole>()
            .Where(r => roleIds.Contains(r.Id) && !r.IsDeleted && r.Status == 1)
            .Select(r => r.Id)
            .ToListAsync();
    }

    public Task InvalidateUserAsync(long userId) => _cache.RemoveAsync(CacheKeyPrefix + userId);

    public Task InvalidateAllAsync() => _cache.RemoveByPrefixAsync(CacheKeyPrefix);

    private async Task<UserAuthEntry> LoadAsync(long userId)
    {
        var user = await _db.Queryable<SysUser>()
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
