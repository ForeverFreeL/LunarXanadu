using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

[ApiController]
[Route("api/system/logs")]
[Authorize]
public class LogsController : ControllerBase
{
    private readonly LogService _logService;

    public LogsController(LogService logService)
    {
        _logService = logService;
    }

    [HttpGet("login")]
    [Permission(PermissionCodes.Log.Login)]
    public async Task<ApiResult<PageResult<LoginLogDto>>> GetLoginLogs([FromQuery] LoginLogQuery query)
        => ApiResult<PageResult<LoginLogDto>>.Ok(await _logService.GetLoginLogsAsync(query));

    [HttpDelete("login")]
    [Permission(PermissionCodes.Log.Clear)]
    [OperationLog("日志管理", "清空登录日志")]
    public async Task<ApiResult<object?>> ClearLoginLogs()
    {
        await _logService.ClearLoginLogsAsync();
        return ApiResult.Ok(null, "清空成功");
    }

    [HttpGet("operation")]
    [Permission(PermissionCodes.Log.Operation)]
    public async Task<ApiResult<PageResult<OperationLogDto>>> GetOperationLogs([FromQuery] OperationLogQuery query)
        => ApiResult<PageResult<OperationLogDto>>.Ok(await _logService.GetOperationLogsAsync(query));

    [HttpDelete("operation")]
    [Permission(PermissionCodes.Log.Clear)]
    [OperationLog("日志管理", "清空操作日志")]
    public async Task<ApiResult<object?>> ClearOperationLogs()
    {
        await _logService.ClearOperationLogsAsync();
        return ApiResult.Ok(null, "清空成功");
    }
}
