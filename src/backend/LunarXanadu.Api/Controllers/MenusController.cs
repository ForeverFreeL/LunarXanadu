// ------------------------------------------------------------
// 菜单管理模块 API 控制器（路由前缀：api/system/menus）。
// 负责系统菜单树与菜单节点的维护，覆盖目录、页面菜单和按钮权限码三种节点类型；配置变更后清理权限缓存。
// ------------------------------------------------------------
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

/// <summary>
/// 菜单管理模块的控制器，维护后台系统的目录、页面菜单和按钮权限码及其层级关系。
/// 提供菜单树查询、单节点查看、新增、编辑与删除接口；新增和编辑会校验父子关系、节点类型必填项（按钮权限码、菜单路由与组件路径），
/// 删除仅允许无子节点的菜单并同时清理角色菜单关联；所有写操作成功后都会使权限缓存失效，确保授权结果及时生效。
/// 接口按菜单管理权限码授权，增删改操作会记录操作日志。
/// </summary>
[ApiController]
[Route("api/system/menus")]
[Authorize]
public class MenusController : ControllerBase
{
    /// <summary>
    /// 菜单业务服务：负责菜单树组装、父子关系与节点类型字段校验、菜单持久化、角色菜单关联清理以及权限缓存失效。
    /// </summary>
    private readonly MenuService _menuService;

    /// <summary>
    /// 当前请求的登录用户信息：新增、编辑或删除菜单时提供操作账号，写入创建人或修改人字段。
    /// </summary>
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：注入菜单业务服务（树形查询、菜单校验、持久化与权限缓存刷新）和当前用户上下文（提供菜单操作账号）。
    /// </summary>
    public MenusController(MenuService menuService, ICurrentUser currentUser)
    {
        _menuService = menuService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 查询全部未删除菜单并按父子关系组装为树返回。服务层先按排序号和 ID 升序读取目录、菜单、按钮节点，
    /// 返回的每个节点包含路由路径、组件、权限码、图标、显示/缓存/外链标记、状态及子节点集合，供菜单管理页和角色授权选择使用。
    /// </summary>
    [HttpGet("tree")]
    [Permission(PermissionCodes.Menu.List)]
    public async Task<ApiResult<List<MenuDto>>> GetTree()
        => ApiResult<List<MenuDto>>.Ok(await _menuService.GetTreeAsync());

    /// <summary>
    /// 按 ID 查询单个未删除的菜单节点详情，返回该节点的父级、名称、类型（1 目录、2 菜单、3 按钮）、
    /// 路由、组件、权限码、图标、排序、显示与状态等配置；节点不存在或已删除时抛出 404 业务异常，供编辑表单回显。
    /// </summary>
    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.Menu.List)]
    public async Task<ApiResult<MenuDto>> Get(long id)
        => ApiResult<MenuDto>.Ok(await _menuService.GetAsync(id));

    /// <summary>
    /// 新增菜单节点（目录、菜单或按钮）。request 包含父节点 ID、名称、类型、路由、组件、权限码、图标、排序、显示/缓存/外链、状态和备注；
    /// 服务层校验父节点存在且不是按钮类型，按钮必须填写权限码，菜单类型必须填写路由路径与组件路径；
    /// 保存成功后使权限缓存失效，并返回新菜单 ID，同时写入“菜单管理/新增菜单”操作日志。
    /// </summary>
    [HttpPost]
    [Permission(PermissionCodes.Menu.Create)]
    [OperationLog("菜单管理", "新增菜单")]
    public async Task<ApiResult<long>> Create([FromBody] CreateMenuRequest request)
        => ApiResult<long>.Ok(await _menuService.CreateAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 编辑指定 ID 的菜单节点。服务层先确认节点存在并校验父节点合法（不能选择自身或自己的子孙节点，父节点不能是按钮），
    /// 存在子菜单时不允许把当前节点改为按钮类型；同时按节点类型校验权限码、路由路径和组件路径，更新全部菜单配置与修改人/时间。
    /// 保存成功后使权限缓存失效，返回修改成功并写入“菜单管理/编辑菜单”操作日志。
    /// </summary>
    [HttpPut("{id:long}")]
    [Permission(PermissionCodes.Menu.Update)]
    [OperationLog("菜单管理", "编辑菜单")]
    public async Task<ApiResult<object?>> Update(long id, [FromBody] UpdateMenuRequest request)
    {
        await _menuService.UpdateAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    /// <summary>
    /// 删除指定 ID 的菜单节点。存在未删除的子菜单时服务层拒绝删除；删除采用软删除，并在同一数据库事务中清理所有角色与该菜单的授权关联；
    /// 成功后使权限缓存失效，返回删除成功并写入“菜单管理/删除菜单”操作日志。
    /// </summary>
    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.Menu.Delete)]
    [OperationLog("菜单管理", "删除菜单")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _menuService.DeleteAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }
}
