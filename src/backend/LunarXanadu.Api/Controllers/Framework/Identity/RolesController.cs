// 角色管理控制器：维护 RBAC 角色基础信息与数据范围，配置角色可访问的菜单权限，
// 并在角色变更后触发权限缓存失效，供用户角色分配与后端菜单/接口鉴权使用。
// 路由前缀：api/system/roles
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers.Framework.Identity;

/// <summary>
/// 系统管理模块下的角色管理接口控制器，负责角色的增删改查、数据范围设置与菜单权限分配。
/// 业务范围覆盖：GET 分页查询角色、GET all 获取全部启用角色、GET {id} 查看角色详情
/// （含已分配菜单编号和自定义数据范围机构编号）、POST 新增角色、PUT {id} 编辑角色、
/// DELETE {id} 删除角色、PUT {id}/menus 为角色分配菜单权限。
/// 超级管理员角色受保护，禁止修改编码、禁用或删除；角色变更会清理权限缓存使授权立即生效。
/// </summary>
[ApiController]
[Route("api/system/roles")]
[Authorize]
public class RolesController : ControllerBase
{
    /// <summary>
    /// 角色业务服务，负责角色分页与详情查询、编码唯一性校验、事务化保存角色及数据范围机构，
    /// 菜单分配、超级管理员与用户占用保护，以及变更后调用权限服务失效权限缓存。
    /// </summary>
    private readonly RoleService _roleService;

