using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyAdmin.Api.Filters;
using MyAdmin.Application.Services;
using MyAdmin.Core.Abstractions;
using MyAdmin.Core.Common;
using MyAdmin.Core.Dtos;

namespace MyAdmin.Api.Controllers;

[ApiController]
[Route("api/system/users")]
[Authorize]
public class UsersController : ControllerBase
{
    private readonly UserService _userService;
    private readonly ICurrentUser _currentUser;

    public UsersController(UserService userService, ICurrentUser currentUser)
    {
        _userService = userService;
        _currentUser = currentUser;
    }

    [HttpGet]
    [Permission(PermissionCodes.User.List)]
    public async Task<ApiResult<PageResult<UserDto>>> GetPage([FromQuery] UserQuery query)
        => ApiResult<PageResult<UserDto>>.Ok(await _userService.GetPageAsync(query));

    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.User.List)]
    public async Task<ApiResult<UserDto>> Get(long id)
        => ApiResult<UserDto>.Ok(await _userService.GetAsync(id));

    [HttpPost]
    [Permission(PermissionCodes.User.Create)]
    [OperationLog("用户管理", "新增用户")]
    public async Task<ApiResult<long>> Create([FromBody] CreateUserRequest request)
        => ApiResult<long>.Ok(await _userService.CreateAsync(request, _currentUser.Account), "新增成功");

    [HttpPut("{id:long}")]
    [Permission(PermissionCodes.User.Update)]
    [OperationLog("用户管理", "编辑用户")]
    public async Task<ApiResult<object?>> Update(long id, [FromBody] UpdateUserRequest request)
    {
        await _userService.UpdateAsync(id, request, _currentUser.RequireUserId(), _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.User.Delete)]
    [OperationLog("用户管理", "删除用户")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _userService.DeleteAsync(id, _currentUser.RequireUserId(), _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }

    [HttpPost("{id:long}/reset-password")]
    [Permission(PermissionCodes.User.ResetPassword)]
    [OperationLog("用户管理", "重置密码")]
    public async Task<ApiResult<object?>> ResetPassword(long id, [FromBody] ResetPasswordRequest request)
    {
        await _userService.ResetPasswordAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "重置密码成功");
    }

    [HttpPut("{id:long}/roles")]
    [Permission(PermissionCodes.User.AssignRole)]
    [OperationLog("用户管理", "分配角色")]
    public async Task<ApiResult<object?>> AssignRoles(long id, [FromBody] AssignRolesRequest request)
    {
        await _userService.AssignRolesAsync(id, request);
        return ApiResult.Ok(null, "分配角色成功");
    }

    [HttpPut("{id:long}/status")]
    [Permission(PermissionCodes.User.Update)]
    [OperationLog("用户管理", "修改用户状态")]
    public async Task<ApiResult<object?>> UpdateStatus(long id, [FromBody] UpdateUserStatusRequest request)
    {
        await _userService.UpdateStatusAsync(id, request, _currentUser.RequireUserId(), _currentUser.Account);
        return ApiResult.Ok(null, "状态修改成功");
    }
}
