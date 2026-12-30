// ------------------------------------------------------------
// 系统日志模块 API 控制器（路由前缀：api/system/logs）。
// 负责登录日志与操作日志的分页查询、清空、CSV 导出，以及历史日志的 JSON 归档、归档记录查询与下载。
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
/// 系统日志模块的控制器，统一管理登录日志与操作日志两类审计数据。
/// 提供登录日志/操作日志的条件查询与批量清空（物理删除）、按筛选条件导出前 200 条 CSV，
/// 以及将指定天数之前的旧日志归档为 JSON 文件并清理数据库记录、查询归档记录和下载归档文件。
/// 接口分别按日志查看、清空、归档权限码授权，清空与归档操作会写入操作日志。
/// </summary>
[ApiController]
[Route("api/system/logs")]
[Authorize]
public class LogsController : ControllerBase
{
    /// <summary>
    /// 日志查询服务：负责登录日志与操作日志的分页筛选、清空，并在查询登录日志时批量解析 IP 归属地补充 IpLocation。
    /// </summary>
    private readonly LogService _logService;

    /// <summary>
    /// 日志归档服务：负责将指定时间之前的旧日志序列化为 JSON 归档文件、写入归档记录并删除数据库原日志，以及校验和解析归档下载路径。
    /// </summary>
    private readonly LogArchiveService _logArchiveService;

