// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/Identity/MenuService.cs
// 主要职责：负责全局菜单/路由/按钮权限资源（SysMenu）的树形查询、详情、新增修改软删除，
//           维护菜单树的层级合法性与节点类型字段约束（目录/菜单/按钮），
//           并在菜单变更后清理全部用户权限缓存、删除时同步清理角色菜单关联。
// ------------------------------------------------------------
using System.Text.Json;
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

    /// <summary>菜单编码规则服务：校验菜单绑定的数据表、目标字段与规则模板是否合法。</summary>
    private readonly MenuCodeRuleService _codeRuleService;

    /// <summary>打印数据源服务：校验菜单绑定的数据表或数据库视图真实存在且类型匹配。</summary>
    private readonly LunarXanadu.Application.Services.Modules.Print.PrintDataSourceService _printDataSourceService;

    /// <summary>
    /// 注入数据库客户端、权限服务、编码规则服务与打印数据源服务；权限服务承担缓存失效，
    /// 编码规则服务校验编码配置合法性，打印数据源服务校验菜单数据绑定配置合法性。
    /// </summary>
    public MenuService(
        ISqlSugarClient db,
        PermissionService permissionService,
        MenuCodeRuleService codeRuleService,
        LunarXanadu.Application.Services.Modules.Print.PrintDataSourceService printDataSourceService)
    {
        _db = db;
        _permissionService = permissionService;
        _codeRuleService = codeRuleService;
        _printDataSourceService = printDataSourceService;
    }

    /// <summary>
    /// 查询全部未删除菜单并组装为树形结构：先按 Sort 升序、Id 升序加载全局菜单平铺列表，
    /// 再由 TreeBuilder 按 ParentId 挂接子节点并对各层递归排序；父节点缺失的节点作为根节点返回。
    /// includeButtons=false 时过滤 Type=3 按钮权限节点，仅返回目录与页面菜单，减少菜单管理主列表数据量；
    /// 角色授权、套餐授权等仍需按钮权限点的场景使用默认 true 返回完整树。不按状态过滤，禁用菜单也会返回以便管理端展示与编辑。
    /// </summary>
    public async Task<List<MenuDto>> GetTreeAsync(bool includeButtons = true)
    {
        var menus = await _db.Queryable<SysMenu>()
            .Where(x => !x.IsDeleted)
            .WhereIF(!includeButtons, x => x.Type != 3)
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
        var dto = TreeBuilder.ToMenuDto(menu);
        // 读取菜单的主表/表体多数据源绑定，旧单表数据无绑定记录时由数据源服务回退为单条主表绑定。
        dto.DataBindings = (await _printDataSourceService.GetMenuBindingsAsync(id))
            .Select(ToBindingDto)
            .ToList();
        return dto;
    }

    /// <summary>
    /// 查询指定页面菜单下的按钮权限列表，供菜单管理页在页面编辑弹窗中加载按钮配置。
    /// 先校验所属菜单存在且未删除（不存在抛 404），再按 Sort、Id 升序返回未删除的 Type=3 子按钮；
    /// 返回专用 MenuButtonDto 而非完整菜单树，避免把按钮作为独立菜单行加载到主列表。
    /// </summary>
    public async Task<List<MenuButtonDto>> GetButtonsAsync(long menuId)
    {
        _ = await GetEntityAsync(menuId);
        return await _db.Queryable<SysMenu>()
            .Where(x => x.ParentId == menuId && x.Type == 3 && !x.IsDeleted)
            .OrderBy(x => x.Sort, OrderByType.Asc)
            .OrderBy(x => x.Id, OrderByType.Asc)
            .Select(x => new MenuButtonDto
            {
                Id = x.Id,
                ParentId = x.ParentId,
                Name = x.Name,
                PermissionCode = x.PermissionCode ?? string.Empty,
                Sort = x.Sort,
                Status = x.Status,
                Remark = x.Remark,
                FormDefId = x.FormDefId
            })
            .ToListAsync();
    }

    /// <summary>
    /// 查询可关联的在线表单选项清单：仅返回未删除且启用的表单定义，供菜单管理弹窗为页面菜单或按钮选择关联表单。
    /// </summary>
    /// <returns>按主键倒序排列的在线表单选项列表。</returns>
    public async Task<List<MenuFormOptionDto>> GetFormOptionsAsync()
    {
        return await _db.Queryable<SysFormDef>()
            .Where(x => !x.IsDeleted && x.Status == 1)
            .OrderBy(x => x.Id, OrderByType.Desc)
            .Select(x => new MenuFormOptionDto { Id = x.Id, Name = x.Name, Code = x.Code })
            .ToListAsync();
    }

    /// <summary>
    /// 查询当前用户可操作的页面按钮中的“关联在线表单”按钮：仅返回启用、未删除且已配置 FormDefId 的按钮；
    /// 普通用户仅返回其角色菜单已授权的按钮，超级管理员返回该页面全部按钮；用于页面顶部动态按钮栏与按钮弹窗打开在线表单。
    /// </summary>
    /// <param name="menuId">当前页面菜单主键。</param>
    /// <param name="userId">当前登录用户主键。</param>
    /// <param name="isSuperAdmin">是否超级管理员。</param>
    /// <returns>关联在线表单的按钮列表。</returns>
    public async Task<List<MenuButtonDto>> GetRuntimeFormButtonsAsync(long menuId, long userId, bool isSuperAdmin)
    {
        var menu = await _db.Queryable<SysMenu>().Where(x => x.Id == menuId && !x.IsDeleted && x.Status == 1).FirstAsync();
        if (menu is null) return [];
        List<long>? grantedMenuIds = null;
        if (!isSuperAdmin)
        {
            var roleIds = await _db.Queryable<SysUserRole>().Where(x => x.UserId == userId).Select(x => x.RoleId).ToListAsync();
            if (roleIds.Count == 0) return [];
            grantedMenuIds = await _db.Queryable<SysRoleMenu>().Where(x => roleIds.Contains(x.RoleId)).Select(x => x.MenuId).ToListAsync();
            // 普通用户必须拥有该页面菜单或其下按钮授权，避免未授权访问其他页面的按钮配置
            if (!grantedMenuIds.Contains(menuId)) return [];
        }
        var query = _db.Queryable<SysMenu>()
            .Where(x => x.ParentId == menuId && x.Type == 3 && !x.IsDeleted && x.Status == 1 && x.FormDefId != null);
        if (grantedMenuIds is not null)
        {
            var ids = grantedMenuIds;
            query = query.Where(x => ids.Contains(x.Id));
        }
        return await query
            .OrderBy(x => x.Sort, OrderByType.Asc)
            .OrderBy(x => x.Id, OrderByType.Asc)
            .Select(x => new MenuButtonDto
            {
                Id = x.Id,
                ParentId = x.ParentId,
                Name = x.Name,
                PermissionCode = x.PermissionCode ?? string.Empty,
                Sort = x.Sort,
                Status = x.Status,
                Remark = x.Remark,
                FormDefId = x.FormDefId
            })
            .ToListAsync();
    }

    /// <summary>
    /// 新增菜单节点：先执行校验（父节点存在且非按钮、按钮/菜单类型必填字段齐全；新增无成环风险），
    /// 再对名称去空白并把路径、组件、权限码、图标、备注等可选字段空白归一为 null，
    /// 在事务内写入菜单与 Type=2 页面附带的内嵌按钮列表，返回新菜单 Id；
    /// 成功后清空全部用户权限缓存，使新权限点立即对所有用户的权限判定生效。
    /// </summary>
    public async Task<long> CreateAsync(CreateMenuRequest request, string currentAccount)
    {
        await ValidateAsync(request, null);
        var (bindings, syncBindings) = await ResolveBindingsAsync(request, null, null);
        var master = bindings.FirstOrDefault(x => x.IsMaster);
        // 规范化在线表单关联：页面菜单关联后自动固定使用运行时表单组件并补齐默认访问路径
        var formDefId = await NormalizeFormDefIdAsync(request.FormDefId, request.Type);
        var path = TrimToNull(request.Path);
        var component = TrimToNull(request.Component);
        if (request.Type == 2 && formDefId.HasValue)
        {
            path ??= $"/online-form/{formDefId.Value}";
            component = "system/form/runtime/index";
        }

        var now = DateTime.Now;
        var menu = new SysMenu
        {
            ParentId = request.ParentId,
            Name = request.Name.Trim(),
            Type = request.Type,
            Path = path,
            Component = component,
            PermissionCode = TrimToNull(request.PermissionCode),
            Icon = TrimToNull(request.Icon),
            Sort = request.Sort,
            Visible = request.Visible,
            KeepAlive = request.KeepAlive,
            IsExternal = request.IsExternal,
            SoftDelete = request.SoftDelete,
            Status = request.Status,
            Remark = TrimToNull(request.Remark),
            DataSourceType = request.Type == 2 ? master?.DataSourceType : null,
            DataSourceName = request.Type == 2 ? master?.DataSourceName : null,
            CodeTable = TrimToNull(request.CodeTable),
            CodeField = TrimToNull(request.CodeField),
            CodeFieldsJson = SerializeCodeFields(request.CodeFields),
            CodeRule = TrimToNull(request.CodeRule),
            FormDefId = formDefId,
            CreateBy = currentAccount,
            CreateTime = now
        };

        var id = 0L;
        await _db.ExecuteInTransactionAsync(async () =>
        {
            id = await _db.Insertable(menu).ExecuteReturnBigIdentityAsync();
            // 页面类型菜单可在编辑弹窗中一并维护按钮权限，创建页面时随页面在同一事务内写入按钮
            if (request.Type == 2 && request.Buttons is not null)
            {
                await SyncButtonsAsync(id, request.Buttons, currentAccount);
            }

            if (request.Type == 2 && syncBindings)
            {
                await SyncMenuBindingsAsync(id, bindings, currentAccount);
            }
        });
        await _permissionService.InvalidateAllAsync();
        return id;
    }

    /// <summary>
    /// 修改菜单节点：加载未删除菜单后执行与新增相同的字段/父节点校验（附加父节点不得为自身或
    /// 自身后代的成环检测）；若该菜单仍存在未删除子节点，则禁止将其类型改为 3（按钮），
    /// 已存在按钮权限的页面也不允许改为目录类型；随后在事务内更新菜单字段并同步页面内嵌按钮列表
    /// （按 Id 更新、新增或软删除按钮并清理按钮的角色授权），成功后清空全部用户权限缓存。
    /// </summary>
    public async Task UpdateAsync(long id, UpdateMenuRequest request, string currentAccount)
    {
        var menu = await GetEntityAsync(id);
        await ValidateAsync(request, id);
        var formDefId = await NormalizeFormDefIdAsync(request.FormDefId, request.Type);
        var path = TrimToNull(request.Path);
        var component = TrimToNull(request.Component);
        if (request.Type == 2 && formDefId.HasValue)
        {
            path ??= $"/online-form/{formDefId.Value}";
            component = "system/form/runtime/index";
        }
        var existingBindings = request.Type == 2
            ? await _printDataSourceService.GetMenuBindingsAsync(id)
            : [];
        var (bindings, syncBindings) = await ResolveBindingsAsync(request, existingBindings, menu);
        var master = bindings.FirstOrDefault(x => x.IsMaster);

        // 按钮为叶子权限点，若当前节点已有子菜单则改类型会造成非法层级
        var children = await _db.Queryable<SysMenu>()
            .Where(x => x.ParentId == id && !x.IsDeleted)
            .ToListAsync();
        if (children.Count > 0 && request.Type == 3)
        {
            throw new BusinessException("存在子菜单，不能修改为按钮类型");
        }
        // 页面下的按钮权限由页面编辑弹窗维护，页面改回目录前必须先清空按钮，避免按钮挂在目录下成为非法层级
        if (request.Type != 2 && children.Any(x => x.Type == 3))
        {
            throw new BusinessException("页面下存在按钮权限，请先删除按钮或保持菜单类型");
        }

        menu.ParentId = request.ParentId;
        menu.Name = request.Name.Trim();
        menu.Type = request.Type;
        menu.Path = path;
        menu.Component = component;
        menu.FormDefId = formDefId;
        menu.PermissionCode = TrimToNull(request.PermissionCode);
        menu.Icon = TrimToNull(request.Icon);
        menu.Sort = request.Sort;
        menu.Visible = request.Visible;
        menu.KeepAlive = request.KeepAlive;
        menu.IsExternal = request.IsExternal;
        menu.SoftDelete = request.SoftDelete;
        menu.Status = request.Status;
        menu.Remark = TrimToNull(request.Remark);
        if (request.Type != 2)
        {
            // 非页面菜单不保留打印数据源绑定，旧单表列与绑定表记录在事务内同步清空。
            menu.DataSourceType = null;
            menu.DataSourceName = null;
        }
        else if (syncBindings)
        {
            // 页面菜单显式提交绑定列表或旧单表字段发生变化时，以主表同步旧单表冗余字段。
            menu.DataSourceType = master?.DataSourceType;
            menu.DataSourceName = master?.DataSourceName;
        }

        menu.CodeTable = TrimToNull(request.CodeTable);
        menu.CodeField = TrimToNull(request.CodeField);
        menu.CodeFieldsJson = SerializeCodeFields(request.CodeFields);
        menu.CodeRule = TrimToNull(request.CodeRule);
        menu.UpdateBy = currentAccount;
        menu.UpdateTime = DateTime.Now;

        await _db.ExecuteInTransactionAsync(async () =>
        {
            await _db.Updateable(menu).ExecuteCommandAsync();
            // 仅页面类型且请求显式传入 Buttons 时同步按钮：null 表示不修改，空集合表示清空页面全部按钮
            if (request.Type == 2 && request.Buttons is not null)
            {
                await SyncButtonsAsync(id, request.Buttons, currentAccount);
            }

            if (request.Type != 2 || syncBindings)
            {
                await SyncMenuBindingsAsync(id, request.Type == 2 ? bindings : [], currentAccount);
            }
        });

        await _permissionService.InvalidateAllAsync();
    }

    /// <summary>
    /// 删除菜单节点：存在未删除的目录/页面子菜单时拒绝删除；页面下挂载的 Type=3 按钮权限允许随页面级联删除。
    /// 在事务内将菜单及其按钮标记为软删除，并清理这些菜单在 SysRoleMenu 中的全部角色授权记录，
    /// 防止角色残留指向已删除菜单/按钮的无效绑定；事务成功后清空全部用户权限缓存。
    /// </summary>
    public async Task DeleteAsync(long id, string currentAccount)
    {
        var menu = await GetEntityAsync(id);
        var children = await _db.Queryable<SysMenu>()
            .Where(x => x.ParentId == id && !x.IsDeleted)
            .ToListAsync();
        if (children.Any(x => x.Type != 3))
        {
            throw new BusinessException("存在子菜单，不能删除");
        }

        var buttons = children.Where(x => x.Type == 3).ToList();
        var now = DateTime.Now;
        menu.IsDeleted = true;
        menu.UpdateBy = currentAccount;
        menu.UpdateTime = now;

        await _db.ExecuteInTransactionAsync(async () =>
        {
            if (!DeleteModeContext.UseSoftDelete)
            {
                await _db.Deleteable<SysMenu>().Where(x => x.Id == id).ExecuteCommandAsync();
                await _db.Deleteable<SysMenuDataBinding>().Where(x => x.MenuId == id).ExecuteCommandAsync();
                await _db.Deleteable<SysRoleMenu>().Where(x => x.MenuId == id).ExecuteCommandAsync();
                foreach (var button in buttons)
                {
                    await _db.Deleteable<SysMenu>().Where(x => x.Id == button.Id).ExecuteCommandAsync();
                    await _db.Deleteable<SysRoleMenu>().Where(x => x.MenuId == button.Id).ExecuteCommandAsync();
                }
                return;
            }
            await _db.Updateable(menu).ExecuteCommandAsync();
            // 删除菜单时同时清理其主表/表体数据绑定，避免残留无效绑定记录。
            await _db.Deleteable<SysMenuDataBinding>().Where(x => x.MenuId == id).ExecuteCommandAsync();
            await _db.Deleteable<SysRoleMenu>().Where(x => x.MenuId == id).ExecuteCommandAsync();
            foreach (var button in buttons)
            {
                button.IsDeleted = true;
                button.UpdateBy = currentAccount;
                button.UpdateTime = now;
                await _db.Updateable(button).ExecuteCommandAsync();
                await _db.Deleteable<SysRoleMenu>().Where(x => x.MenuId == button.Id).ExecuteCommandAsync();
            }
        });

        await _permissionService.InvalidateAllAsync();
    }

    /// <summary>
    /// 同步页面菜单下的按钮权限点：校验按钮名称与权限码非空且同一页面内权限码不重复；
    /// 请求项带 Id 时必须是当前页面已有的未删除按钮并更新名称、权限码、排序、状态和备注，
    /// 不带 Id 时新增 Type=3 且 Visible=false 的按钮节点；本次请求未保留的旧按钮执行软删除
    /// 并同步删除其角色授权记录。方法由 CreateAsync/UpdateAsync 在事务中调用，任一步失败由外层回滚。
    /// </summary>
    private async Task SyncButtonsAsync(long menuId, List<SaveMenuButtonRequest> buttons, string currentAccount)
    {
        var normalized = new List<(SaveMenuButtonRequest Request, string Name, string PermissionCode)>();
        var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var button in buttons)
        {
            var name = (button.Name ?? string.Empty).Trim();
            var permissionCode = (button.PermissionCode ?? string.Empty).Trim();
            if (name.Length == 0 || permissionCode.Length == 0)
            {
                throw new BusinessException("按钮名称和权限码不能为空");
            }
            if (!codes.Add(permissionCode))
            {
                throw new BusinessException($"页面内按钮权限码重复：{permissionCode}");
            }
            normalized.Add((button, name, permissionCode));
        }

        var existing = await _db.Queryable<SysMenu>()
            .Where(x => x.ParentId == menuId && x.Type == 3 && !x.IsDeleted)
            .ToListAsync();
        var keepIds = new HashSet<long>();
        var now = DateTime.Now;
        foreach (var item in normalized)
        {
            var remark = TrimToNull(item.Request.Remark);
            // 按钮可关联在线表单，保存前校验表单存在且未删除，空值统一置空
            var buttonFormDefId = await NormalizeFormDefIdAsync(item.Request.FormDefId, 3);
            if (item.Request.Id.HasValue && item.Request.Id.Value > 0)
            {
                var entity = existing.FirstOrDefault(x => x.Id == item.Request.Id.Value)
                    ?? throw new BusinessException("要更新的按钮不存在或不属于当前页面");
                entity.Name = item.Name;
                entity.PermissionCode = item.PermissionCode;
                entity.Sort = item.Request.Sort;
                entity.Status = item.Request.Status;
                entity.Remark = remark;
                entity.FormDefId = buttonFormDefId;
                entity.UpdateBy = currentAccount;
                entity.UpdateTime = now;
                await _db.Updateable(entity).ExecuteCommandAsync();
                keepIds.Add(entity.Id);
            }
            else
            {
                var entity = new SysMenu
                {
                    ParentId = menuId,
                    Name = item.Name,
                    Type = 3,
                    PermissionCode = item.PermissionCode,
                    Visible = false,
                    KeepAlive = false,
                    IsExternal = false,
                    SoftDelete = false,
                    Sort = item.Request.Sort,
                    Status = item.Request.Status,
                    Remark = remark,
                    FormDefId = buttonFormDefId,
                    CreateBy = currentAccount,
                    CreateTime = now
                };
                var newId = await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
                keepIds.Add(newId);
            }
        }

        foreach (var removed in existing.Where(x => !keepIds.Contains(x.Id)))
        {
            removed.IsDeleted = true;
            removed.UpdateBy = currentAccount;
            removed.UpdateTime = now;
            await _db.Updateable(removed).ExecuteCommandAsync();
            await _db.Deleteable<SysRoleMenu>().Where(x => x.MenuId == removed.Id).ExecuteCommandAsync();
        }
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
        // 关联在线表单的页面菜单由后端自动补齐路径与运行时组件，允许不手填路径和组件
        if (request.Type == 2 && string.IsNullOrWhiteSpace(request.Path) && !(request.FormDefId is > 0))
        {
            throw new BusinessException("菜单类型必须填写路由路径");
        }

        if (request.Type == 2 && string.IsNullOrWhiteSpace(request.Component) && !(request.FormDefId is > 0))
        {
            throw new BusinessException("菜单类型必须填写组件路径");
        }

        // 编码规则仅页面菜单使用；配置了任意编码规则字段时校验表、字段与模板完整性，未配置则自动忽略
        if (request.Type == 2)
        {
            await _codeRuleService.ValidateMenuConfigAsync(request.CodeTable, request.CodeField, request.CodeFields, request.CodeRule);
            // 未提交多数据源绑定列表时按旧单表字段校验兼容请求；提交绑定列表时由 ResolveBindingsAsync 逐个校验主表/表体。
            if (request.DataBindings is null)
            {
                await _printDataSourceService.ValidateMenuBindingAsync(request.DataSourceType, request.DataSourceName);
            }
        }
    }

    /// <summary>
    /// 解析并校验菜单保存请求中的数据绑定：显式传入 DataBindings 时以新绑定列表为准（空集合表示清空全部绑定）；
    /// 未传入 DataBindings 时兼容旧单表字段：新增按旧字段生成名为“主表”的绑定，更新时若旧字段与当前值一致则保留已有
    /// 主表/表体绑定不变（避免行内排序等局部更新丢失表体），发生变化则按旧字段重建单主表绑定；
    /// 非页面菜单一律返回空绑定并要求同步清空。返回的第二个值表示本次是否需要写库同步绑定记录。
    /// </summary>
    private async Task<(List<SaveMenuDataBindingRequest> Bindings, bool Sync)> ResolveBindingsAsync(
        CreateMenuRequest request,
        List<SysMenuDataBinding>? existingBindings,
        SysMenu? currentMenu)
    {
        if (request.Type != 2)
        {
            return ([], currentMenu is not null && existingBindings is { Count: > 0 });
        }

        if (request.DataBindings is not null)
        {
            return (await _printDataSourceService.NormalizeMenuBindingsAsync(request.DataBindings), true);
        }

        // 兼容旧单表请求：比较请求中的旧字段与当前菜单冗余主表字段。
        var requestedType = TrimToNull(request.DataSourceType)?.ToLowerInvariant();
        var requestedName = TrimToNull(request.DataSourceName);
        if (currentMenu is not null)
        {
            var currentType = TrimToNull(currentMenu.DataSourceType)?.ToLowerInvariant();
            var currentName = TrimToNull(currentMenu.DataSourceName);
            if (string.Equals(requestedType, currentType, StringComparison.OrdinalIgnoreCase)
                && string.Equals(requestedName, currentName, StringComparison.OrdinalIgnoreCase))
            {
                return ([], false);
            }
        }

        if (requestedType is null && requestedName is null)
        {
            return ([], true);
        }

        var legacyBindings = await _printDataSourceService.NormalizeMenuBindingsAsync(
        [
            new SaveMenuDataBindingRequest
            {
                Name = "主表",
                IsMaster = true,
                DataSourceType = requestedType ?? string.Empty,
                DataSourceName = requestedName ?? string.Empty,
                Sort = 0
            }
        ]);
        return (legacyBindings, true);
    }

    /// <summary>
    /// 同步菜单数据绑定：物理清理该菜单下旧绑定记录后按规范化列表重新插入，
    /// 由 CreateAsync/UpdateAsync 在菜单保存事务中调用，任一失败由外层事务回滚。
    /// </summary>
    private async Task SyncMenuBindingsAsync(long menuId, List<SaveMenuDataBindingRequest> bindings, string currentAccount)
    {
        await _db.Deleteable<SysMenuDataBinding>().Where(x => x.MenuId == menuId).ExecuteCommandAsync();
        if (bindings.Count == 0)
        {
            return;
        }

        var now = DateTime.Now;
        var entities = bindings.Select(item => new SysMenuDataBinding
        {
            MenuId = menuId,
            Name = item.Name,
            IsMaster = item.IsMaster,
            DataSourceType = item.DataSourceType,
            DataSourceName = item.DataSourceName,
            MasterField = item.IsMaster ? null : item.MasterField,
            DetailField = item.IsMaster ? null : item.DetailField,
            Sort = item.Sort,
            CreateBy = currentAccount,
            CreateTime = now,
            IsDeleted = false
        }).ToList();
        await _db.Insertable(entities).ExecuteCommandAsync();
    }

    /// <summary>将菜单数据绑定实体映射为接口响应 DTO。</summary>
    private static MenuDataBindingDto ToBindingDto(SysMenuDataBinding entity) => new()
    {
        Id = entity.Id,
        Name = entity.Name,
        IsMaster = entity.IsMaster,
        DataSourceType = entity.DataSourceType,
        DataSourceName = entity.DataSourceName,
        MasterField = entity.MasterField,
        DetailField = entity.DetailField,
        Sort = entity.Sort
    };

    /// <summary>
    /// 将编码规则选中的字段名列表序列化为 JSON 文本存入 sys_menu.code_fields；去除首尾空白与重复项，
    /// 空列表统一返回 null，避免数据库保存无意义的空数组文本。
    /// </summary>
    private static string? SerializeCodeFields(List<string>? fields)
    {
        if (fields is null || fields.Count == 0)
        {
            return null;
        }

        var normalized = fields
            .Select(item => item?.Trim() ?? string.Empty)
            .Where(item => item.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        return normalized.Count == 0 ? null : JsonSerializer.Serialize(normalized);
    }

    /// <summary>
    /// 规范化并校验菜单/按钮关联的在线表单主键：空值或非正数返回 null；目录类型禁止关联表单；
    /// 非空时要求对应表单定义存在且未删除，否则抛出业务异常。
    /// </summary>
    /// <param name="formDefId">请求提交的在线表单主键。</param>
    /// <param name="menuType">节点类型（1 目录、2 菜单、3 按钮）。</param>
    /// <returns>规范化后的表单主键或 null。</returns>
    private async Task<long?> NormalizeFormDefIdAsync(long? formDefId, int menuType)
    {
        if (formDefId is not > 0) return null;
        if (menuType == 1) throw new BusinessException("目录类型不能关联在线表单");
        var id = formDefId.Value;
        var exists = await _db.Queryable<SysFormDef>().AnyAsync(x => x.Id == id && !x.IsDeleted);
        if (!exists) throw new BusinessException("关联的在线表单不存在");
        return id;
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
