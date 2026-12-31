// ------------------------------------------------------------
// 文件说明：DataScopeService.cs 负责计算用户在数据权限层面的可见范围：综合用户是否超级管理员、
//          租户归属以及各生效角色的 DataScope 配置（全部数据、本机构及下级、仅本机构、仅本人、自定义机构），
//          合并产出 DataScopeResult 供业务查询拼接过滤条件。
// ------------------------------------------------------------
using System.Text.Json;
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Framework.Auth;

/// <summary>
/// 支持接口级数据范围覆盖的业务接口目录：只有目录内的接口编码允许在角色管理中配置独立数据范围，
/// 业务查询调用 DataScopeService 时传入对应编码即可读取覆盖配置，未配置时沿用角色基础数据范围。
/// </summary>
public static class DataScopeApiCatalog
{
    /// <summary>用户列表与用户导出接口编码，同时作为 UserService 数据范围计算标识。</summary>
    public const string UserList = "system:user:list";
    /// <summary>组织机构树查询接口编码，同时作为 OrgService 数据范围计算标识。</summary>
    public const string OrgTree = "system:org:list";
    /// <summary>在线表单提交数据列表、导出与单条操作接口编码，作为 FormService 行级数据权限计算标识。</summary>
    public const string FormDataList = "system:form:data";
    /// <summary>支付订单列表、详情与操作接口编码，作为 PaymentService 行级数据权限计算标识。</summary>
    public const string PayOrderList = "pay:order:list";
    /// <summary>系统公告列表、详情与维护接口编码，作为 NoticeService 行级数据权限计算标识。</summary>
    public const string NoticeList = "system:notice:list";
    /// <summary>定时任务列表、详情、操作与执行日志接口编码，作为 JobService 行级数据权限计算标识。</summary>
    public const string JobList = "system:job:list";

    /// <summary>所有受支持的接口数据范围配置项（编码与中文名称），供角色配置界面展示与后端校验。</summary>
    public static readonly IReadOnlyList<(string Code, string Name)> All = new[]
    {
        (UserList, "用户列表与导出"),
        (OrgTree, "组织机构树"),
        (FormDataList, "在线表单数据"),
        (PayOrderList, "支付订单"),
        (NoticeList, "系统公告"),
        (JobList, "定时任务")
    };

    /// <summary>按接口编码查找中文名称，不存在时返回 null，用于校验请求中的 ApiCode 是否受支持。</summary>
    public static string? FindName(string? apiCode)
        => All.FirstOrDefault(x => string.Equals(x.Code, apiCode?.Trim(), StringComparison.OrdinalIgnoreCase))
            .Name is { Length: > 0 } name ? name : null;
}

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
    /// <summary>当前登录用户上下文：超级管理员直接按 JWT 超管标记返回全部数据范围，不依赖当前租户数据库中的用户记录。</summary>
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 注入数据库访问入口与当前登录用户上下文，构造时不查询数据也不缓存机构树。
    /// </summary>
    public DataScopeService(ISqlSugarClient db, ICurrentUser currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 计算指定用户在当前租户下的数据可见范围。先跨租户过滤器读取未删除用户：
    /// 用户不存在返回空范围（AllData=false、IncludeSelf=false、OrgIds 为空）；超级管理员返回全部数据；
    /// 非超级管理员若 TenantId 与当前租户不一致则返回空范围。随后取用户启用角色（未删除且 Status=1）：
    /// 无关联角色或无有效角色时返回“仅本人”范围（IncludeSelf=true）。否则遍历角色合并各角色权限：
    /// DataScope=1 置 AllData；2 把用户所属机构及全部后代机构加入集合；3 只加入用户所属机构；
    /// 4 置 IncludeSelf；5 查询 SysRoleDataScopeOrg 把该角色自定义机构加入集合。
    /// 传入 apiCode 时优先读取角色在 sys_role_api_scope 中针对该接口的覆盖范围，没有覆盖配置时沿用角色基础范围。
    /// 返回合并后的全部数据标志、本人可见标志与机构 ID 集合。
    /// </summary>
    public async Task<DataScopeResult> GetUserScopeAsync(long userId, string? apiCode = null)
    {
        // 超级管理员不参与数据权限过滤：切换到共享库或独立库租户后，当前作用域数据库可能不存在超管本人记录，
        // 或存在主键相同的租户管理员记录，因此直接依据 JWT 超管标记返回全部数据，无需查询角色与机构范围。
        if (_currentUser.IsSuperAdmin && _currentUser.UserId == userId)
        {
            return new DataScopeResult(true, true, []);
        }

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

        // 读取当前接口编码对应的角色覆盖配置：同一角色同一接口最多一条记录，未配置则沿用角色基础数据范围。
        var normalizedApiCode = apiCode?.Trim();
        var apiOverrides = string.IsNullOrWhiteSpace(normalizedApiCode)
            ? new List<SysRoleApiScope>()
            : await _db.Queryable<SysRoleApiScope>()
                .Where(x => roleIds.Contains(x.RoleId) && x.ApiCode == normalizedApiCode)
                .ToListAsync();

        var effectiveRoles = roles.Select(role => new
        {
            Role = role,
            Scope = apiOverrides.FirstOrDefault(x => x.RoleId == role.Id)?.DataScope ?? role.DataScope,
            Override = apiOverrides.FirstOrDefault(x => x.RoleId == role.Id)
        }).ToList();

        // 仅当存在“本机构及下级”或“仅本机构”范围时才加载机构表用于构建层级关系，避免无谓查询。
        List<SysOrg> allOrgs = effectiveRoles.Any(x => x.Scope is 2 or 3)
            ? await _db.Queryable<SysOrg>()
                .Where(x => !x.IsDeleted)
                .ToListAsync()
            : [];

        // 多角色权限合并采用宽松并集：任一角色授予的范围都加入结果，不做交集收窄。
        foreach (var item in effectiveRoles)
        {
            switch (item.Scope)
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
                    List<long> customOrgIds;
                    if (item.Override is not null)
                    {
                        // 接口级覆盖为自定义机构范围时使用覆盖记录中保存的机构 JSON；解析失败按无机构处理。
                        customOrgIds = ParseOrgIdsJson(item.Override.OrgIdsJson);
                    }
                    else
                    {
                        // 未覆盖时沿用角色基础自定义范围配置。
                        customOrgIds = await _db.Queryable<SysRoleDataScopeOrg>()
                            .Where(x => x.RoleId == item.Role.Id)
                            .Select(x => x.OrgId)
                            .ToListAsync();
                    }

                    foreach (var orgId in customOrgIds)
                    {
                        orgIds.Add(orgId);
                    }
                    break;
            }
        }

        return new DataScopeResult(allData, includeSelf, orgIds);
    }

    /// <summary>解析接口级自定义机构 JSON 数组，格式非法或为空时返回空集合，避免坏配置中断权限计算。</summary>
    private static List<long> ParseOrgIdsJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<long>>(json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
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
