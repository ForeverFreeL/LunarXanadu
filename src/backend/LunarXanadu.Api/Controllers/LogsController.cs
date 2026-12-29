using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

[ApiController]
[Route("api/system/logs")]
[Authorize]
public class LogsController : ControllerBase
{
    private readonly LogService _logService;
    private readonly LogArchiveService _logArchiveService;
    private readonly ICurrentUser _currentUser;

    public LogsController(LogService logService, LogArchiveService logArchiveService, ICurrentUser currentUser)
    {
        _logService = logService;
        _logArchiveService = logArchiveService;
        _currentUser = currentUser;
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

    [HttpPost("archive")]
    [Permission(PermissionCodes.Log.Archive)]
    [OperationLog("日志管理", "归档日志")]
    public async Task<ApiResult<LogArchiveDto>> Archive([FromBody] ArchiveLogsRequest request, CancellationToken cancellationToken)
        => ApiResult<LogArchiveDto>.Ok(await _logArchiveService.ArchiveAsync(request, _currentUser.Account, cancellationToken), "归档成功");

    [HttpGet("archives")]
    [Permission(PermissionCodes.Log.Archive)]
    public async Task<ApiResult<PageResult<LogArchiveDto>>> GetArchives([FromQuery] LogArchiveQuery query)
        => ApiResult<PageResult<LogArchiveDto>>.Ok(await _logArchiveService.GetPageAsync(query));

    [HttpGet("archives/{id:long}/download")]
    [Permission(PermissionCodes.Log.Archive)]
    public async Task<IActionResult> DownloadArchive(long id)
    {
        var (filePath, fileName) = await _logArchiveService.GetDownloadAsync(id);
        return PhysicalFile(filePath, "application/json; charset=utf-8", fileName);
    }
}
