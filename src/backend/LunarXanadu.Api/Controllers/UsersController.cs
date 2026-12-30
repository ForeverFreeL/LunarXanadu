// ------------------------------------------------------------
// 系统管理 · 用户管理控制器
// 负责后台用户的查询、新增、编辑、逻辑删除、重置密码、分配角色、启停状态，以及用户数据的 Excel 导出与批量导入。
// 路由前缀：api/system/users；接口要求登录并校验 User 权限点，写操作记录操作日志。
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
/// 用户管理控制器（系统管理模块）。
/// 提供后台用户的全生命周期管理接口：分页与详情查询、创建、编辑、逻辑删除、管理员重置密码、
/// 覆盖式分配角色、单独启用/禁用账号，以及按查询条件导出 Excel 和上传 Excel 批量导入用户；
/// 业务规则（数据权限范围、密码策略、角色与职位校验、令牌撤销、权限缓存刷新）均由 UserService 执行。
/// </summary>
[ApiController]
[Route("api/system/users")]
[Authorize]
public class UsersController : ControllerBase
{
    /// <summary>用户业务服务：负责用户增删改查、密码哈希与策略校验、角色/职位关联维护、令牌撤销、权限缓存失效及 Excel 导入导出。</summary>
    private readonly UserService _userService;

    /// <summary>当前登录用户访问器：提供操作人账号与当前用户 ID，用于审计字段、数据权限计算，以及禁止删除或禁用当前登录用户的保护校验。</summary>
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 注入用户业务服务与当前登录用户访问器：前者执行用户管理及导入导出等全部业务逻辑，
    /// 后者提供当前登录账号用于写创建/修改审计字段，并提供当前用户 ID 用于数据范围与自我保护判断。
    /// </summary>
    public UsersController(UserService userService, ICurrentUser currentUser)
    {
        _userService = userService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 分页查询未删除用户列表。
    /// 查询条件支持关键字（模糊匹配账号、姓名、手机号或邮箱）、状态（0 禁用、1 启用）和所属机构；
    /// 服务按当前登录用户的数据权限范围过滤，为每条记录补充机构名称、角色列表和职位列表，
    /// 若开启隐私脱敏配置则对手机号和邮箱做掩码处理，返回分页用户数据。
    /// </summary>
    [HttpGet]
    [Permission(PermissionCodes.User.List)]
    public async Task<ApiResult<PageResult<UserDto>>> GetPage([FromQuery] UserQuery query)
        => ApiResult<PageResult<UserDto>>.Ok(await _userService.GetPageAsync(query));

    /// <summary>
    /// 按主键查询单个用户的详细信息。
    /// 返回账号、姓名、头像、联系方式、性别、状态、所属机构及名称、角色与职位列表、是否超级管理员、
    /// 最近登录时间与 IP、创建时间；服务会校验目标用户是否在当前登录用户的数据权限范围内，不存在时抛出 404 业务异常。
    /// </summary>
    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.User.List)]
    public async Task<ApiResult<UserDto>> Get(long id)
        => ApiResult<UserDto>.Ok(await _userService.GetAsync(id));

    /// <summary>
    /// 创建新的后台用户。
    /// 请求体包含账号、初始密码、姓名、邮箱、手机、性别、状态、所属机构、备注、角色 ID 列表和职位 ID 列表；
    /// 服务会校验账号全局唯一、密码符合复杂度策略、机构/角色/职位均有效且在当前操作人的机构数据权限内，
    /// 使用密码哈希器保存密码，并在事务内写入用户及其角色、职位关联，以当前登录账号记录创建人，返回新用户主键。
    /// </summary>
    [HttpPost]
    [Permission(PermissionCodes.User.Create)]
    [OperationLog("用户管理", "新增用户")]
    public async Task<ApiResult<long>> Create([FromBody] CreateUserRequest request)
        => ApiResult<long>.Ok(await _userService.CreateAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 编辑指定用户的完整资料并覆盖其角色与职位关联。
    /// 请求体包含姓名、邮箱、手机、性别、状态、所属机构、备注、角色 ID 列表和职位 ID 列表；
    /// 服务校验数据权限、机构/角色/职位有效性，禁止禁用超级管理员或当前登录用户；状态变为禁用时在事务内撤销该用户未撤销的刷新令牌，
    /// 事务完成后刷新目标用户权限缓存。当前登录用户 ID 用于自我保护判断，当前账号写入修改人；无返回数据，成功提示“修改成功”。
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
    /// 逻辑删除指定用户。
    /// 服务将用户标记为已删除，并在事务内清除其角色关联、职位关联及撤销全部未撤销的刷新令牌，随后刷新权限缓存；
    /// 禁止删除当前登录用户和超级管理员，并校验目标用户处于当前操作人的数据权限范围内。
    /// 当前用户 ID 用于禁止自删，当前账号写入修改人；无返回数据，成功提示“删除成功”。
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
    /// 管理员强制重置指定用户的登录密码。
    /// 请求体中的 NewPassword 为新密码（需通过密码策略校验）；服务会更新密码哈希与改密时间，
    /// 清零登录失败次数并解除账户锁定，同时撤销该用户全部未撤销的刷新令牌以强制其重新登录。
    /// 当前账号写入修改人；无返回数据，成功提示“重置密码成功”。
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
    /// 覆盖式分配指定用户的角色集合。
    /// 请求体中的 RoleIds 为目标角色主键列表（传空列表表示清空角色）；服务校验角色均为未删除的有效记录后，
    /// 在事务内删除原有用户角色关联并写入新的关联关系，最后使该用户权限缓存失效以立即生效。
    /// 无返回数据，成功提示“分配角色成功”。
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
    /// 单独修改指定用户的启用状态。
    /// 请求体中的 Status 仅允许 0（禁用）或 1（启用）；禁用时禁止操作超级管理员和当前登录用户，
    /// 并在事务内撤销该用户未撤销的刷新令牌，成功后刷新权限缓存。当前用户 ID 用于自我保护判断，当前账号写入修改人；
    /// 无返回数据，成功提示“状态修改成功”。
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
    /// 按查询条件导出用户数据为 Excel 文件。
    /// 查询参数与用户列表一致（关键字、状态、所属机构），并应用当前登录用户的数据权限范围，最多导出 5000 条；
    /// 列包含账号、姓名、邮箱、手机、性别、状态、所属机构、角色编码、职位编码、备注和创建时间，
    /// 开启脱敏配置时邮箱和手机号输出掩码值；以 users-时间戳.xlsx 文件名直接返回 xlsx 文件流。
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
    /// 通过 Excel 文件批量导入用户。
    /// 以 multipart 表单上传单个 .xlsx 文件（请求体上限 6MB，业务层进一步限制文件不超过 5MB、最多 1000 行数据）；
    /// 服务按“账号、密码、姓名、邮箱、手机、性别、状态、机构编码、角色编码、职位编码、备注”列解析，
    /// 逐行复用新增用户逻辑校验账号唯一性、密码策略及机构/角色/职位编码是否存在，单行业务失败会记录行号、账号和原因后继续处理其余行；
    /// 返回总行数、成功数、失败数及逐行错误列表，当前登录账号写入创建人。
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
