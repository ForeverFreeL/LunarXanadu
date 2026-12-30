// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/Monitor/LogService.cs
// 主要职责：负责登录日志与操作日志的写入、分页查询、清空以及登录 IP 归属地补全；
//           写入时按列长度截断字段并同步索引到 Elasticsearch，索引或落库异常仅记录告警，
//           不阻断登录与业务请求主流程。
// ------------------------------------------------------------
using Microsoft.Extensions.Logging;
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Framework.Monitor;

/// <summary>
/// 日志应用服务：提供登录日志（sys_login_log）与操作日志（sys_operation_log）的写入、
/// 多条件分页查询和清空能力；写入时同步索引到 Elasticsearch，查询登录日志时批量补全 IP 归属地。
/// 日志写入采用“失败降级”策略，异常只记录告警，不影响登录与业务请求本身。
/// </summary>
public class LogService
{
    /// <summary>SqlSugar 数据库客户端，用于读写登录日志与操作日志表。</summary>
    private readonly ISqlSugarClient _db;

    /// <summary>结构化日志记录器，用于在日志落库或索引失败时输出告警。</summary>
    private readonly ILogger<LogService> _logger;

    /// <summary>IP 归属地解析服务，用于把日志中的 IP 批量转换为地理位置描述。</summary>
    private readonly IpLocationService _ipLocationService;

    /// <summary>Elasticsearch 集成服务，用于将日志文档同步到对应索引以支持检索。</summary>
    private readonly ElasticsearchService _elasticsearch;

    /// <summary>
    /// 注入数据库客户端、告警日志器、IP 归属地解析服务与 Elasticsearch 服务，供日志写入和查询复用。
    /// </summary>
    public LogService(ISqlSugarClient db, ILogger<LogService> logger, IpLocationService ipLocationService, ElasticsearchService elasticsearch)
    {
        _db = db;
        _logger = logger;
        _ipLocationService = ipLocationService;
        _elasticsearch = elasticsearch;
    }

    /// <summary>
    /// 写入一条登录日志：将账号、用户名、IP、UserAgent、登录结果、提示消息与 TraceId 按列上限截断后
    /// 插入 sys_login_log，并同步索引到 Elasticsearch 的 login_log 索引。
    /// 写入或索引过程中出现异常时仅记录告警日志，不向上抛出，以免影响登录主流程。
    /// </summary>
    /// <param name="account">登录账号，可为空。</param>
    /// <param name="userName">用户显示名称，可为空。</param>
    /// <param name="ip">客户端 IP 地址，可为空。</param>
    /// <param name="userAgent">浏览器或客户端 User-Agent，可为空。</param>
    /// <param name="success">本次登录是否成功。</param>
    /// <param name="message">登录结果说明或失败原因。</param>
    /// <param name="traceId">链路追踪标识，用于关联应用日志与请求。</param>
    public async Task WriteLoginAsync(string? account, string? userName, string? ip, string? userAgent, bool success, string? message, string? traceId)
    {
        try
        {
            // 各字段按数据库列长度上限截断，避免超长输入导致日志插入失败。
            var loginLog = new SysLoginLog
            {
                Account = Truncate(account, 64),
                UserName = Truncate(userName, 64),
                Ip = Truncate(ip, 64),
                UserAgent = Truncate(userAgent, 512),
                Success = success,
                Message = Truncate(message, 256),
                LoginTime = DateTime.Now,
                TraceId = Truncate(traceId, 64)
            };
            await _db.Insertable(loginLog).ExecuteCommandAsync();
            // 同步写入 Elasticsearch 用于全文检索；该步骤失败同样由外层捕获降级为告警。
            await _elasticsearch.IndexAsync("login_log", loginLog);
        }
        catch (Exception ex)
        {
            // 登录日志写入失败不得中断登录流程，仅记录告警并保留 TraceId 便于排查。
            _logger.LogWarning(ex, "写入登录日志失败，TraceId={TraceId}", traceId);
        }
    }

