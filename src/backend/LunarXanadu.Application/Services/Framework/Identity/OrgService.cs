// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/Identity/OrgService.cs
// 主要职责：负责组织机构的树形查询、详情、新增、修改与软删除，并维护机构层级合法性
//           （禁止父子成环、租户内编码唯一、根机构选择租户、子机构继承上级租户）与删除保护（存在下级机构或在职用户时禁止删除）。
// 查询规则：超级管理员机构树合并展示全部租户机构，普通用户仅查询当前租户并按数据范围过滤。
// ------------------------------------------------------------
using Microsoft.Extensions.Logging;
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
/// 租户绑定规则：根机构（ParentId=0）创建时必须选择所属租户；子机构（ParentId!=0）强制继承上级机构 TenantId 且不能修改；
/// 机构所属租户创建后不可变更。写入时还会校验父机构存在且不能形成环、机构编码在当前租户内唯一；删除前检查下级机构与归属用户。
/// </summary>
public class OrgService
{
    /// <summary>SqlSugar 数据库访问客户端，用于查询和写入当前租户下的机构、用户等实体。</summary>
    private readonly ISqlSugarClient _db;
    /// <summary>数据权限服务，用于机构树查询时按接口编码 system:org:list 读取当前用户可见机构范围。</summary>
    private readonly DataScopeService _dataScopeService;
    /// <summary>当前登录用户上下文，用于获取当前用户编号（无登录上下文的内部调用跳过数据范围过滤）。</summary>
    private readonly ICurrentUser _currentUser;
    /// <summary>租户目录：校验机构所属租户存在、启用且未过期，并回填机构列表中的租户名称。</summary>
    private readonly ITenantDirectory _tenantDirectory;
    /// <summary>日志记录器：记录超级管理员全租户机构树加载时跳过异常独立库的告警。</summary>
    private readonly ILogger<OrgService> _logger;

    /// <summary>
    /// 注入数据库访问客户端、数据权限服务、当前用户上下文、租户目录与日志记录器；构造时不查询机构数据。
    /// </summary>
    public OrgService(
        ISqlSugarClient db,
        DataScopeService dataScopeService,
        ICurrentUser currentUser,
        ITenantDirectory tenantDirectory,
        ILogger<OrgService> logger)
    {
        _db = db;
        _dataScopeService = dataScopeService;
        _currentUser = currentUser;
        _tenantDirectory = tenantDirectory;
        _logger = logger;
    }

    /// <summary>
    /// 查询未删除机构并组装为层级树：
    /// 超级管理员（平台级账号）需要查看所有租户的机构：从主库查询默认/共享租户机构（ClearFilter 取消当前租户过滤），
    /// 再逐个打开已启用独立库租户数据库查询各自机构，按租户分组分别建树后合并为多租户根节点列表，并回填租户名称；
    /// 普通用户仅在当前租户内（全局租户过滤器）查询，再按接口 system:org:list 数据范围过滤可见机构
    /// （全部范围不过滤；其他范围保留范围机构以及仅本人口径下当前用户所属机构），最后交给 TreeBuilder 组装层级。
    /// </summary>
    /// <param name="allTenants">是否返回全部租户机构：仅平台超级管理员传 true 时合并展示全部租户机构；其余情况只查询当前租户机构。</param>
    public async Task<List<OrgDto>> GetTreeAsync(bool allTenants = false)
    {
        if (allTenants && _currentUser.IsSuperAdmin)
        {
            return await GetAllTenantsOrgTreeAsync();
        }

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

        var tree = TreeBuilder.BuildOrgTree(orgs);
        // 批量回填租户名称，供机构列表展示每个根/子机构实际绑定的租户。
        await FillTenantNamesAsync(tree);
        return tree;
    }