    /// <summary>
    /// 当前登录用户上下文，用于在新增、编辑、删除角色时提供操作人账号，
    /// 写入角色表和数据范围关联表的审计字段。
    /// </summary>
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 注入角色业务服务与当前用户上下文：角色服务承担角色数据、数据范围与菜单权限的全部业务处理，
    /// 当前用户上下文提供写操作所需的当前操作人账号。
    /// </summary>
    public RolesController(RoleService roleService, ICurrentUser currentUser)
    {
        _roleService = roleService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 分页查询角色列表。查询条件来自 RoleQuery：Keyword 按角色编码或名称模糊匹配，
    /// Status 按启停状态筛选，分页参数控制页码和每页条数；仅返回未删除角色，
    /// 按排序值和编号升序输出基础角色字段及分页总数。
    /// </summary>
    [HttpGet]
    [Permission(PermissionCodes.Role.List)]
    public async Task<ApiResult<PageResult<RoleDto>>> GetPage([FromQuery] RoleQuery query)
        => ApiResult<PageResult<RoleDto>>.Ok(await _roleService.GetPageAsync(query));

    /// <summary>
    /// 获取全部启用且未删除的角色列表，按排序值和编号升序返回。
    /// 主要用于用户管理分配角色时的下拉选择，不包含停用或已删除角色。
    /// </summary>
    [HttpGet("all")]
    public async Task<ApiResult<List<RoleDto>>> GetAll()
        => ApiResult<List<RoleDto>>.Ok(await _roleService.GetAllAsync());

    /// <summary>
    /// 按编号查询角色详情，除角色基础信息与数据范围外，还会附带该角色已分配的菜单编号列表
    /// 以及自定义数据范围（DataScope = 5）下选中的机构编号列表，用于权限配置页回显；
    /// 角色不存在或已删除时抛出 404 业务异常。
    /// </summary>
    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.Role.List)]
    public async Task<ApiResult<RoleDto>> Get(long id)
        => ApiResult<RoleDto>.Ok(await _roleService.GetAsync(id));

    /// <summary>
    /// 新增角色。请求体包含角色编码、名称、排序、状态、数据范围、数据范围机构列表和备注；
    /// 服务端校验编码唯一，当数据范围为自定义（5）时要求至少选择一个有效的未删除机构，
    /// 并在事务中写入角色及其数据范围机构关联，使用当前账号记录创建人，返回新角色编号。
    /// </summary>
    [HttpPost]
    [Permission(PermissionCodes.Role.Create)]
    [OperationLog("角色管理", "新增角色")]
    public async Task<ApiResult<long>> Create([FromBody] CreateRoleRequest request)
        => ApiResult<long>.Ok(await _roleService.CreateAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 编辑指定编号的角色。请求体包含编码、名称、排序、状态、数据范围和数据范围机构列表；
    /// 服务端禁止修改超级管理员角色编码或将其禁用，校验编码不与其它角色重复，自定义数据范围必须
    /// 至少选择一个有效机构；随后在事务中更新角色并重建数据范围机构关联，最后失效权限缓存。
    /// 成功后返回空数据结果。
    /// </summary>
    [HttpPut("{id:long}")]
    [Permission(PermissionCodes.Role.Update)]
    [OperationLog("角色管理", "编辑角色")]
    public async Task<ApiResult<object?>> Update(long id, [FromBody] UpdateRoleRequest request)
    {
        await _roleService.UpdateAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    /// <summary>
    /// 删除指定编号的角色。服务端禁止删除超级管理员角色，若角色仍分配给用户则拒绝删除；
    /// 校验通过后在事务中软删除角色，并清除其菜单关联和数据范围机构关联，随后失效权限缓存。
    /// 成功后返回空数据结果。
    /// </summary>
    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.Role.Delete)]
    [OperationLog("角色管理", "删除角色")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _roleService.DeleteAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }

    /// <summary>
    /// 查询当前租户角色可分配的菜单树：按当前租户套餐允许的菜单范围过滤未删除菜单并组装树形结构，
    /// 供角色管理“分配菜单”弹窗只展示租户套餐已授权的可选菜单；默认租户或未绑定套餐时返回全部菜单。
    /// </summary>
    [HttpGet("assignable-menus")]
    [Permission(PermissionCodes.Role.AssignMenu)]
    public async Task<ApiResult<List<MenuDto>>> GetAssignableMenus()
        => ApiResult<List<MenuDto>>.Ok(await _roleService.GetAssignableMenusAsync());

    /// <summary>
    /// 为指定角色重新分配菜单权限。请求体 AssignMenusRequest 的 MenuIds 为菜单编号集合，
    /// 服务端会过滤非正数并去重，校验所有菜单存在且未删除后，在事务中先清空该角色原有菜单关联
    /// 再批量写入新关联（传入空集合表示回收全部菜单权限），最后失效权限缓存使权限变更立即生效。
    /// 成功后返回权限分配成功结果。
    /// </summary>
    [HttpPut("{id:long}/menus")]
    [Permission(PermissionCodes.Role.AssignMenu)]
    [OperationLog("角色管理", "分配菜单权限")]
    public async Task<ApiResult<object?>> AssignMenus(long id, [FromBody] AssignMenusRequest request)
    {
        await _roleService.AssignMenusAsync(id, request);
        return ApiResult.Ok(null, "分配权限成功");
    }

    /// <summary>
    /// 查询指定角色的接口级数据范围配置：返回系统支持的接口目录及该角色当前覆盖配置，
    /// DataScope 为 null 表示继承角色基础数据范围；需要查看角色权限。
    /// </summary>
    [HttpGet("{id:long}/api-scopes")]
    [Permission(PermissionCodes.Role.List)]
    public async Task<ApiResult<List<RoleApiScopeDto>>> GetApiScopes(long id)
        => ApiResult<List<RoleApiScopeDto>>.Ok(await _roleService.GetApiScopesAsync(id));

    /// <summary>
    /// 保存指定角色的接口级数据范围覆盖：按提交项重建覆盖记录，未提交接口恢复继承角色基础范围；
    /// 校验接口编码属于支持目录、自定义范围至少选择有效机构，修改后写入操作日志。
    /// </summary>
    [HttpPut("{id:long}/api-scopes")]
    [Permission(PermissionCodes.Role.Update)]
    [OperationLog("角色管理", "配置接口数据范围")]
    public async Task<ApiResult<object?>> SaveApiScopes(long id, [FromBody] SaveRoleApiScopesRequest request)
    {
        await _roleService.SaveApiScopesAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "保存成功");
    }
}
