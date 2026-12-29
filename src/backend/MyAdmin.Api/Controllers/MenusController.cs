using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyAdmin.Api.Filters;
using MyAdmin.Application.Services;
using MyAdmin.Core.Abstractions;
using MyAdmin.Core.Common;
using MyAdmin.Core.Dtos;

namespace MyAdmin.Api.Controllers;

[ApiController]
[Route("api/system/menus")]
[Authorize]
public class MenusController : ControllerBase
{
    private readonly MenuService _menuService;
    private readonly ICurrentUser _currentUser;

    public MenusController(MenuService menuService, ICurrentUser currentUser)
    {
        _menuService = menuService;
        _currentUser = currentUser;
    }

    [HttpGet("tree")]
    [Permission(PermissionCodes.Menu.List)]
    public async Task<ApiResult<List<MenuDto>>> GetTree()
        => ApiResult<List<MenuDto>>.Ok(await _menuService.GetTreeAsync());

    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.Menu.List)]
    public async Task<ApiResult<MenuDto>> Get(long id)
        => ApiResult<MenuDto>.Ok(await _menuService.GetAsync(id));

    [HttpPost]
    [Permission(PermissionCodes.Menu.Create)]
    [OperationLog("菜单管理", "新增菜单")]
    public async Task<ApiResult<long>> Create([FromBody] CreateMenuRequest request)
        => ApiResult<long>.Ok(await _menuService.CreateAsync(request, _currentUser.Account), "新增成功");

    [HttpPut("{id:long}")]
    [Permission(PermissionCodes.Menu.Update)]
    [OperationLog("菜单管理", "编辑菜单")]
    public async Task<ApiResult<object?>> Update(long id, [FromBody] UpdateMenuRequest request)
    {
        await _menuService.UpdateAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.Menu.Delete)]
    [OperationLog("菜单管理", "删除菜单")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _menuService.DeleteAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }
}
