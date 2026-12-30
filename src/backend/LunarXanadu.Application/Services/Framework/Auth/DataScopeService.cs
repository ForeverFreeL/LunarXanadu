// ------------------------------------------------------------
// 文件说明：DataScopeService.cs 负责计算用户在数据权限层面的可见范围：综合用户是否超级管理员、
//          租户归属以及各生效角色的 DataScope 配置（全部数据、本机构及下级、仅本机构、仅本人、自定义机构），
//          合并产出 DataScopeResult 供业务查询拼接过滤条件。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Framework.Auth;

/// <summary>
/// 用户数据权限范围计算结果。AllData 为 true 表示可查看全部数据（不再按机构/本人过滤）；
/// IncludeSelf 为 true 表示可见本人创建或归属的数据；OrgIds 为可见的机构 ID 集合（用于机构维度过滤）。
/// 多个角色同时存在时结果取并集：任一角色为全部数据即 AllData，机构集合合并，IncludeSelf 取或。
/// </summary>
public sealed record DataScopeResult(bool AllData, bool IncludeSelf, HashSet<long> OrgIds);

/// <summary>
/// 数据权限范围计算服务。按用户和当前租户读取其启用角色，并对各角色的 DataScope 配置求并集：
/// 1=全部数据，2=本机构及所有下级机构，3=仅本机构，4=仅本人，5=角色自定义机构集合。
/// 超级管理员直接获得全部数据权限；用户不存在或与当前租户不匹配时返回无任何可见范围；
/// 用户没有任何生效角色时保守地仅允许查看本人数据。
/// 本服务只做范围计算，不直接修改数据，也不写缓存，每次调用实时查询数据库。
/// </summary>
public class DataScopeService
{
    /// <summary>数据库访问入口，用于读取用户（忽略租户过滤器）、用户角色、启用角色、机构树及自定义机构范围配置。</summary>
    private readonly ISqlSugarClient _db;

    /// <summary>
    /// 注入数据库访问入口，构造时不查询数据也不缓存机构树。
    /// </summary>
    public DataScopeService(ISqlSugarClient db)
    {
        _db = db;
    }

    /// <summary>
    /// 计算指定用户在当前租户下的数据可见范围。先跨租户过滤器读取未删除用户：
    /// 用户不存在返回空范围（AllData=false、IncludeSelf=false、OrgIds 为空）；超级管理员返回全部数据；
    /// 非超级管理员若 TenantId 与当前租户不一致则返回空范围。随后取用户启用角色（未删除且 Status=1）：
    /// 无关联角色或无有效角色时返回“仅本人”范围（IncludeSelf=true）。否则遍历角色合并各角色权限：
    /// DataScope=1 置 AllData；2 把用户所属机构及全部后代机构加入集合；3 只加入用户所属机构；
    /// 4 置 IncludeSelf；5 查询 SysRoleDataScopeOrg 把该角色自定义机构加入集合。
    /// 返回合并后的全部数据标志、本人可见标志与机构 ID 集合。
    /// </summary>
    public async Task<DataScopeResult> GetUserScopeAsync(long userId)
    {
        // 清空租户过滤器以按全局用户 ID 定位身份，后续显式校验租户是否匹配当前上下文。
        var user = await _db.Queryable<SysUser>()
            .ClearFilter()
            .Where(x => x.Id == userId && !x.IsDeleted)
            .FirstAsync();

        if (user is null)
        {
            return new DataScopeResult(false, false, []);
        }

        // 超级管理员跨租户管理，直接拥有全部数据范围。
        if (user.IsSuperAdmin)
        {
            return new DataScopeResult(true, true, []);
        }

        // 非超级管理员若不属于当前租户，则拒绝赋予任何数据可见范围，防止跨租户数据泄露。
        if (user.TenantId != TenantContext.CurrentTenantId)
        {
            return new DataScopeResult(false, false, []);
        }

        var roleIds = await _db.Queryable<SysUserRole>()
            .Where(x => x.UserId == userId)
            .Select(x => x.RoleId)
            .ToListAsync();

        // 无角色的用户保守处理为仅能查看本人相关数据，不授予任何机构范围。
        if (roleIds.Count == 0)
        {
            return new DataScopeResult(false, true, []);
        }

        // 只考虑未删除且启用状态的角色，禁用角色的数据范围不生效。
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

        // 仅当存在“本机构及下级”角色时才加载机构表用于构建层级关系，避免无谓查询。
        List<SysOrg> allOrgs = roles.Any(x => x.DataScope is 2 or 3)
            ? await _db.Queryable<SysOrg>()
                .Where(x => !x.IsDeleted)
                .ToListAsync()
            : [];

        // 多角色权限合并采用宽松并集：任一角色授予的范围都加入结果，不做交集收窄。
        foreach (var role in roles)
        {
            switch (role.DataScope)
            {
                case 1:
                    allData = true;
                    break;
                case 2:
                    // 本机构及所有下级机构：用户未分配机构时该角色不贡献任何机构。
                    if (user.OrgId.HasValue)
                    {
                        AddOrgAndDescendants(user.OrgId.Value, allOrgs, orgIds);
                    }
                    break;
                case 3:
                    // 仅本机构，不包含下级机构。
                    if (user.OrgId.HasValue)
                    {
                        orgIds.Add(user.OrgId.Value);
                    }
                    break;
                case 4:
                    includeSelf = true;
                    break;
                case 5:
                    // 自定义数据范围：逐个读取角色配置的机构并并入可见集合。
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

    /// <summary>
    /// 将指定根机构及其全部后代机构加入目标集合。先按 ParentId 对已加载的未删除机构列表分组构建邻接表，
    /// 再从根机构开始广度优先遍历；通过目标集合去重并在已访问节点处提前停止，避免脏数据形成环时死循环。
    /// </summary>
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
            // Add 返回 false 说明该机构已处理过（或存在循环引用），跳过其子节点避免重复入队与无限循环。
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
