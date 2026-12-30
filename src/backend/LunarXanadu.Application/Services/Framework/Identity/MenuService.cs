// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/Identity/MenuService.cs
// 主要职责：负责全局菜单/路由/按钮权限资源（SysMenu）的树形查询、详情、新增修改软删除，
//           维护菜单树的层级合法性与节点类型字段约束（目录/菜单/按钮），
//           并在菜单变更后清理全部用户权限缓存、删除时同步清理角色菜单关联。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Application.Common;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Framework.Identity;

/// <summary>
/// 菜单资源应用服务：管理前端路由菜单与按钮权限点（SysMenu，节点类型 1 目录/2 菜单/3 按钮）。
/// SysMenu 继承 GlobalEntityBase，是跨租户共享的全局资源，不参与全局租户过滤。
/// 写入时校验父节点存在且非按钮类型、禁止父子成环、按节点类型校验必填字段
/// （按钮必须有权限码，菜单必须有路由路径与组件路径）；菜单数据参与权限码计算，
/// 因此任何新增、修改、删除都会调用 PermissionService.InvalidateAllAsync 清空全部用户权限缓存。
/// </summary>
public class MenuService
{
    /// <summary>SqlSugar 数据库访问客户端，用于菜单、角色菜单关联的查询与写入。</summary>
    private readonly ISqlSugarClient _db;
    /// <summary>权限服务，用于在菜单结构或权限码变化后清空全部用户权限缓存（perm:user:*）。</summary>
    private readonly PermissionService _permissionService;

    /// <summary>
    /// 注入数据库客户端与权限服务；权限服务仅承担缓存失效，不参与菜单持久化。
    /// </summary>
    public MenuService(ISqlSugarClient db, PermissionService permissionService)
    {
        _db = db;
        _permissionService = permissionService;
    }

    /// <summary>
    /// 查询全部未删除菜单并组装为树形结构：先按 Sort 升序、Id 升序加载全局菜单平铺列表，
    /// 再由 TreeBuilder 按 ParentId 挂接子节点并对各层递归排序；父节点缺失的节点作为根节点返回。
    /// 不按状态过滤，禁用菜单也会返回以便管理端展示与编辑。
    /// </summary>
    public async Task<List<MenuDto>> GetTreeAsync()
    {
        var menus = await _db.Queryable<SysMenu>()
            .Where(x => !x.IsDeleted)
            .OrderBy(x => x.Sort, OrderByType.Asc)
            .OrderBy(x => x.Id, OrderByType.Asc)
            .ToListAsync();

        return TreeBuilder.BuildMenuTree(menus);
    }

    /// <summary>
    /// 按主键查询单个未删除菜单的详情并映射为 MenuDto；菜单不存在或已软删除时抛出 404 业务异常。
    /// 仅返回该节点自身信息，不加载子节点树。
    /// </summary>
    public async Task<MenuDto> GetAsync(long id)
    {
        var menu = await GetEntityAsync(id);
        return TreeBuilder.ToMenuDto(menu);
    }

    /// <summary>
    /// 新增菜单节点：先执行校验（父节点存在且非按钮、按钮/菜单类型必填字段齐全；新增无成环风险），
    /// 再对名称去空白并把路径、组件、权限码、图标、备注等可选字段空白归一为 null，
    /// 写入创建人与创建时间后插入并返回新菜单 Id；成功后清空全部用户权限缓存，
    /// 使新权限点立即对所有用户的权限判定生效。本操作仅插入单表，无需显式事务。
    /// </summary>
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

    /// <summary>
    /// 修改菜单节点：加载未删除菜单后执行与新增相同的字段/父节点校验（附加父节点不得为自身或
    /// 自身后代的成环检测）；若该菜单仍存在未删除子节点，则禁止将其类型改为 3（按钮），
    /// 因为按钮不能拥有子节点。随后覆盖各业务字段及更新审计字段，成功后清空全部用户权限缓存。
    /// </summary>
    public async Task UpdateAsync(long id, UpdateMenuRequest request, string currentAccount)
    {
        var menu = await GetEntityAsync(id);
        await ValidateAsync(request, id);

        // 按钮为叶子权限点，若当前节点已有子菜单则改类型会造成非法层级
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

    /// <summary>
    /// 软删除菜单：加载未删除菜单后，如存在未删除子菜单则拒绝删除；
    /// 随后在一个事务内将菜单标记 IsDeleted 并物理删除 SysRoleMenu 中所有引用该菜单的角色授权记录，
    /// 防止角色残留指向已删除菜单的无效绑定；事务成功后清空全部用户权限缓存。
    /// </summary>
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

    /// <summary>
    /// 校验菜单保存请求：当 ParentId 非 0 时校验父菜单未被删除、非自身，且父菜单类型不能是 3（按钮）；
    /// 在更新场景（currentId 非空）会一次性加载全部未删除节点的 Id/ParentId，
    /// 从目标父节点逐级向上回溯，若遇到当前节点则判定存在循环引用并拒绝；
    /// 此外按节点类型校验必填项：类型 3（按钮）必须填写权限码 PermissionCode，
    /// 类型 2（菜单）必须同时填写路由路径 Path 与组件路径 Component。类型 1 目录不强制这两项。
    /// </summary>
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

            // 按钮节点不允许挂子节点，父节点为按钮时直接拒绝
            if (parent.Type == 3)
            {
                throw new BusinessException("按钮类型下不能添加子菜单");
            }

            // 仅更新时可能把父节点指向自己的后代，需要沿 parent 链回溯检测环路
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

        // 按钮承载权限码，缺失权限码会导致无法参与鉴权
        if (request.Type == 3 && string.IsNullOrWhiteSpace(request.PermissionCode))
        {
            throw new BusinessException("按钮类型必须填写权限码");
        }

        // 菜单节点需要可跳转路由与前端组件
        if (request.Type == 2 && string.IsNullOrWhiteSpace(request.Path))
        {
            throw new BusinessException("菜单类型必须填写路由路径");
        }

        if (request.Type == 2 && string.IsNullOrWhiteSpace(request.Component))
        {
            throw new BusinessException("菜单类型必须填写组件路径");
        }

    }

    /// <summary>
    /// 加载未软删除的菜单实体，供详情/更新/删除复用；不存在或已软删除时抛出 404 业务异常。
    /// </summary>
    private async Task<SysMenu> GetEntityAsync(long id)
    {
        var menu = await _db.Queryable<SysMenu>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync();
        if (menu is null)
        {
            throw new BusinessException("菜单不存在", 404);
        }

        return menu;
    }

    /// <summary>
    /// 将可选文本去除首尾空白，空白内容统一归一为 null。
    /// </summary>
    private static string? TrimToNull(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