    /// <summary>
    /// 超级管理员全租户机构树：读取平台默认租户与共享库租户在主库中的全部未删除机构，再遍历启用中的独立库租户，
    /// 通过 ITenantDirectory 创建各自数据库连接并 ClearFilter 查询其归属租户的机构；单个独立库打开失败时记录告警并跳过。
    /// 结果按租户编号分组，每组单独调用 TreeBuilder 建树，避免不同独立库的自增主键重复导致跨租户节点被错误挂接；
    /// 最后合并为根节点列表并回填每个节点的租户名称，供机构管理页超级管理员一次查看全部租户机构。
    /// </summary>
    private async Task<List<OrgDto>> GetAllTenantsOrgTreeAsync()
    {
        var tenants = await _tenantDirectory.GetAllTenantsAsync();
        var tenantMap = tenants.ToDictionary(x => x.Id);
        var allOrgs = new List<SysOrg>();

        // 主库：显式按默认租户 1 创建主库连接，避免当前请求上下文处于独立库租户时误连独立库。
        using (var mainClient = await _tenantDirectory.CreateClientAsync(1))
        {
            var mainOrgs = await mainClient.Queryable<SysOrg>()
                .ClearFilter()
                .Where(x => !x.IsDeleted)
                .ToListAsync();
            foreach (var org in mainOrgs)
            {
                // 只纳入默认租户与共享库租户的机构；独立库租户以各自数据库查询结果为准，避免重复或历史残留行。
                if (tenantMap.TryGetValue(org.TenantId, out var tenant) && !tenant.IndependentDatabase)
                {
                    allOrgs.Add(org);
                }
            }
        }

        // 独立库租户：逐个连接并仅取 TenantId 等于该租户的机构，坏库跳过不阻断其他租户机构展示。
        foreach (var tenant in tenants.Where(x => x.IndependentDatabase && x.Status == 1))
        {
            try
            {
                using var client = await _tenantDirectory.CreateClientAsync(tenant.Id);
                var tenantOrgs = await client.Queryable<SysOrg>()
                    .ClearFilter()
                    .Where(x => x.TenantId == tenant.Id && !x.IsDeleted)
                    .ToListAsync();
                allOrgs.AddRange(tenantOrgs);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "加载独立库租户 {TenantId} 机构树失败，已跳过该租户", tenant.Id);
            }
        }