    /// <summary>
    /// 当前请求的登录用户信息：发起日志归档时提供操作账号，作为归档记录的创建人 CreateBy。
    /// </summary>
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：注入日志查询与清空服务、日志归档服务（JSON 归档与下载路径校验）以及当前用户上下文（提供归档操作账号）。
    /// </summary>
    public LogsController(LogService logService, LogArchiveService logArchiveService, ICurrentUser currentUser)
    {
        _logService = logService;
        _logArchiveService = logArchiveService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 分页查询登录日志。query 支持按登录成功/失败状态、登录时间起止范围筛选，Keyword 可模糊匹配账号、姓名或 IP；
    /// 结果按登录时间倒序返回，并由服务层批量匹配已启用 IP 归地段补充 IpLocation 字段。
    /// 返回分页登录日志（含 UserAgent、结果说明、登录时间与 TraceId），用于登录审计与异常登录排查。
    /// </summary>
    [HttpGet("login")]
    [Permission(PermissionCodes.Log.Login)]
    public async Task<ApiResult<PageResult<LoginLogDto>>> GetLoginLogs([FromQuery] LoginLogQuery query)
        => ApiResult<PageResult<LoginLogDto>>.Ok(await _logService.GetLoginLogsAsync(query));

    /// <summary>
    /// 清空全部登录日志。服务层直接删除登录日志表中的所有历史记录（物理删除，不可恢复），不按条件筛选；
    /// 成功返回“清空成功”，并由操作日志过滤器记录“日志管理/清空登录日志”审计记录（含操作人、IP 与 TraceId）。
    /// </summary>
    [HttpDelete("login")]
    [Permission(PermissionCodes.Log.Clear)]
    [OperationLog("日志管理", "清空登录日志")]
    public async Task<ApiResult<object?>> ClearLoginLogs()
    {
        await _logService.ClearLoginLogsAsync();
        return ApiResult.Ok(null, "清空成功");
    }

    /// <summary>
    /// 分页查询操作日志。query 可按模块名称精确匹配、按请求成功/失败状态过滤，Keyword 可模糊匹配账号、模块、动作或请求路径；
    /// 结果按操作时间与 ID 倒序返回，包含 HTTP 方法、路径、状态码、耗时、IP、错误信息、TraceId 及请求参数摘要等审计字段。
    /// </summary>
    [HttpGet("operation")]
    [Permission(PermissionCodes.Log.Operation)]
    public async Task<ApiResult<PageResult<OperationLogDto>>> GetOperationLogs([FromQuery] OperationLogQuery query)
        => ApiResult<PageResult<OperationLogDto>>.Ok(await _logService.GetOperationLogsAsync(query));

    /// <summary>
    /// 清空全部操作日志。服务层直接删除操作日志表中的所有历史记录（物理删除，不可恢复），不按条件筛选；
    /// 成功返回“清空成功”，并由操作日志过滤器记录“日志管理/清空操作日志”审计记录，保留本次清空操作的痕迹。
    /// </summary>
    [HttpDelete("operation")]
    [Permission(PermissionCodes.Log.Clear)]
    [OperationLog("日志管理", "清空操作日志")]
    public async Task<ApiResult<object?>> ClearOperationLogs()
    {
        await _logService.ClearOperationLogsAsync();
        return ApiResult.Ok(null, "清空成功");
    }

    /// <summary>
    /// 按登录日志查询条件导出 CSV。控制器固定按第 1 页、每页 200 条读取，即最多导出当前筛选结果的前 200 条；
    /// CSV 列依次为账号、姓名、IP、结果、说明、登录时间、TraceId，输出带 UTF-8 BOM 以便 Excel 正确识别中文，
    /// 每个数据单元格经 Csv 方法做公式注入防护和引号转义。返回文件名为 login_logs_时间戳.csv 的文件下载。
    /// </summary>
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

    /// <summary>
    /// 按操作日志查询条件导出 CSV。控制器固定按第 1 页、每页 200 条读取，即最多导出当前筛选结果的前 200 条；
    /// CSV 列依次为账号、模块、动作、方法、路径、结果、状态码、耗时(ms)、IP、操作时间、TraceId，
    /// 输出带 UTF-8 BOM，并逐列经 Csv 方法做公式注入防护和引号转义。返回文件名为 operation_logs_时间戳.csv 的文件下载。
    /// </summary>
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

    /// <summary>
    /// 将单个值转换为安全的 CSV 文本单元格：null 按空字符串处理；若内容以 =、+、-、@、制表符或回车开头，
    /// 先前置单引号以防 Excel 等表格软件将其当作公式执行；随后用双引号包裹整个值，并将内部双引号转义为两个双引号。
    /// </summary>
    private static string Csv(string? value)
    {
        var text = value ?? string.Empty;
        if (text.Length > 0 && (text[0] is '=' or '+' or '-' or '@' or '\t' or '\r')) text = "'" + text;
        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }

    /// <summary>
    /// 将历史日志归档为 JSON 文件并从数据库清理已归档记录。request.LogType 仅支持 login（登录日志）或 operation（操作日志），
    /// request.BeforeDays 表示保留最近多少天（0-3650），早于“当前时间减去该天数”的日志会写入归档目录，且要求至少存在一条符合条件记录。
    /// 服务层先写 JSON 文件，再在事务中保存归档元数据并删除原日志，事务失败会回滚并删除已写文件；归档记录包含类型、文件名、记录数、时间范围和归档人。
    /// 成功返回归档记录 DTO，并写入“日志管理/归档日志”操作日志；支持请求取消。
    /// </summary>
    [HttpPost("archive")]
    [Permission(PermissionCodes.Log.Archive)]
    [OperationLog("日志管理", "归档日志")]
    public async Task<ApiResult<LogArchiveDto>> Archive([FromBody] ArchiveLogsRequest request, CancellationToken cancellationToken)
        => ApiResult<LogArchiveDto>.Ok(await _logArchiveService.ArchiveAsync(request, _currentUser.Account, cancellationToken), "归档成功");

    /// <summary>
    /// 分页查询未删除的日志归档记录。query.LogType 可按 login 或 operation 精确筛选，Keyword 可模糊匹配归档文件名或归档人；
    /// 结果按 ID 倒序返回，包含归档类型、文件名、记录数、日志时间范围和归档人/归档时间，不返回文件内容。
    /// </summary>
    [HttpGet("archives")]
    [Permission(PermissionCodes.Log.Archive)]
    public async Task<ApiResult<PageResult<LogArchiveDto>>> GetArchives([FromQuery] LogArchiveQuery query)
        => ApiResult<PageResult<LogArchiveDto>>.Ok(await _logArchiveService.GetPageAsync(query));

    /// <summary>
    /// 下载指定 ID 的日志归档文件（JSON）。服务层校验归档记录存在且未删除，并确认归档文件路径位于配置的归档根目录内且文件仍然存在，
    /// 防止通过归档记录读取目录外文件；校验失败时抛出 404 业务异常。
    /// 成功返回 application/json 文件流下载，下载文件名使用归档记录中保存的文件名。
    /// </summary>
    [HttpGet("archives/{id:long}/download")]
    [Permission(PermissionCodes.Log.Archive)]
    public async Task<IActionResult> DownloadArchive(long id)
    {
        var (filePath, fileName) = await _logArchiveService.GetDownloadAsync(id);
        return PhysicalFile(filePath, "application/json; charset=utf-8", fileName);
    }
}
