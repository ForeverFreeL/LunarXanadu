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

    [HttpGet("login/export")]
    [Permission(PermissionCodes.Log.Login)]
    public async Task<IActionResult> ExportLoginLogs([FromQuery] LoginLogQuery query)
    {
        query.PageIndex = 1;
        query.PageSize = 200;
        var data = await _logService.GetLoginLogsAsync(query);
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("账号,姓名,IP,结果,说明,登录时间,TraceId");
        foreach (var x in data.Items)
        {
            sb.AppendLine(string.Join(",", new[]
            {
                Csv(x.Account), Csv(x.UserName), Csv(x.Ip), Csv(x.Success ? "成功" : "失败"),
                Csv(x.Message), Csv(x.LoginTime.ToString("yyyy-MM-dd HH:mm:ss")), Csv(x.TraceId)
            }));
        }

        var bytes = System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        return File(bytes, "text/csv; charset=utf-8", $"login_logs_{DateTime.Now:yyyyMMddHHmmss}.csv");
    }

    [HttpGet("operation/export")]
    [Permission(PermissionCodes.Log.Operation)]
    public async Task<IActionResult> ExportOperationLogs([FromQuery] OperationLogQuery query)
    {
        query.PageIndex = 1;
        query.PageSize = 200;
        var data = await _logService.GetOperationLogsAsync(query);
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("账号,模块,动作,方法,路径,结果,状态码,耗时(ms),IP,操作时间,TraceId");
        foreach (var x in data.Items)
        {
            sb.AppendLine(string.Join(",", new[]
            {
                Csv(x.Account), Csv(x.Module), Csv(x.Action), Csv(x.HttpMethod), Csv(x.Path),
                Csv(x.Success ? "成功" : "失败"), Csv(x.StatusCode.ToString()), Csv(x.DurationMs.ToString()),
                Csv(x.Ip), Csv(x.CreateTime.ToString("yyyy-MM-dd HH:mm:ss")), Csv(x.TraceId)
            }));
        }

        var bytes = System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        return File(bytes, "text/csv; charset=utf-8", $"operation_logs_{DateTime.Now:yyyyMMddHHmmss}.csv");
    }

    private static string Csv(string? value)
    {
        var text = value ?? string.Empty;
        if (text.Length > 0 && (text[0] is '=' or '+' or '-' or '@' or '\t' or '\r')) text = "'" + text;
        return "\"" + text.Replace("\"", "\"\"") + "\"";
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
