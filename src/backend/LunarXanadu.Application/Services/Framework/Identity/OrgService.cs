// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/Identity/OrgService.cs
// 主要职责：负责组织机构的树形查询、详情、新增、修改与软删除，并维护机构层级合法性
//           （禁止父子成环、编码唯一）与删除保护（存在下级机构或在职用户时禁止删除）。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Application.Common;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Framework.Identity;

/// <summary>
/// 组织机构应用服务：面向系统管理模块提供机构（SysOrg）的树形列表、单条查询、创建、更新和软删除能力。
/// 机构数据继承自 EntityBase，自动受 SqlSugar 全局租户过滤器约束，仅操作当前租户内未软删除的记录。
/// 写入时会校验父机构存在且不能形成环、机构编码全局唯一；删除前会检查是否存在未删除的下级机构
/// 及归属该机构的未删除用户，避免产生孤儿数据或破坏用户数据范围计算。
/// </summary>
public class OrgService
{
    /// <summary>SqlSugar 数据库访问客户端，用于查询和写入当前租户下的机构、用户等实体。</summary>
    private readonly ISqlSugarClient _db;
    /// <summary>数据权限服务，用于机构树查询时按接口编码 system:org:list 读取当前用户可见机构范围。</summary>
    private readonly DataScopeService _dataScopeService;
    /// <summary>当前登录用户上下文，用于获取当前用户编号（无登录上下文的内部调用跳过数据范围过滤）。</summary>
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 注入数据库访问客户端、数据权限服务与当前用户上下文；构造时不查询机构数据。
    /// </summary>
    public OrgService(ISqlSugarClient db, DataScopeService dataScopeService, ICurrentUser currentUser)
    {
        _db = db;
        _dataScopeService = dataScopeService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 查询未删除机构并组装为层级树：先按 Sort 升序、Id 升序加载平铺数据，
    /// 再按当前用户在接口 system:org:list 上的数据范围过滤可见机构（超级管理员或全部范围不过滤；
    /// 其他范围保留范围机构以及仅本人口径下当前用户所属机构），最后交给 TreeBuilder 组装层级。
    /// </summary>
    public async Task<List<OrgDto>> GetTreeAsync()
    {
        var orgs = await _db.Queryable<SysOrg>()
            .Where(x => !x.IsDeleted)
            .OrderBy(x => x.Sort, OrderByType.Asc)
            .OrderBy(x => x.Id, OrderByType.Asc)
            .ToListAsync();

        var userId = _currentUser.UserId;
        if (userId.HasValue)
        {
            var scope = await _dataScopeService.GetUserScopeAsync(userId.Value, DataScopeApiCatalog.OrgTree);
            if (!scope.AllData)
            {
                var allowedIds = new HashSet<long>(scope.OrgIds);
                if (scope.IncludeSelf)
                {
                    var user = await _db.Queryable<SysUser>()
                        .ClearFilter()
                        .Where(x => x.Id == userId.Value && !x.IsDeleted)
                        .Select(x => new { x.OrgId })
                        .FirstAsync();
                    if (user?.OrgId is long selfOrgId)
                    {
                        allowedIds.Add(selfOrgId);
                    }
                }

                orgs = orgs.Where(x => allowedIds.Contains(x.Id)).ToList();
            }
        }

        return TreeBuilder.BuildOrgTree(orgs);
    }

    /// <summary>
    /// 按主键查询单个未删除机构的详情；不存在或已软删除时抛出 404 业务异常。
    /// 仅返回当前机构自身字段，不包含子节点集合。
    /// </summary>
    public async Task<OrgDto> GetAsync(long id)
    {
        var org = await GetEntityAsync(id);
        return TreeBuilder.ToOrgDto(org);
    }

    /// <summary>
    /// 创建机构：先执行父节点存在性与编码唯一性校验（不含环检测，因为尚无当前节点），
    /// 再对名称、编码、负责人、电话、邮箱、备注做去首尾空白（可选项空白归一为 null），
    /// 记录创建人与创建时间后插入并返回新机构 Id。
    /// </summary>
    public async Task<long> CreateAsync(CreateOrgRequest request, string currentAccount)
    {
        await ValidateAsync(request, null);

        var org = new SysOrg
        {
            ParentId = request.ParentId,
            Name = request.Name.Trim(),
            Code = request.Code.Trim(),
            Sort = request.Sort,
            Leader = TrimToNull(request.Leader),
            Phone = TrimToNull(request.Phone),
            Email = TrimToNull(request.Email),
            Status = request.Status,
            Remark = TrimToNull(request.Remark),
            CreateBy = currentAccount,
            CreateTime = DateTime.Now
        };

        return await _db.Insertable(org).ExecuteReturnBigIdentityAsync();
    }

    /// <summary>
    /// 更新机构：先加载未删除实体并校验（含“父机构不得为自己或自身后代”的成环检测与编码唯一性，
    /// 编码唯一性校验排除当前机构自身），随后覆盖可编辑字段并记录更新人与更新时间。
    /// 说明：上级机构调整不会级联修改下级机构的 ParentId；本方法不清理或重建任何数据范围缓存。
    /// </summary>
    public async Task UpdateAsync(long id, UpdateOrgRequest request, string currentAccount)
    {
        var org = await GetEntityAsync(id);
        await ValidateAsync(request, id);

        org.ParentId = request.ParentId;
        org.Name = request.Name.Trim();
        org.Code = request.Code.Trim();
        org.Sort = request.Sort;
        org.Leader = TrimToNull(request.Leader);
        org.Phone = TrimToNull(request.Phone);
        org.Email = TrimToNull(request.Email);
        org.Status = request.Status;
        org.Remark = TrimToNull(request.Remark);
        org.UpdateBy = currentAccount;
        org.UpdateTime = DateTime.Now;
        await _db.Updateable(org).ExecuteCommandAsync();
    }

    /// <summary>
    /// 软删除机构：先确认机构存在，再拒绝仍有未删除下级机构的场景（“存在下级机构，不能删除”），
    /// 并拒绝仍挂有未删除用户的场景（“机构下存在用户，不能删除”），防止破坏组织树与用户归属。
    /// 校验通过后仅将 IsDeleted 置为 true 并记录更新审计字段，不物理删除记录。
    /// </summary>
    public async Task DeleteAsync(long id, string currentAccount)
    {
        var org = await GetEntityAsync(id);

        var hasChildren = await _db.Queryable<SysOrg>().AnyAsync(x => x.ParentId == id && !x.IsDeleted);
        if (hasChildren)
        {
            throw new BusinessException("存在下级机构，不能删除");
        }

        var hasUsers = await _db.Queryable<SysUser>().AnyAsync(x => x.OrgId == id && !x.IsDeleted);
        if (hasUsers)
        {
            throw new BusinessException("机构下存在用户，不能删除");
        }

        org.IsDeleted = true;
        org.UpdateBy = currentAccount;
        org.UpdateTime = DateTime.Now;
        await _db.Updateable(org).ExecuteCommandAsync();
    }

    /// <summary>
    /// 校验机构保存请求：当 ParentId 非 0（非根节点）时校验父机构未被删除、不是自身，
    /// 并在更新场景（currentId 非空）沿 ParentId 向上回溯，若遇到当前节点则判定为环并拒绝；
    /// 同时校验机构编码在未删除数据中唯一（更新时排除自身），重复返回 409。
    /// </summary>
    private async Task ValidateAsync(CreateOrgRequest request, long? currentId)
    {
        if (request.ParentId != 0)
        {
            if (currentId.HasValue && request.ParentId == currentId.Value)
            {
                throw new BusinessException("父机构不能选择自己");
            }

            var parent = await _db.Queryable<SysOrg>().Where(x => x.Id == request.ParentId && !x.IsDeleted).FirstAsync();
            if (parent is null)
            {
                throw new BusinessException("父机构不存在");
            }

            // 仅在更新时存在形成环路的风险：一次加载全部节点，从目标父节点逐级向上回溯
            if (currentId.HasValue)
            {
                var all = await _db.Queryable<SysOrg>()
                    .Where(x => !x.IsDeleted)
                    .Select(x => new { x.Id, x.ParentId })
                    .ToListAsync();
                var parentId = request.ParentId;
                while (parentId != 0)
                {
                    if (parentId == currentId.Value)
                    {
                        throw new BusinessException("父机构不能选择自己的子节点");
                    }

                    var node = all.FirstOrDefault(x => x.Id == parentId);
                    if (node is null)
                    {
                        break;
                    }

                    parentId = node.ParentId;
                }
            }
        }

        var code = request.Code.Trim();
        // 唯一性校验范围包含已软删除记录（与数据库唯一索引 ux_sys_org_code 口径一致），更新时排除自身
        var exists = currentId.HasValue
            ? await _db.Queryable<SysOrg>().AnyAsync(x => x.Code == code && x.Id != currentId.Value)
            : await _db.Queryable<SysOrg>().AnyAsync(x => x.Code == code);
        if (exists)
        {
            throw new BusinessException("机构编码已存在", 409);
        }
    }

    /// <summary>
    /// 加载未软删除的机构实体，用于后续更新/删除操作；记录不存在（含已软删除）时抛出 404 业务异常。
    /// </summary>
    private async Task<SysOrg> GetEntityAsync(long id)
    {
        var org = await _db.Queryable<SysOrg>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync();
        if (org is null)
        {
            throw new BusinessException("机构不存在", 404);
        }

        return org;
    }

    /// <summary>
    /// 将可选文本字段去除首尾空白，空白字符串统一转为 null，避免库中出现仅含空格的无效值。
    /// </summary>
    private static string? TrimToNull(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
