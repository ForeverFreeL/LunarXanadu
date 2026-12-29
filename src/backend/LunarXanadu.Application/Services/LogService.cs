using Microsoft.Extensions.Logging;
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

public class LogService
{
    private readonly ISqlSugarClient _db;
    private readonly ILogger<LogService> _logger;
    private readonly IpLocationService _ipLocationService;
    private readonly ElasticsearchService _elasticsearch;

    public LogService(ISqlSugarClient db, ILogger<LogService> logger, IpLocationService ipLocationService, ElasticsearchService elasticsearch)
    {
        _db = db;
        _logger = logger;
        _ipLocationService = ipLocationService;
        _elasticsearch = elasticsearch;
    }

    public async Task WriteLoginAsync(string? account, string? userName, string? ip, string? userAgent, bool success, string? message, string? traceId)
    {
        try
        {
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
            await _elasticsearch.IndexAsync("login_log", loginLog);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "写入登录日志失败，TraceId={TraceId}", traceId);
        }
    }

    public async Task WriteOperationAsync(SysOperationLog log)
    {
        try
        {
            log.Module = Truncate(log.Module, 64);
            log.Action = Truncate(log.Action, 64);
            log.HttpMethod = Truncate(log.HttpMethod, 16);
            log.Path = Truncate(log.Path, 256);
            log.RequestSummary = Truncate(log.RequestSummary, 1024);
            log.Ip = Truncate(log.Ip, 64);
            log.ErrorMessage = Truncate(log.ErrorMessage, 1024);
            log.TraceId = Truncate(log.TraceId, 64);
            await _db.Insertable(log).ExecuteCommandAsync();
            await _elasticsearch.IndexAsync("operation_log", log);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "写入操作日志失败，TraceId={TraceId}", log.TraceId);
        }
    }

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

        var locations = await _ipLocationService.ResolveManyAsync(list.Select(x => x.Ip));
        return new PageResult<LoginLogDto>
        {
            Items = list.Select(x =>
            {
                var dto = ToLoginLogDto(x);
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

    public async Task ClearLoginLogsAsync()
    {
        await _db.Deleteable<SysLoginLog>().Where(x => x.Id > 0).ExecuteCommandAsync();
    }

    public async Task ClearOperationLogsAsync()
    {
        await _db.Deleteable<SysOperationLog>().Where(x => x.Id > 0).ExecuteCommandAsync();
    }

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

    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        return value.Length <= maxLength ? value : value[..maxLength];
    }
}