    /// <summary>
    /// 写入一条操作日志：先对模块、动作、HTTP 方法、请求路径、请求摘要、IP、错误信息与 TraceId
    /// 按列长度截断，再插入 sys_operation_log 并同步索引到 Elasticsearch 的 operation_log 索引。
    /// 写入或索引异常仅记录告警日志，不向上抛出，避免影响原业务请求。
    /// </summary>
    /// <param name="log">操作日志实体，写入前会被就地截断各字段。</param>
    public async Task WriteOperationAsync(SysOperationLog log)
    {
        try
        {
            // 逐字段截断以满足数据库列宽度限制，防止审计日志写入因超长字段失败。
            log.Module = Truncate(log.Module, 64);
            log.Action = Truncate(log.Action, 64);
            log.HttpMethod = Truncate(log.HttpMethod, 16);
            log.Path = Truncate(log.Path, 256);
            log.RequestSummary = Truncate(log.RequestSummary, 1024);
            log.Ip = Truncate(log.Ip, 64);
            log.ErrorMessage = Truncate(log.ErrorMessage, 1024);
            log.TraceId = Truncate(log.TraceId, 64);
            await _db.Insertable(log).ExecuteCommandAsync();
            // 同步写入 Elasticsearch 操作日志索引，便于按关键词检索历史操作。
            await _elasticsearch.IndexAsync("operation_log", log);
        }
        catch (Exception ex)
        {
            // 操作日志写入失败不得影响原业务请求，仅记录告警并保留 TraceId。
            _logger.LogWarning(ex, "写入操作日志失败，TraceId={TraceId}", log.TraceId);
        }
    }

