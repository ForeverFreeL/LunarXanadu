// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/UsersController.cs（Web API 控制器、中间件、过滤器与后台服务）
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
/// UsersController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/UsersController.cs）
/// </summary>
[ApiController]
[Route("api/system/users")]
[Authorize]
public class UsersController : ControllerBase
{
    private readonly UserService _userService;
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：初始化 UsersController 实例及其依赖
    /// </summary>
    public UsersController(UserService userService, ICurrentUser currentUser)
    {
        _userService = userService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 分页查询（UsersController.GetPage）
    /// </summary>
    [HttpGet]
    [Permission(PermissionCodes.User.List)]
    public async Task<ApiResult<PageResult<UserDto>>> GetPage([FromQuery] UserQuery query)
        => ApiResult<PageResult<UserDto>>.Ok(await _userService.GetPageAsync(query));

    /// <summary>
    /// 获取（UsersController.Get）
    /// </summary>
    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.User.List)]
    public async Task<ApiResult<UserDto>> Get(long id)
        => ApiResult<UserDto>.Ok(await _userService.GetAsync(id));

    /// <summary>
    /// 创建（UsersController.Create）
    /// </summary>
    [HttpPost]
    [Permission(PermissionCodes.User.Create)]
    [OperationLog("用户管理", "新增用户")]
    public async Task<ApiResult<long>> Create([FromBody] CreateUserRequest request)
        => ApiResult<long>.Ok(await _userService.CreateAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 更新（UsersController.Update）
    /// </summary>
    [HttpPut("{id:long}")]
    [Permission(PermissionCodes.User.Update)]
    [OperationLog("用户管理", "编辑用户")]
    public async Task<ApiResult<object?>> Update(long id, [FromBody] UpdateUserRequest request)
    {
        await _userService.UpdateAsync(id, request, _currentUser.RequireUserId(), _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    /// <summary>
    /// 删除（UsersController.Delete）
    /// </summary>
    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.User.Delete)]
    [OperationLog("用户管理", "删除用户")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _userService.DeleteAsync(id, _currentUser.RequireUserId(), _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }

    /// <summary>
    /// 重置密码（UsersController.ResetPassword）
    /// </summary>
    [HttpPost("{id:long}/reset-password")]
    [Permission(PermissionCodes.User.ResetPassword)]
    [OperationLog("用户管理", "重置密码")]
    public async Task<ApiResult<object?>> ResetPassword(long id, [FromBody] ResetPasswordRequest request)
    {
        await _userService.ResetPasswordAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "重置密码成功");
    }

    /// <summary>
    /// Assign 角色（UsersController.AssignRoles）
    /// </summary>
    [HttpPut("{id:long}/roles")]
    [Permission(PermissionCodes.User.AssignRole)]
    [OperationLog("用户管理", "分配角色")]
    public async Task<ApiResult<object?>> AssignRoles(long id, [FromBody] AssignRolesRequest request)
    {
        await _userService.AssignRolesAsync(id, request);
        return ApiResult.Ok(null, "分配角色成功");
    }

    /// <summary>
    /// 更新状态（UsersController.UpdateStatus）
    /// </summary>
    [HttpPut("{id:long}/status")]
    [Permission(PermissionCodes.User.Update)]
    [OperationLog("用户管理", "修改用户状态")]
    public async Task<ApiResult<object?>> UpdateStatus(long id, [FromBody] UpdateUserStatusRequest request)
    {
        await _userService.UpdateStatusAsync(id, request, _currentUser.RequireUserId(), _currentUser.Account);
        return ApiResult.Ok(null, "状态修改成功");
    }

    /// <summary>
    /// 导出（UsersController.Export）
    /// </summary>
    [HttpGet("export")]
    [Permission(PermissionCodes.User.Export)]
    [OperationLog("用户管理", "导出用户")]
    public async Task<IActionResult> Export([FromQuery] UserQuery query)
    {
        var content = await _userService.ExportAsync(query);
        var fileName = $"users-{DateTime.Now:yyyyMMddHHmmss}.xlsx";
        return File(content, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
    }

    /// <summary>
    /// 导入（UsersController.Import）
    /// </summary>
    [HttpPost("import")]
    [Permission(PermissionCodes.User.Import)]
    [OperationLog("用户管理", "导入用户")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<ApiResult<UserImportResultDto>> Import(IFormFile? file)
    {
        if (file is null || file.Length == 0)
        {
            throw new BusinessException("请选择要导入的 Excel 文件");
        }

        await using var stream = file.OpenReadStream();
        var result = await _userService.ImportAsync(stream, file.FileName, file.Length, _currentUser.Account);
        return ApiResult<UserImportResultDto>.Ok(result, "导入完成");
    }
}