        var result = new List<OrgDto>();
        foreach (var group in allOrgs.GroupBy(x => x.TenantId).OrderBy(g => g.Key))
        {
            var tenantName = tenantMap.TryGetValue(group.Key, out var tenantInfo) ? tenantInfo.Name : null;
            var tree = TreeBuilder.BuildOrgTree(group.OrderBy(x => x.Sort).ThenBy(x => x.Id));
            FillTenantName(tree, tenantName);
            result.AddRange(tree);
        }
        return result;
    }

    /// <summary>
    /// 递归为指定机构树节点集合写入租户名称，供超级管理员全租户机构树直接按分组填充展示。
    /// </summary>
    private static void FillTenantName(IEnumerable<OrgDto> nodes, string? tenantName)
    {
        foreach (var node in nodes)
        {
            node.TenantName = tenantName;
            if (node.Children.Count > 0) FillTenantName(node.Children, tenantName);
        }
    }

    /// <summary>
    /// 按主键查询单个未删除机构的详情；不存在或已软删除时抛出 404 业务异常。
    /// 返回机构自身字段并回填所属租户名称，不包含子节点集合。
    /// </summary>
    public async Task<OrgDto> GetAsync(long id)
    {
        var org = await GetEntityAsync(id);
        var dto = TreeBuilder.ToOrgDto(org);
        var tenant = await _tenantDirectory.GetTenantAsync(org.TenantId);
        dto.TenantName = tenant?.Name;
        return dto;
    }

    /// <summary>
    /// 创建机构：根机构（ParentId=0）必须提交 TenantId，超级管理员所选租户需与当前租户上下文一致（前端通过 X-Tenant-Id 切换），
    /// 普通管理员只能为当前租户创建根机构；子机构（ParentId!=0）强制继承父机构 TenantId，若提交了不同 TenantId 则拒绝。
    /// 随后校验租户存在且启用未过期、父节点存在与编码在当前租户内唯一，写入机构并返回新 Id。
    /// </summary>
    public async Task<long> CreateAsync(CreateOrgRequest request, string currentAccount)
    {
        var tenantId = await ResolveCreateTenantIdAsync(request);
        await EnsureTenantAvailableAsync(tenantId);
        await ValidateAsync(request, null);

        var org = new SysOrg
        {
            TenantId = tenantId,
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
    /// 更新机构：机构所属租户创建后不可修改，提交的 TenantId 必须与当前机构一致；根机构（ParentId=0）需回传租户选择值，
    /// 子机构变更上级时新父机构必须属于同一租户；随后校验父机构不得为自身或后代、编码在当前租户内排除自身后唯一，
    /// 覆盖可编辑字段并记录修改人/时间。上级机构调整不会级联修改下级 ParentId，TenantId 始终保持不变。
    /// </summary>
    public async Task UpdateAsync(long id, UpdateOrgRequest request, string currentAccount)
    {
        var org = await GetEntityAsync(id);
        if (request.TenantId is > 0 && request.TenantId.Value != org.TenantId)
        {
            throw new BusinessException("机构所属租户创建后不可修改");
        }
        // 根机构必须保留租户选择值：新建根/提升为根时前端回传当前所属租户；未回传视为未选择租户。
        if (request.ParentId == 0 && (!request.TenantId.HasValue || request.TenantId.Value <= 0))
        {
            throw new BusinessException("根机构必须选择所属租户");
        }
        if (request.ParentId != 0)
        {
            var parent = await _db.Queryable<SysOrg>().Where(x => x.Id == request.ParentId && !x.IsDeleted).FirstAsync();
            if (parent is null) throw new BusinessException("父机构不存在");
            if (parent.TenantId != org.TenantId) throw new BusinessException("上级机构必须属于同一租户");
        }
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

        if (!DeleteModeContext.UseSoftDelete)
        {
            await _db.Deleteable<SysOrg>().Where(x => x.Id == id).ExecuteCommandAsync();
            return;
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
        // 唯一性校验范围包含已软删除记录（与 (tenant_id, code) 唯一索引及全局租户过滤口径一致，仅当前租户内判重），更新时排除自身
        var exists = currentId.HasValue
            ? await _db.Queryable<SysOrg>().AnyAsync(x => x.Code == code && x.Id != currentId.Value)
            : await _db.Queryable<SysOrg>().AnyAsync(x => x.Code == code);
        if (exists)
        {
            throw new BusinessException("机构编码已存在", 409);
        }
    }

    /// <summary>
    /// 解析新建机构的所属租户：根机构必须显式选择 TenantId，普通管理员只能选择当前登录租户，
    /// 超级管理员选择其他租户时须已在请求中通过 X-Tenant-Id 切换到该租户上下文；子机构强制继承父机构 TenantId，
    /// 若请求携带的 TenantId 与父机构不同则拒绝，确保子机构默认绑定上级机构租户且不能修改。
    /// </summary>
    private async Task<long> ResolveCreateTenantIdAsync(CreateOrgRequest request)
    {
        var currentTenantId = TenantContext.CurrentTenantId;
        if (request.ParentId == 0)
        {
            if (!request.TenantId.HasValue || request.TenantId.Value <= 0)
            {
                throw new BusinessException("根机构必须选择所属租户");
            }
            var selectedTenantId = request.TenantId.Value;
            if (!_currentUser.IsSuperAdmin && selectedTenantId != currentTenantId)
            {
                throw new BusinessException("无权为其他租户创建机构", 403);
            }
            if (_currentUser.IsSuperAdmin && selectedTenantId != currentTenantId)
            {
                throw new BusinessException("所选租户与当前租户上下文不一致，请先切换到目标租户后再创建根机构");
            }
            return selectedTenantId;
        }

        var parent = await _db.Queryable<SysOrg>().Where(x => x.Id == request.ParentId && !x.IsDeleted).FirstAsync()
            ?? throw new BusinessException("父机构不存在");
        if (request.TenantId is > 0 && request.TenantId.Value != parent.TenantId)
        {
            throw new BusinessException("子机构租户默认继承上级机构，不能修改");
        }
        return parent.TenantId;
    }

    /// <summary>
    /// 校验目标租户存在、处于启用状态且未过期，防止把机构绑定到已删除、已停用或已过期的租户。
    /// </summary>
    private async Task EnsureTenantAvailableAsync(long tenantId)
    {
        var tenant = await _tenantDirectory.GetTenantAsync(tenantId);
        if (tenant is null || tenant.Status != 1 || (tenant.ExpireTime.HasValue && tenant.ExpireTime.Value <= DateTime.Now))
        {
            throw new BusinessException("所属租户不存在、已停用或已过期");
        }
    }

    /// <summary>
    /// 递归为机构树节点回填所属租户名称：从租户目录读取所有租户 Id-名称映射，节点租户不存在时保留 null。
    /// </summary>
    private async Task FillTenantNamesAsync(List<OrgDto> nodes)
    {
        if (nodes.Count == 0) return;
        var tenantNames = (await _tenantDirectory.GetAllTenantsAsync()).ToDictionary(x => x.Id, x => x.Name);
        void Fill(IEnumerable<OrgDto> items)
        {
            foreach (var item in items)
            {
                if (tenantNames.TryGetValue(item.TenantId, out var name)) item.TenantName = name;
                if (item.Children.Count > 0) Fill(item.Children);
            }
        }
        Fill(nodes);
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
