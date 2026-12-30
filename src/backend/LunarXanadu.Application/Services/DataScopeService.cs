// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/DataScopeService.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

/// <summary>
/// DataScopeResult：记录类型（src/backend/LunarXanadu.Application/Services/DataScopeService.cs）
/// </summary>
public sealed record DataScopeResult(bool AllData, bool IncludeSelf, HashSet<long> OrgIds);

/// <summary>
/// DataScopeService：应用服务/处理器（src/backend/LunarXanadu.Application/Services/DataScopeService.cs）
/// </summary>
public class DataScopeService
{
    private readonly ISqlSugarClient _db;

    public DataScopeService(ISqlSugarClient db)
    {
        _db = db;
    }

    public async Task<DataScopeResult> GetUserScopeAsync(long userId)
    {
        var user = await _db.Queryable<SysUser>()
            .ClearFilter()
            .Where(x => x.Id == userId && !x.IsDeleted)
            .FirstAsync();

        if (user is null)
        {
            return new DataScopeResult(false, false, []);
        }

        if (user.IsSuperAdmin)
        {
            return new DataScopeResult(true, true, []);
        }

        if (user.TenantId != TenantContext.CurrentTenantId)
        {
            return new DataScopeResult(false, false, []);
        }

        var roleIds = await _db.Queryable<SysUserRole>()
            .Where(x => x.UserId == userId)
            .Select(x => x.RoleId)
            .ToListAsync();

        if (roleIds.Count == 0)
        {
            return new DataScopeResult(false, true, []);
        }

        var roles = await _db.Queryable<SysRole>()
            .Where(x => roleIds.Contains(x.Id) && !x.IsDeleted && x.Status == 1)
            .ToListAsync();

        if (roles.Count == 0)
        {
            return new DataScopeResult(false, true, []);
        }

        var orgIds = new HashSet<long>();
        var includeSelf = false;
        var allData = false;

        List<SysOrg> allOrgs = roles.Any(x => x.DataScope is 2 or 3)
            ? await _db.Queryable<SysOrg>()
                .Where(x => !x.IsDeleted)
                .ToListAsync()
            : [];

        foreach (var role in roles)
        {
            switch (role.DataScope)
            {
                case 1:
                    allData = true;
                    break;
                case 2:
                    if (user.OrgId.HasValue)
                    {
                        AddOrgAndDescendants(user.OrgId.Value, allOrgs, orgIds);
                    }
                    break;
                case 3:
                    if (user.OrgId.HasValue)
                    {
                        orgIds.Add(user.OrgId.Value);
                    }
                    break;
                case 4:
                    includeSelf = true;
                    break;
                case 5:
                    var customOrgIds = await _db.Queryable<SysRoleDataScopeOrg>()
                        .Where(x => x.RoleId == role.Id)
                        .Select(x => x.OrgId)
                        .ToListAsync();
                    foreach (var orgId in customOrgIds)
                    {
                        orgIds.Add(orgId);
                    }
                    break;
            }
        }

        return new DataScopeResult(allData, includeSelf, orgIds);
    }

    private static void AddOrgAndDescendants(
        long rootOrgId,
        List<SysOrg> allOrgs,
        HashSet<long> target)
    {
        var childrenByParent = allOrgs
            .GroupBy(x => x.ParentId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Id).ToList());

        var queue = new Queue<long>();
        queue.Enqueue(rootOrgId);
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (!target.Add(current))
            {
                continue;
            }

            if (childrenByParent.TryGetValue(current, out var children))
            {
                foreach (var child in children)
                {
                    queue.Enqueue(child);
                }
            }
        }
    }
}
