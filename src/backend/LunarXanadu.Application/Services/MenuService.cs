using SqlSugar;
using LunarXanadu.Application.Common;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

public class MenuService
{
    private readonly ISqlSugarClient _db;
    private readonly PermissionService _permissionService;

    public MenuService(ISqlSugarClient db, PermissionService permissionService)
    {
        _db = db;
        _permissionService = permissionService;
    }

    public async Task<List<MenuDto>> GetTreeAsync()
    {
        var menus = await _db.Queryable<SysMenu>()
            .Where(x => !x.IsDeleted)
            .OrderBy(x => x.Sort, OrderByType.Asc)
            .OrderBy(x => x.Id, OrderByType.Asc)
            .ToListAsync();

        return TreeBuilder.BuildMenuTree(menus);
    }

    public async Task<MenuDto> GetAsync(long id)
    {
        var menu = await GetEntityAsync(id);
        return TreeBuilder.ToMenuDto(menu);
    }

    public async Task<long> CreateAsync(CreateMenuRequest request, string currentAccount)
    {
        await ValidateAsync(request, null);

        var menu = new SysMenu
        {
            ParentId = request.ParentId,
            Name = request.Name.Trim(),
            Type = request.Type,
            Path = TrimToNull(request.Path),
            Component = TrimToNull(request.Component),
            PermissionCode = TrimToNull(request.PermissionCode),
            Icon = TrimToNull(request.Icon),
            Sort = request.Sort,
            Visible = request.Visible,
            KeepAlive = request.KeepAlive,
            IsExternal = request.IsExternal,
            Status = request.Status,
            Remark = TrimToNull(request.Remark),
            CreateBy = currentAccount,
            CreateTime = DateTime.Now
        };

        var id = await _db.Insertable(menu).ExecuteReturnBigIdentityAsync();
        await _permissionService.InvalidateAllAsync();
        return id;
    }

    public async Task UpdateAsync(long id, UpdateMenuRequest request, string currentAccount)
    {
        var menu = await GetEntityAsync(id);
        await ValidateAsync(request, id);

        var hasChildren = await _db.Queryable<SysMenu>().AnyAsync(x => x.ParentId == id && !x.IsDeleted);
        if (hasChildren && request.Type == 3)
        {
            throw new BusinessException("存在子菜单，不能修改为按钮类型");
        }

        menu.ParentId = request.ParentId;
        menu.Name = request.Name.Trim();
        menu.Type = request.Type;
        menu.Path = TrimToNull(request.Path);
        menu.Component = TrimToNull(request.Component);
        menu.PermissionCode = TrimToNull(request.PermissionCode);
        menu.Icon = TrimToNull(request.Icon);
        menu.Sort = request.Sort;
        menu.Visible = request.Visible;
        menu.KeepAlive = request.KeepAlive;
        menu.IsExternal = request.IsExternal;
        menu.Status = request.Status;
        menu.Remark = TrimToNull(request.Remark);
        menu.UpdateBy = currentAccount;
        menu.UpdateTime = DateTime.Now;
        await _db.Updateable(menu).ExecuteCommandAsync();

        await _permissionService.InvalidateAllAsync();
    }

    public async Task DeleteAsync(long id, string currentAccount)
    {
        var menu = await GetEntityAsync(id);
        var hasChildren = await _db.Queryable<SysMenu>().AnyAsync(x => x.ParentId == id && !x.IsDeleted);
        if (hasChildren)
        {
            throw new BusinessException("存在子菜单，不能删除");
        }

        menu.IsDeleted = true;
        menu.UpdateBy = currentAccount;
        menu.UpdateTime = DateTime.Now;

        await _db.ExecuteInTransactionAsync(async () =>
        {
            await _db.Updateable(menu).ExecuteCommandAsync();
            await _db.Deleteable<SysRoleMenu>().Where(x => x.MenuId == id).ExecuteCommandAsync();
        });

        await _permissionService.InvalidateAllAsync();
    }

    private async Task ValidateAsync(CreateMenuRequest request, long? currentId)
    {
        if (request.ParentId != 0)
        {
            if (currentId.HasValue && request.ParentId == currentId.Value)
            {
                throw new BusinessException("父菜单不能选择自己");
            }

            var parent = await _db.Queryable<SysMenu>().Where(x => x.Id == request.ParentId && !x.IsDeleted).FirstAsync();
            if (parent is null)
            {
                throw new BusinessException("父菜单不存在");
            }

            if (parent.Type == 3)
            {
                throw new BusinessException("按钮类型下不能添加子菜单");
            }

            if (currentId.HasValue)
            {
                var all = await _db.Queryable<SysMenu>()
                    .Where(x => !x.IsDeleted)
                    .Select(x => new { x.Id, x.ParentId })
                    .ToListAsync();
                var parentId = request.ParentId;
                while (parentId != 0)
                {
                    if (parentId == currentId.Value)
                    {
                        throw new BusinessException("父菜单不能选择自己的子节点");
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

        if (request.Type == 3 && string.IsNullOrWhiteSpace(request.PermissionCode))
        {
            throw new BusinessException("按钮类型必须填写权限码");
        }

        if (request.Type == 2 && string.IsNullOrWhiteSpace(request.Path))
        {
            throw new BusinessException("菜单类型必须填写路由路径");
        }

        if (request.Type == 2 && string.IsNullOrWhiteSpace(request.Component))
        {
            throw new BusinessException("菜单类型必须填写组件路径");
        }

    }

    private async Task<SysMenu> GetEntityAsync(long id)
    {
        var menu = await _db.Queryable<SysMenu>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync();
        if (menu is null)
        {
            throw new BusinessException("菜单不存在", 404);
        }

        return menu;
    }

    private static string? TrimToNull(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
