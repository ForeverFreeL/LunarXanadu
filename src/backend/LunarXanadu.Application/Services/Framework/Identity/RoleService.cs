// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/Identity/RoleService.cs
// 主要职责：负责角色（SysRole）的分页/启用列表/详情、新增修改软删除、角色所属机构绑定（OrgId）、
//           菜单权限绑定（SysRoleMenu）与自定义数据范围机构绑定（SysRoleDataScopeOrg），
//           并保护超级管理员角色不被改名、禁用或删除；角色或菜单绑定变化后统一清理全部用户的权限缓存。
// ------------------------------------------------------------
using System.Text.Json;
using System.Text.RegularExpressions;
using SqlSugar;
using LunarXanadu.Application.Common;
using LunarXanadu.Application.Services.Framework.Auth;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Framework.Identity;

/// <summary>
/// 角色应用服务：维护角色基础信息、角色所属机构绑定、角色-菜单授权关系与角色自定义数据范围机构。
/// 角色编码全局唯一（含已软删除记录）；角色必须绑定当前租户内未删除机构，列表与详情回填所属机构名称；
/// 超级管理员角色（编码 super_admin）受保护：禁止修改其编码、禁止禁用、禁止删除；
/// 已分配给用户的角色禁止删除（删除前校验 SysUserRole 关联）。
/// 角色的菜单绑定、数据范围或启用状态变更会影响该角色下所有用户的权限判定，
/// 因此写操作成功后会调用 PermissionService.InvalidateAllAsync 清除全部用户权限缓存。
/// 角色实体继承 EntityBase，默认受全局租户过滤器约束；菜单为全局共享资源（GlobalEntityBase）。
/// </summary>
public class RoleService
{
    /// <summary>SqlSugar 数据库访问客户端，用于角色、用户角色关联、角色菜单、角色数据范围及菜单/机构的读写。</summary>
    private readonly ISqlSugarClient _db;
    /// <summary>权限服务，用于在角色变更后清理权限缓存（perm:user:* 前缀），保证授权立即生效。</summary>
    private readonly PermissionService _permissionService;

    /// <summary>菜单编码规则服务：用于查询 sys_role.code 是否配置自动编码并在新增时生成角色编码。</summary>
    private readonly MenuCodeRuleService _menuCodeRuleService;

    /// <summary>租户套餐菜单范围服务：角色可配置菜单只能来自当前租户套餐允许的菜单集合。</summary>
    private readonly TenantMenuScopeService _tenantMenuScope;

    /// <summary>角色编码格式正则：仅允许 2-64 位字母、数字、下划线、冒号或短横线。</summary>
    private static readonly Regex RoleCodeRegex = new("^[a-zA-Z0-9_:-]{2,64}$", RegexOptions.Compiled);

    /// <summary>
    /// 注入数据库访问客户端、权限服务、菜单编码规则服务与租户套餐菜单范围服务；
    /// 权限服务用于缓存失效，编码规则服务用于角色编码自动生成，租户套餐范围服务用于限制角色可选菜单。
    /// </summary>
    public RoleService(
        ISqlSugarClient db,
        PermissionService permissionService,
        MenuCodeRuleService menuCodeRuleService,
        TenantMenuScopeService tenantMenuScope)
    {
        _db = db;
        _permissionService = permissionService;
        _menuCodeRuleService = menuCodeRuleService;
        _tenantMenuScope = tenantMenuScope;
    }

