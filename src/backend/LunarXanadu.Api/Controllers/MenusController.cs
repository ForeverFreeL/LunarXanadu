// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/MenusController.cs（Web API 控制器、中间件、过滤器与后台服务）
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
/// MenusController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/MenusController.cs）
/// </summary>
[ApiController]
[Route("api/system/menus")]
[Authorize]
public class MenusController : ControllerBase
{
    private readonly MenuService _menuService;
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：初始化 MenusController 实例及其依赖
    /// </summary>
    public MenusController(MenuService menuService, ICurrentUser currentUser)
    {
        _menuService = menuService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 获取树（MenusController.GetTree）
    /// </summary>
    [HttpGet("tree")]
    [Permission(PermissionCodes.Menu.List)]
    public async Task<ApiResult<List<MenuDto>>> GetTree()
        => ApiResult<List<MenuDto>>.Ok(await _menuService.GetTreeAsync());

    /// <summary>
    /// 获取（MenusController.Get）
    /// </summary>
    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.Menu.List)]
    public async Task<ApiResult<MenuDto>> Get(long id)
        => ApiResult<MenuDto>.Ok(await _menuService.GetAsync(id));

    /// <summary>
    /// 创建（MenusController.Create）
    /// </summary>
    [HttpPost]
    [Permission(PermissionCodes.Menu.Create)]
    [OperationLog("菜单管理", "新增菜单")]
    public async Task<ApiResult<long>> Create([FromBody] CreateMenuRequest request)
        => ApiResult<long>.Ok(await _menuService.CreateAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 更新（MenusController.Update）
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
    /// 删除（MenusController.Delete）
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
