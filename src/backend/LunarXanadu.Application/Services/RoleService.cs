// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/RoleService.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Application.Common;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

/// <summary>
/// RoleService：应用服务/处理器（src/backend/LunarXanadu.Application/Services/RoleService.cs）
/// </summary>
public class RoleService
{
    private readonly ISqlSugarClient _db;
    private readonly PermissionService _permissionService;

    /// <summary>
    /// 构造函数：初始化 RoleService 实例及其依赖
    /// </summary>
    public RoleService(ISqlSugarClient db, PermissionService permissionService)
    {
        _db = db;
        _permissionService = permissionService;
    }

    /// <summary>
    /// 分页查询（RoleService.GetPageAsync）
    /// </summary>
    public async Task<PageResult<RoleDto>> GetPageAsync(RoleQuery query)
    {
        var keyword = query.Keyword?.Trim();
        RefAsync<int> total = 0;

        var roles = await _db.Queryable<SysRole>()
            .Where(x => !x.IsDeleted)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x => x.Code.Contains(keyword!) || x.Name.Contains(keyword!))
            .WhereIF(query.Status.HasValue, x => x.Status == query.Status!.Value)
            .OrderBy(x => x.Sort, OrderByType.Asc)
            .OrderBy(x => x.Id, OrderByType.Asc)
            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);

        return new PageResult<RoleDto>
        {
            Items = roles.Select(ToDto).ToList(),
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

    /// <summary>
    /// 获取全部（RoleService.GetAllAsync）
    /// </summary>
    public async Task<List<RoleDto>> GetAllAsync()
    {
        var roles = await _db.Queryable<SysRole>()
            .Where(x => !x.IsDeleted && x.Status == 1)
            .OrderBy(x => x.Sort, OrderByType.Asc)
            .OrderBy(x => x.Id, OrderByType.Asc)
            .ToListAsync();

        return roles.Select(ToDto).ToList();
    }

    /// <summary>
    /// 获取（RoleService.GetAsync）
    /// </summary>
    public async Task<RoleDto> GetAsync(long id)
    {
        var role = await GetEntityAsync(id);
        var dto = ToDto(role);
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
    /// 创建（RoleService.CreateAsync）
    /// </summary>
    public async Task<long> CreateAsync(CreateRoleRequest request, string currentAccount)
    {
        var code = request.Code.Trim();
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
    /// 更新（RoleService.UpdateAsync）
    /// </summary>
    public async Task UpdateAsync(long id, UpdateRoleRequest request, string currentAccount)
    {
        var role = await GetEntityAsync(id);
        var code = request.Code.Trim();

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

        await _permissionService.InvalidateAllAsync();
    }

    /// <summary>
    /// 删除（RoleService.DeleteAsync）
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
    /// Assign 菜单（RoleService.AssignMenusAsync）
    /// </summary>
    public async Task AssignMenusAsync(long id, AssignMenusRequest request)
    {
        var role = await GetEntityAsync(id);
        var menuIds = (request.MenuIds ?? []).Where(x => x > 0).Distinct().ToList();

        if (menuIds.Count > 0)
        {
            var existingCount = await _db.Queryable<SysMenu>()
                .Where(x => menuIds.Contains(x.Id) && !x.IsDeleted)
                .CountAsync();
            if (existingCount != menuIds.Count)
            {
                throw new BusinessException("包含无效的菜单");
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
    /// 规范化数据范围机构编号列表（RoleService.NormalizeDataScopeOrgIdsAsync）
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
    /// Replace 数据范围 Orgs（RoleService.ReplaceDataScopeOrgsAsync）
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
    /// 获取实体（RoleService.GetEntityAsync）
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
    /// 转换为 DTO（RoleService.ToDto）
    /// </summary>
    private static RoleDto ToDto(SysRole role) => new()
    {
        Id = role.Id,
        Code = role.Code,
        Name = role.Name,
        Sort = role.Sort,
        Status = role.Status,
        DataScope = role.DataScope,
        Remark = role.Remark,
        CreateTime = role.CreateTime
    };

    /// <summary>
    /// Trim 转 Null（RoleService.TrimToNull）
    /// </summary>
    private static string? TrimToNull(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