    /// <summary>
    /// 分页查询未删除角色：关键字同时模糊匹配角色编码与角色名称，可按状态筛选，
    /// 结果按 Sort 升序、Id 升序排列，返回 DTO 列表、总数与规范化分页参数。
    /// 返回的 RoleDto 不填充 MenuIds 与 DataScopeOrgIds，详情请调用 GetAsync。
    /// </summary>
    public async Task<PageResult<RoleDto>> GetPageAsync(RoleQuery query)
    {
        var keyword = query.Keyword?.Trim();
        var currentTenantId = TenantContext.CurrentTenantId;
        RefAsync<int> total = 0;

        // ClearFilter 取消全局租户过滤后手动限定当前租户，并合并超级管理员角色（super_admin），
        // 保证每个租户的角色管理列表都能看到超级管理员角色，其余租户角色仍严格隔离。
        var roles = await _db.Queryable<SysRole>()
            .ClearFilter()
            .Where(x => !x.IsDeleted)
            .Where(x => x.TenantId == currentTenantId || x.Code == RoleCodes.SuperAdmin)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x => x.Code.Contains(keyword!) || x.Name.Contains(keyword!))
            .WhereIF(query.Status.HasValue, x => x.Status == query.Status!.Value)
            .OrderBy(x => x.Sort, OrderByType.Asc)
            .OrderBy(x => x.Id, OrderByType.Asc)
            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);

        // 批量回填所属机构名称，避免逐行查询机构表造成 N+1
        var orgNames = await LoadOrgNamesAsync(roles.Select(x => x.OrgId).Distinct().ToList());
        return new PageResult<RoleDto>
        {
            Items = roles.Select(role => ToDto(role, orgNames.GetValueOrDefault(role.OrgId))).ToList(),
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

    /// <summary>
    /// 查询全部未删除且处于启用状态（Status 等于 1）的角色，按 Sort、Id 升序返回并批量回填所属机构名称，
    /// 主要用于用户表单的角色选择下拉等场景；禁用或已软删除的角色不会返回。
    /// </summary>
    public async Task<List<RoleDto>> GetAllAsync()
    {
        var currentTenantId = TenantContext.CurrentTenantId;
        // 与角色分页一致：当前租户角色 + 全局超级管理员角色（super_admin），供用户表单角色下拉与分配角色选择展示。
        var roles = await _db.Queryable<SysRole>()
            .ClearFilter()
            .Where(x => !x.IsDeleted && x.Status == 1)
            .Where(x => x.TenantId == currentTenantId || x.Code == RoleCodes.SuperAdmin)
            .OrderBy(x => x.Sort, OrderByType.Asc)
            .OrderBy(x => x.Id, OrderByType.Asc)
            .ToListAsync();

        var orgNames = await LoadOrgNamesAsync(roles.Select(x => x.OrgId).Distinct().ToList());
        return roles.Select(role => ToDto(role, orgNames.GetValueOrDefault(role.OrgId))).ToList();
    }

    /// <summary>
    /// 查询单个未删除角色的完整详情：除角色基础字段及所属机构名称外，额外加载该角色已绑定的菜单 Id 集合
    /// （MenuIds）与自定义数据范围机构 Id 集合（DataScopeOrgIds），供编辑表单回显使用；
    /// 角色不存在时抛出 404 业务异常。
    /// </summary>
    public async Task<RoleDto> GetAsync(long id)
    {
        var role = await GetEntityAsync(id);
        var orgNames = await LoadOrgNamesAsync([role.OrgId]);
        var dto = ToDto(role, orgNames.GetValueOrDefault(role.OrgId));
        dto.MenuIds = await _db.Queryable<SysRoleMenu>()
            .Where(x => x.RoleId == id)
            .Select(x => x.MenuId)
            .ToListAsync();
        dto.DataScopeOrgIds = await _db.Queryable<SysRoleDataScopeOrg>()
            .Where(x => x.RoleId == id)
            .Select(x => x.OrgId)
            .ToListAsync();
        return dto;
    }

    /// <summary>
    /// 新增角色：校验角色编码全局唯一（包含已软删除记录，重复返回 409）及所属机构为当前租户内有效机构；
    /// 规范化自定义数据范围机构（仅 DataScope 为 5 自定义范围时要求并校验机构列表，其余范围清空）；
    /// 在一个事务内插入角色并批量写入数据范围机构关联，返回新角色 Id。新建角色默认没有菜单权限，
    /// 需另行调用 AssignMenusAsync 绑定菜单。
    /// </summary>
    public async Task<long> CreateAsync(CreateRoleRequest request, string currentAccount)
    {
        var org = await RequireOrgAsync(request.OrgId);
        // 角色管理菜单若配置了 sys_role.code 编码规则，则新增时按规则自动生成编码（即使请求携带编码也以规则结果为准）
        var code = request.Code?.Trim() ?? string.Empty;
        var generated = await _menuCodeRuleService.GenerateByTableAsync("sys_role", "code", new CodeRuleGenerateRequest
        {
            FieldValues = BuildRoleRuleFieldValues(request),
            IsEdit = false
        });
        if (generated is not null)
        {
            code = generated.Code.Trim();
        }

        EnsureRoleCodeValid(code);
        var exists = await _db.Queryable<SysRole>().AnyAsync(x => x.Code == code);
        if (exists)
        {
            throw new BusinessException("角色编码已存在", 409);
        }

        var dataScopeOrgIds = await NormalizeDataScopeOrgIdsAsync(request.DataScope, request.DataScopeOrgIds);

        var role = new SysRole
        {
            Code = code,
            Name = request.Name.Trim(),
            OrgId = org.Id,
            Sort = request.Sort,
            Status = request.Status,
            DataScope = request.DataScope,
            Remark = TrimToNull(request.Remark),
            CreateBy = currentAccount,
            CreateTime = DateTime.Now
        };

        var roleId = 0L;
        await _db.ExecuteInTransactionAsync(async () =>
        {
            roleId = await _db.Insertable(role).ExecuteReturnBigIdentityAsync();
            await ReplaceDataScopeOrgsAsync(roleId, dataScopeOrgIds);
        });

        return roleId;
    }

    /// <summary>
    /// 修改角色：加载未删除角色后校验所属机构为当前租户内有效机构；若其为超级管理员角色则强制要求
    /// 新编码仍等于 super_admin（忽略大小写比较）且状态必须保持启用（1），防止绕过内置管理员权限保护；
    /// 随后校验新编码在其它角色中唯一（排除自身、包含已软删除记录），规范化自定义数据范围机构；
    /// 在一个事务内更新角色及所属机构并整体替换其数据范围机构关联，事务提交后清空全部用户权限缓存。
    /// 本方法不修改角色-菜单绑定，菜单授权需通过 AssignMenusAsync 单独维护。
    /// </summary>
    public async Task UpdateAsync(long id, UpdateRoleRequest request, string currentAccount)
    {
        var role = await GetEntityAsync(id);
        var org = await RequireOrgAsync(request.OrgId);
        // 角色管理菜单配置了 sys_role.code 编码规则时，编辑角色不修改编码，直接沿用数据库中的原编码
        var ruleConfig = await _menuCodeRuleService.GetRuleConfigAsync("sys_role", "code");
        var code = ruleConfig.Configured ? role.Code : (request.Code?.Trim() ?? string.Empty);
        EnsureRoleCodeValid(code);

        // 超级管理员角色是系统最高权限兜底，禁止通过改名或禁用使其失效
        if (role.Code == RoleCodes.SuperAdmin)
        {
            if (!string.Equals(code, RoleCodes.SuperAdmin, StringComparison.OrdinalIgnoreCase))
            {
                throw new BusinessException("不能修改超级管理员角色编码");
            }

            if (request.Status != 1)
            {
                throw new BusinessException("不能禁用超级管理员角色");
            }
        }

        var exists = await _db.Queryable<SysRole>().AnyAsync(x => x.Code == code && x.Id != id);
        if (exists)
        {
            throw new BusinessException("角色编码已存在", 409);
        }

        var dataScopeOrgIds = await NormalizeDataScopeOrgIdsAsync(request.DataScope, request.DataScopeOrgIds);

        role.Code = code;
        role.Name = request.Name.Trim();
        role.OrgId = org.Id;
        role.Sort = request.Sort;
        role.Status = request.Status;
        role.DataScope = request.DataScope;
        role.Remark = TrimToNull(request.Remark);
        role.UpdateBy = currentAccount;
        role.UpdateTime = DateTime.Now;
        await _db.ExecuteInTransactionAsync(async () =>
        {
            await _db.Updateable(role).ExecuteCommandAsync();
            await ReplaceDataScopeOrgsAsync(role.Id, dataScopeOrgIds);
        });

        // 角色状态/数据范围变化影响所有持有该角色的用户，统一失效全员权限缓存
        await _permissionService.InvalidateAllAsync();
    }

    /// <summary>
    /// 软删除角色：禁止删除超级管理员角色；若 SysUserRole 中仍存在该角色的用户绑定记录
    /// （不区分用户是否删除或禁用），拒绝删除并提示“角色已分配给用户，不能删除”；
    /// 校验通过后在一个事务内软删除角色并物理清理其菜单绑定与数据范围机构关联，
    /// 事务提交后清空全部用户权限缓存，避免已授权用户继续命中旧权限。
    /// </summary>
    public async Task DeleteAsync(long id, string currentAccount)
    {
        var role = await GetEntityAsync(id);
        if (role.Code == RoleCodes.SuperAdmin)
        {
            throw new BusinessException("不能删除超级管理员角色");
        }

        var assigned = await _db.Queryable<SysUserRole>().AnyAsync(x => x.RoleId == id);
        if (assigned)
        {
            throw new BusinessException("角色已分配给用户，不能删除");
        }

        if (!DeleteModeContext.UseSoftDelete)
        {
            await _db.ExecuteInTransactionAsync(async () =>
            {
                await _db.Deleteable<SysRole>().Where(x => x.Id == id).ExecuteCommandAsync();
                await _db.Deleteable<SysRoleMenu>().Where(x => x.RoleId == id).ExecuteCommandAsync();
                await _db.Deleteable<SysRoleDataScopeOrg>().Where(x => x.RoleId == id).ExecuteCommandAsync();
            });
            await _permissionService.InvalidateAllAsync();
            return;
        }

        role.IsDeleted = true;
        role.UpdateBy = currentAccount;
        role.UpdateTime = DateTime.Now;

        await _db.ExecuteInTransactionAsync(async () =>
        {
            await _db.Updateable(role).ExecuteCommandAsync();
            await _db.Deleteable<SysRoleMenu>().Where(x => x.RoleId == id).ExecuteCommandAsync();
            await _db.Deleteable<SysRoleDataScopeOrg>().Where(x => x.RoleId == id).ExecuteCommandAsync();
        });

        await _permissionService.InvalidateAllAsync();
    }

    /// <summary>
    /// 查询当前租户角色可分配的菜单树：先读取当前租户套餐允许的菜单 ID 集合（null 表示不限制），
    /// 再查询全部未删除菜单并按套餐范围过滤，最后组装为菜单树；租户套餐存在但未配置任何有效菜单时返回空列表，
    /// 确保角色配置界面只能选择租户套餐授权范围内的菜单。
    /// </summary>
    public async Task<List<MenuDto>> GetAssignableMenusAsync()
    {
        var allowedMenuIds = await _tenantMenuScope.GetAllowedMenuIdsAsync();
        if (allowedMenuIds is not null && allowedMenuIds.Count == 0)
        {
            return [];
        }

        var menus = await _db.Queryable<SysMenu>()
            .Where(x => !x.IsDeleted)
            .OrderBy(x => x.Sort, OrderByType.Asc)
            .OrderBy(x => x.Id, OrderByType.Asc)
            .ToListAsync();
        if (allowedMenuIds is not null)
        {
            menus = menus.Where(x => allowedMenuIds.Contains(x.Id)).ToList();
        }

        return TreeBuilder.BuildMenuTree(menus);
    }

    /// <summary>
    /// 全量替换角色菜单授权：确认角色存在后，对入参 MenuIds 过滤非正数并去重；
    /// 非空时校验所有菜单均存在且未软删除（否则抛出“包含无效的菜单”），并校验所有菜单均在当前租户套餐允许范围内；
    /// 在一个事务内先删除该角色旧的 SysRoleMenu 记录，再批量插入新绑定（空集合表示清空授权）；
    /// 事务成功后清空全部用户权限缓存。未校验菜单的父级链是否完整，调用方需自行保证。
    /// </summary>
    public async Task AssignMenusAsync(long id, AssignMenusRequest request)
    {
        var role = await GetEntityAsync(id);
        var menuIds = (request.MenuIds ?? []).Where(x => x > 0).Distinct().ToList();

        // 全量替换前必须确认所有目标菜单有效，避免写入指向不存在/已删除菜单的脏关联
        if (menuIds.Count > 0)
        {
            var existingCount = await _db.Queryable<SysMenu>()
                .Where(x => menuIds.Contains(x.Id) && !x.IsDeleted)
                .CountAsync();
            if (existingCount != menuIds.Count)
            {
                throw new BusinessException("包含无效的菜单");
            }

            // 角色菜单不得超过当前租户套餐允许的菜单范围，防止绕过前端限制写入套餐外菜单权限
            var allowedMenuIds = await _tenantMenuScope.GetAllowedMenuIdsAsync();
            if (allowedMenuIds is not null && menuIds.Any(menuId => !allowedMenuIds.Contains(menuId)))
            {
                throw new BusinessException("包含当前租户套餐未授权的菜单");
            }
        }

        await _db.ExecuteInTransactionAsync(async () =>
        {
            await _db.Deleteable<SysRoleMenu>().Where(x => x.RoleId == id).ExecuteCommandAsync();
            if (menuIds.Count == 0)
            {
                return;
            }

            var now = DateTime.Now;
            var links = menuIds.Select(menuId => new SysRoleMenu
            {
                RoleId = role.Id,
                MenuId = menuId,
                CreateTime = now
            }).ToList();
            await _db.Insertable(links).ExecuteCommandAsync();
        });

        await _permissionService.InvalidateAllAsync();
    }

    /// <summary>
    /// 构造角色编码规则生成时使用的字段值映射，键使用 sys_role 表真实列名，
    /// 支持规则模板通过 {name}、{sort}、{status}、{data_scope}、{remark} 等占位符引用新增表单字段。
    /// </summary>
    private static Dictionary<string, string?> BuildRoleRuleFieldValues(CreateRoleRequest request)
    {
        return new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["code"] = request.Code?.Trim(),
            ["name"] = request.Name?.Trim(),
            ["org_id"] = request.OrgId?.ToString(),
            ["sort"] = request.Sort.ToString(),
            ["status"] = request.Status.ToString(),
            ["data_scope"] = request.DataScope.ToString(),
            ["remark"] = request.Remark?.Trim()
        };
    }

    /// <summary>
    /// 查询指定角色的接口级数据范围配置：返回系统支持的接口目录（用户列表、组织机构树）及该角色当前覆盖值，
    /// DataScope 为 null 表示该接口继承角色基础数据范围，非空时附带自定义机构编号集合供页面回显。
    /// </summary>
    public async Task<List<RoleApiScopeDto>> GetApiScopesAsync(long roleId)
    {
        _ = await GetEntityAsync(roleId);
        var overrides = await _db.Queryable<SysRoleApiScope>()
            .Where(x => x.RoleId == roleId)
            .ToListAsync();
        return DataScopeApiCatalog.All.Select(item =>
        {
            var matched = overrides.FirstOrDefault(x => string.Equals(x.ApiCode, item.Code, StringComparison.OrdinalIgnoreCase));
            return new RoleApiScopeDto
            {
                ApiCode = item.Code,
                ApiName = item.Name,
                DataScope = matched?.DataScope,
                OrgIds = ParseOrgIdsJson(matched?.OrgIdsJson)
            };
        }).ToList();
    }

    /// <summary>
    /// 保存指定角色的接口级数据范围覆盖：校验角色存在、接口编码属于受支持目录且不重复，
    /// 自定义机构范围复用统一机构校验逻辑；事务内物理删除旧覆盖并插入新覆盖，未提交接口恢复继承角色基础范围。
    /// </summary>
    public async Task SaveApiScopesAsync(long roleId, SaveRoleApiScopesRequest request, string account)
    {
        _ = await GetEntityAsync(roleId);
        var scopes = request.Scopes ?? [];
        var seenCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var now = DateTime.Now;
        var entities = new List<SysRoleApiScope>();
        foreach (var item in scopes)
        {
            var apiCode = item.ApiCode?.Trim() ?? string.Empty;
            if (DataScopeApiCatalog.FindName(apiCode) is null)
            {
                throw new BusinessException($"不支持配置数据范围的接口：{apiCode}");
            }

            if (!seenCodes.Add(apiCode))
            {
                throw new BusinessException($"接口数据范围配置重复：{apiCode}");
            }

            var orgIds = await NormalizeDataScopeOrgIdsAsync(item.DataScope, item.OrgIds);
            var canonicalCode = DataScopeApiCatalog.All
                .First(x => string.Equals(x.Code, apiCode, StringComparison.OrdinalIgnoreCase)).Code;
            entities.Add(new SysRoleApiScope
            {
                RoleId = roleId,
                ApiCode = canonicalCode,
                DataScope = item.DataScope,
                OrgIdsJson = item.DataScope == 5 ? JsonSerializer.Serialize(orgIds) : null,
                CreateBy = account,
                CreateTime = now
            });
        }

        await _db.Ado.BeginTranAsync();
        try
        {
            await _db.Deleteable<SysRoleApiScope>().Where(x => x.RoleId == roleId).ExecuteCommandAsync();
            if (entities.Count > 0)
            {
                await _db.Insertable(entities).ExecuteCommandAsync();
            }

            await _db.Ado.CommitTranAsync();
        }
        catch
        {
            await _db.Ado.RollbackTranAsync();
            throw;
        }
    }

    /// <summary>解析接口级数据范围覆盖中保存的自定义机构 JSON 数组，格式异常时返回空集合。</summary>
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
    /// 校验角色编码非空且符合 2-64 位字母、数字、下划线、冒号或短横线格式；
    /// 在自动编码生成之后执行，防止自定义规则输出非法或过长编码写入角色表。
    /// </summary>
    private static void EnsureRoleCodeValid(string code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            throw new BusinessException("角色编码不能为空");
        }

        if (!RoleCodeRegex.IsMatch(code))
        {
            throw new BusinessException("角色编码需为 2-64 位字母、数字、下划线、冒号或短横线");
        }
    }

    /// <summary>
    /// 规范化并校验角色自定义数据范围机构列表：仅当 DataScope 等于 5（自定义数据范围）时
    /// 保留机构配置，要求至少选择一个有效机构且每个机构均存在并未软删除，否则抛出业务异常；
    /// 其它数据范围（1 全部/2 本机构及下级/3 本机构/4 仅本人）不依赖机构列表，统一返回空集合，
    /// 从而在更新数据范围类型时顺手清理旧的自定义机构关联。
    /// </summary>
    private async Task<List<long>> NormalizeDataScopeOrgIdsAsync(int dataScope, List<long>? orgIds)
    {
        if (dataScope != 5)
        {
            return [];
        }

        var ids = (orgIds ?? []).Where(x => x > 0).Distinct().ToList();
        if (ids.Count == 0)
        {
            throw new BusinessException("自定义数据范围必须至少选择一个机构");
        }

        var existing = await _db.Queryable<SysOrg>()
            .Where(x => ids.Contains(x.Id) && !x.IsDeleted)
            .Select(x => x.Id)
            .ToListAsync();
        if (existing.Count != ids.Count)
        {
            throw new BusinessException("数据范围包含无效的机构");
        }

        return ids;
    }

    /// <summary>
    /// 替换角色自定义数据范围机构关联：先删除该角色全部旧关联，再按传入机构 Id 批量写入
    /// SysRoleDataScopeOrg 记录（空集合时仅执行删除，实现清空）；调用方需保证在事务内执行，
    /// 以便与角色主表更新保持原子性。
    /// </summary>
    private async Task ReplaceDataScopeOrgsAsync(long roleId, List<long> orgIds)
    {
        await _db.Deleteable<SysRoleDataScopeOrg>().Where(x => x.RoleId == roleId).ExecuteCommandAsync();
        if (orgIds.Count == 0)
        {
            return;
        }

        var now = DateTime.Now;
        var links = orgIds.Select(orgId => new SysRoleDataScopeOrg
        {
            RoleId = roleId,
            OrgId = orgId,
            CreateTime = now
        }).ToList();

        await _db.Insertable(links).ExecuteCommandAsync();
    }

    /// <summary>
    /// 加载未软删除的角色实体，供详情/更新/删除/授权复用；不存在或已软删除时抛出 404 业务异常。
    /// </summary>
    private async Task<SysRole> GetEntityAsync(long id)
    {
        var role = await _db.Queryable<SysRole>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync();
        if (role is null)
        {
            throw new BusinessException("角色不存在", 404);
        }

        return role;
    }

    /// <summary>
    /// 校验并加载角色绑定的所属机构：机构主键为空或非正数时抛出“请选择所属机构”，
    /// 再按全局租户过滤器在当前租户下查询未软删除机构，不存在时抛出“所属机构不存在”，返回机构实体供写入 OrgId。
    /// </summary>
    private async Task<SysOrg> RequireOrgAsync(long? orgId)
    {
        if (!orgId.HasValue || orgId.Value <= 0)
        {
            throw new BusinessException("请选择所属机构");
        }

        var org = await _db.Queryable<SysOrg>()
            .Where(x => x.Id == orgId.Value && !x.IsDeleted)
            .FirstAsync();
        if (org is null)
        {
            throw new BusinessException("所属机构不存在");
        }

        return org;
    }

    /// <summary>
    /// 批量解析角色所属机构名称：空集合直接返回空字典；过滤非正数后仅查询当前租户未软删除机构，
    /// 返回机构主键到名称的映射，供角色分页、启用列表与详情回填 OrgName。
    /// </summary>
    private async Task<Dictionary<long, string>> LoadOrgNamesAsync(List<long> orgIds)
    {
        var ids = (orgIds ?? []).Where(x => x > 0).Distinct().ToList();
        if (ids.Count == 0)
        {
            return [];
        }

        // 取消租户过滤按主键批量读取机构名称：超级管理员角色属于平台默认租户，其它租户展示该角色时仍需回填所属机构名称。
        var orgs = await _db.Queryable<SysOrg>()
            .ClearFilter()
            .Where(x => ids.Contains(x.Id) && !x.IsDeleted)
            .Select(x => new { x.Id, x.Name })
            .ToListAsync();
        return orgs.ToDictionary(x => x.Id, x => x.Name);
    }

    /// <summary>
    /// 将角色实体映射为 RoleDto 基础字段（含所属租户、所属机构主键与名称，不含 MenuIds 与 DataScopeOrgIds 关联集合）。
    /// </summary>
    private static RoleDto ToDto(SysRole role, string? orgName = null) => new()
    {
        Id = role.Id,
        TenantId = role.TenantId,
        Code = role.Code,
        Name = role.Name,
        OrgId = role.OrgId,
        OrgName = orgName,
        Sort = role.Sort,
        Status = role.Status,
        DataScope = role.DataScope,
        Remark = role.Remark,
        CreateTime = role.CreateTime
    };

    /// <summary>
    /// 将可选文本去除首尾空白，空白内容统一归一为 null。
    /// </summary>
    private static string? TrimToNull(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
