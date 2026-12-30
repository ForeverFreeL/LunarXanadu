// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/RolesController.cs（Web API 控制器、中间件、过滤器与后台服务）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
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
/// RolesController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/RolesController.cs）
/// </summary>
[ApiController]
[Route("api/system/roles")]
[Authorize]
public class RolesController : ControllerBase
{
    private readonly RoleService _roleService;
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：初始化 RolesController 实例及其依赖
    /// </summary>
    public RolesController(RoleService roleService, ICurrentUser currentUser)
    {
        _roleService = roleService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 分页查询（RolesController.GetPage）
    /// </summary>
    [HttpGet]
    [Permission(PermissionCodes.Role.List)]
    public async Task<ApiResult<PageResult<RoleDto>>> GetPage([FromQuery] RoleQuery query)
        => ApiResult<PageResult<RoleDto>>.Ok(await _roleService.GetPageAsync(query));

    /// <summary>
    /// 获取全部（RolesController.GetAll）
    /// </summary>
    [HttpGet("all")]
    public async Task<ApiResult<List<RoleDto>>> GetAll()
        => ApiResult<List<RoleDto>>.Ok(await _roleService.GetAllAsync());

    /// <summary>
    /// 获取（RolesController.Get）
    /// </summary>
    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.Role.List)]
    public async Task<ApiResult<RoleDto>> Get(long id)
        => ApiResult<RoleDto>.Ok(await _roleService.GetAsync(id));

    /// <summary>
    /// 创建（RolesController.Create）
    /// </summary>
    [HttpPost]
    [Permission(PermissionCodes.Role.Create)]
    [OperationLog("角色管理", "新增角色")]
    public async Task<ApiResult<long>> Create([FromBody] CreateRoleRequest request)
        => ApiResult<long>.Ok(await _roleService.CreateAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 更新（RolesController.Update）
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
    /// 删除（RolesController.Delete）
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
    /// Assign 菜单（RolesController.AssignMenus）
    /// </summary>
    [HttpPut("{id:long}/menus")]
    [Permission(PermissionCodes.Role.AssignMenu)]
    [OperationLog("角色管理", "分配菜单权限")]
    public async Task<ApiResult<object?>> AssignMenus(long id, [FromBody] AssignMenusRequest request)
    {
        await _roleService.AssignMenusAsync(id, request);
        return ApiResult.Ok(null, "分配权限成功");
    }
}