    /// <summary>
    /// 分页查询登录日志：支持按账号、用户名或 IP 关键字模糊匹配，按登录成功与否及登录时间起止区间过滤，
    /// 结果按登录时间、主键倒序返回；查询完成后批量解析当前页 IP 的归属地并回填到 DTO 的 IpLocation 字段。
    /// </summary>
    /// <param name="query">登录日志分页与筛选条件。</param>
    /// <returns>当前页登录日志 DTO 列表及总条数。</returns>
    public async Task<PageResult<LoginLogDto>> GetLoginLogsAsync(LoginLogQuery query)
    {
        var keyword = query.Keyword?.Trim();
        RefAsync<int> total = 0;

        var list = await _db.Queryable<SysLoginLog>()
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x =>
                (x.Account != null && x.Account.Contains(keyword!)) ||
                (x.UserName != null && x.UserName.Contains(keyword!)) ||
                (x.Ip != null && x.Ip.Contains(keyword!)))
            .WhereIF(query.Success.HasValue, x => x.Success == query.Success!.Value)
            .WhereIF(query.StartTime.HasValue, x => x.LoginTime >= query.StartTime!.Value)
            .WhereIF(query.EndTime.HasValue, x => x.LoginTime <= query.EndTime!.Value)
            .OrderBy(x => x.LoginTime, OrderByType.Desc)
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);

        // 批量解析当前页所有 IP 的归属地，避免逐条查询造成重复开销。
        var locations = await _ipLocationService.ResolveManyAsync(list.Select(x => x.Ip));
        return new PageResult<LoginLogDto>
        {
            Items = list.Select(x =>
            {
                var dto = ToLoginLogDto(x);
                // 仅当 IP 非空且能命中归属地规则时才回填地理位置。
                if (x.Ip is not null && locations.TryGetValue(x.Ip.Trim(), out var location))
                {
                    dto.IpLocation = location.Location;
                }

                return dto;
            }).ToList(),
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

    /// <summary>
    /// 分页查询操作日志：支持按账号、模块、动作或请求路径关键字模糊匹配，按模块精确筛选、
    /// 按执行成功与否过滤，结果按创建时间与主键倒序返回并映射为 DTO。
    /// </summary>
    /// <param name="query">操作日志分页、关键词、模块与结果筛选条件。</param>
    /// <returns>当前页操作日志 DTO 列表及总条数。</returns>
    public async Task<PageResult<OperationLogDto>> GetOperationLogsAsync(OperationLogQuery query)
    {
        var keyword = query.Keyword?.Trim();
        var module = query.Module?.Trim();
        RefAsync<int> total = 0;

        var list = await _db.Queryable<SysOperationLog>()
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x =>
                (x.Account != null && x.Account.Contains(keyword!)) ||
                (x.Module != null && x.Module.Contains(keyword!)) ||
                (x.Action != null && x.Action.Contains(keyword!)) ||
                (x.Path != null && x.Path.Contains(keyword!)))
            .WhereIF(!string.IsNullOrWhiteSpace(module), x => x.Module == module)
            .WhereIF(query.Success.HasValue, x => x.Success == query.Success!.Value)
            .OrderBy(x => x.CreateTime, OrderByType.Desc)
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);

        return new PageResult<OperationLogDto>
        {
            Items = list.Select(ToOperationLogDto).ToList(),
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

    /// <summary>
    /// 物理清空 sys_login_log 表中的全部登录日志（Id 大于 0 的所有记录），用于管理员清理登录审计数据；
    /// 仅删除关系数据库记录，不会同步删除 Elasticsearch 中已索引的历史文档。
    /// </summary>
    public async Task ClearLoginLogsAsync()
    {
        await _db.Deleteable<SysLoginLog>().Where(x => x.Id > 0).ExecuteCommandAsync();
    }

    /// <summary>
    /// 物理清空 sys_operation_log 表中的全部操作日志（Id 大于 0 的所有记录），用于管理员清理操作审计数据；
    /// 仅删除关系数据库记录，不会同步删除 Elasticsearch 中已索引的历史文档。
    /// </summary>
    public async Task ClearOperationLogsAsync()
    {
        await _db.Deleteable<SysOperationLog>().Where(x => x.Id > 0).ExecuteCommandAsync();
    }

    /// <summary>
    /// 将登录日志实体映射为登录日志 DTO；被日志查询接口与仪表盘“最近登录”等场景复用，
    /// 不包含 IP 归属地字段，由调用方按需补充。
    /// </summary>
    public static LoginLogDto ToLoginLogDto(SysLoginLog x) => new()
    {
        Id = x.Id,
        Account = x.Account,
        UserName = x.UserName,
        Ip = x.Ip,
        UserAgent = x.UserAgent,
        Success = x.Success,
        Message = x.Message,
        LoginTime = x.LoginTime,
        TraceId = x.TraceId
    };

    /// <summary>
    /// 将操作日志实体映射为操作日志 DTO，保留用户、模块、动作、请求方法、路径、状态码、耗时、
    /// 错误信息与链路追踪标识等审计字段。
    /// </summary>
    private static OperationLogDto ToOperationLogDto(SysOperationLog x) => new()
    {
        Id = x.Id,
        UserId = x.UserId,
        Account = x.Account,
        Module = x.Module,
        Action = x.Action,
        HttpMethod = x.HttpMethod,
        Path = x.Path,
        RequestSummary = x.RequestSummary,
        Success = x.Success,
        StatusCode = x.StatusCode,
        DurationMs = x.DurationMs,
        Ip = x.Ip,
        ErrorMessage = x.ErrorMessage,
        TraceId = x.TraceId,
        CreateTime = x.CreateTime
    };

    /// <summary>
    /// 按指定最大长度截断字符串：空值原样返回，未超长时返回原值，超长时截取前 maxLength 个字符，
    /// 用于满足日志表各文本列的长度限制。
    /// </summary>
    /// <param name="value">待截断的原始字符串。</param>
    /// <param name="maxLength">允许保留的最大字符数。</param>
    /// <returns>截断后的字符串或原空值。</returns>
    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        return value.Length <= maxLength ? value : value[..maxLength];
    }
}
