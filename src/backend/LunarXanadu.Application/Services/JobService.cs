// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/JobService.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using Microsoft.Extensions.Logging;
using SqlSugar;
using LunarXanadu.Application.Common;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

/// <summary>
/// JobService：应用服务/处理器（src/backend/LunarXanadu.Application/Services/JobService.cs）
/// </summary>
public class JobService
{
    private readonly ISqlSugarClient _db;
    private readonly IEventBus _eventBus;
    private readonly ILogger<JobService> _logger;
    private readonly Dictionary<string, ITaskHandler> _handlers;

    /// <summary>
    /// 构造函数：初始化 JobService 实例及其依赖
    /// </summary>
    public JobService(
        ISqlSugarClient db,
        IEventBus eventBus,
        ILogger<JobService> logger,
        IEnumerable<ITaskHandler> handlers)
    {
        _db = db;
        _eventBus = eventBus;
        _logger = logger;
        _handlers = handlers.ToDictionary(x => x.Name, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 获取 Handlers（JobService.GetHandlers）
    /// </summary>
    public List<TaskHandlerDto> GetHandlers()
        => _handlers.Values
            .OrderBy(x => x.Name)
            .Select(x => new TaskHandlerDto { Name = x.Name, Description = x.Description })
            .ToList();

    /// <summary>
    /// 预览 Cron（JobService.PreviewCron）
    /// </summary>
    public CronPreviewDto PreviewCron(string cron)
    {
        var schedule = CronSchedule.Parse(cron);
        schedule.GetNextOccurrence(DateTime.Now, 5, out var nextRuns);
        if (nextRuns.Count == 0)
        {
            throw new BusinessException("Cron 表达式在未来 5 年内没有可执行时间");
        }

        return new CronPreviewDto
        {
            Cron = cron.Trim(),
            NextRuns = nextRuns
        };
    }

    /// <summary>
    /// 分页查询（JobService.GetPageAsync）
    /// </summary>
    public async Task<PageResult<JobDto>> GetPageAsync(JobQuery query)
    {
        var keyword = query.Keyword?.Trim();
        RefAsync<int> total = 0;
        var list = await _db.Queryable<SysJob>()
            .Where(x => !x.IsDeleted)
            .WhereIF(query.Status.HasValue, x => x.Status == query.Status!.Value)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x =>
                x.Name.Contains(keyword!) ||
                x.Cron.Contains(keyword!) ||
                x.Handler.Contains(keyword!) ||
                (x.Remark != null && x.Remark.Contains(keyword!)))
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);

        return new PageResult<JobDto>
        {
            Items = list.Select(ToDto).ToList(),
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

    /// <summary>
    /// 获取（JobService.GetAsync）
    /// </summary>
    public async Task<JobDto> GetAsync(long id) => ToDto(await FindAsync(id));

    /// <summary>
    /// 创建（JobService.CreateAsync）
    /// </summary>
    public async Task<long> CreateAsync(SaveJobRequest request, string account)
    {
        ValidateHandler(request.Handler);
        var cron = request.Cron.Trim();
        var schedule = CronSchedule.Parse(cron);
        var now = DateTime.Now;
        var status = request.Status == 1 ? 1 : 0;
        var entity = new SysJob
        {
            Name = request.Name.Trim(),
            Cron = cron,
            Handler = request.Handler.Trim(),
            Payload = NormalizeText(request.Payload),
            Status = status,
            NextRunTime = status == 1 ? RequireNextRun(schedule, now) : null,
            RunCount = 0,
            Remark = NormalizeText(request.Remark),
            CreateBy = account,
            CreateTime = now
        };
        return await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
    }

    /// <summary>
    /// 更新（JobService.UpdateAsync）
    /// </summary>
    public async Task UpdateAsync(long id, SaveJobRequest request, string account)
    {
        var entity = await FindAsync(id);
        ValidateHandler(request.Handler);
        var cron = request.Cron.Trim();
        var schedule = CronSchedule.Parse(cron);
        var now = DateTime.Now;
        var status = request.Status == 1 ? 1 : 0;
        entity.Name = request.Name.Trim();
        entity.Cron = cron;
        entity.Handler = request.Handler.Trim();
        entity.Payload = NormalizeText(request.Payload);
        entity.Status = status;
        entity.NextRunTime = status == 1 ? RequireNextRun(schedule, now) : null;
        entity.Remark = NormalizeText(request.Remark);
        entity.UpdateBy = account;
        entity.UpdateTime = now;
        await _db.Updateable(entity).ExecuteCommandAsync();
    }

    /// <summary>
    /// 删除（JobService.DeleteAsync）
    /// </summary>
    public async Task DeleteAsync(long id, string account)
    {
        _ = await FindAsync(id);
        await _db.Updateable<SysJob>()
            .SetColumns(x => new SysJob
            {
                IsDeleted = true,
                Status = 0,
                NextRunTime = null,
                UpdateBy = account,
                UpdateTime = DateTime.Now
            })
            .Where(x => x.Id == id && !x.IsDeleted)
            .ExecuteCommandAsync();
    }

    /// <summary>
    /// 设置状态（JobService.SetStatusAsync）
    /// </summary>
    public async Task SetStatusAsync(long id, int status, string account)
    {
        var entity = await FindAsync(id);
        var target = status == 1 ? 1 : 0;
        DateTime? nextRunTime = null;
        if (target == 1)
        {
            nextRunTime = RequireNextRun(CronSchedule.Parse(entity.Cron), DateTime.Now);
        }

        entity.Status = target;
        entity.NextRunTime = nextRunTime;
        entity.UpdateBy = account;
        entity.UpdateTime = DateTime.Now;
        await _db.Updateable(entity).ExecuteCommandAsync();
    }

    /// <summary>
    /// 运行（JobService.RunAsync）
    /// </summary>
    public async Task<JobLogDto> RunAsync(long id, string account, CancellationToken cancellationToken = default)
    {
        var job = await FindAsync(id);
        var log = await ExecuteJobAsync(job, account, null, cancellationToken);
        return ToLogDto(log);
    }

    /// <summary>
    /// 获取日志（JobService.GetLogsAsync）
    /// </summary>
    public async Task<PageResult<JobLogDto>> GetLogsAsync(JobLogQuery query)
    {
        var keyword = query.Keyword?.Trim();
        RefAsync<int> total = 0;
        var list = await _db.Queryable<SysJobLog>()
            .Where(x => !x.IsDeleted)
            .WhereIF(query.JobId.HasValue, x => x.JobId == query.JobId!.Value)
            .WhereIF(query.Status.HasValue, x => x.Status == query.Status!.Value)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x =>
                x.JobName.Contains(keyword!) ||
                x.Handler.Contains(keyword!) ||
                (x.Result != null && x.Result.Contains(keyword!)) ||
                (x.Error != null && x.Error.Contains(keyword!)))
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);

        return new PageResult<JobLogDto>
        {
            Items = list.Select(ToLogDto).ToList(),
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

    /// <summary>
    /// 执行 Due Jobs（JobService.ExecuteDueJobsAsync）
    /// </summary>
    public async Task ExecuteDueJobsAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTime.Now;
        var jobs = await _db.Queryable<SysJob>()
            .Where(x => !x.IsDeleted && x.Status == 1 && x.NextRunTime != null && x.NextRunTime <= now)
            .OrderBy(x => x.NextRunTime)
            .Take(20)
            .ToListAsync();
        foreach (var job in jobs)
        {
            DateTime? nextRun = null;
            try
            {
                var schedule = CronSchedule.Parse(job.Cron);
                nextRun = schedule.GetNextOccurrence(now);
            }
            catch
            {
                nextRun = null;
            }

            await ExecuteJobAsync(job, "schedule", nextRun, cancellationToken);
        }
    }

    /// <summary>
    /// 执行任务（JobService.ExecuteJobAsync）
    /// </summary>
    private async Task<SysJobLog> ExecuteJobAsync(
        SysJob job,
        string trigger,
        DateTime? nextRunTime,
        CancellationToken cancellationToken)
    {
        var startTime = DateTime.Now;
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var status = 1;
        string? result = null;
        string? error = null;
        try
        {
            if (!_handlers.TryGetValue(job.Handler, out var handler))
            {
                throw new BusinessException($"未找到任务处理器：{job.Handler}");
            }

            result = await handler.ExecuteAsync(job.Payload, cancellationToken);
        }
        catch (Exception ex)
        {
            status = 0;
            error = ex.Message;
        }
        finally
        {
            stopwatch.Stop();
        }

        var endTime = DateTime.Now;
        var log = new SysJobLog
        {
            JobId = job.Id,
            JobName = job.Name,
            Handler = job.Handler,
            Status = status,
            StartTime = startTime,
            EndTime = endTime,
            DurationMs = stopwatch.ElapsedMilliseconds,
            Result = Truncate(result, 2000),
            Error = Truncate(error, 2000),
            CreateBy = trigger,
            CreateTime = startTime
        };
        log.Id = await _db.Insertable(log).ExecuteReturnBigIdentityAsync();

        job.LastRunTime = startTime;
        job.RunCount += 1;
        if (nextRunTime.HasValue)
        {
            job.NextRunTime = nextRunTime;
        }

        await _db.Updateable(job).ExecuteCommandAsync();

        try
        {
            await _eventBus.PublishAsync(new JobExecutedEvent
            {
                JobId = job.Id,
                JobName = job.Name,
                Handler = job.Handler,
                Success = status == 1,
                Error = error,
                ExecutedTime = endTime
            });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "发布定时任务事件失败 JobId={JobId}", job.Id);
        }

        return log;
    }

    /// <summary>
    /// 校验处理器（JobService.ValidateHandler）
    /// </summary>
    private void ValidateHandler(string handler)
    {
        var name = handler?.Trim() ?? string.Empty;
        if (!_handlers.ContainsKey(name))
        {
            throw new BusinessException($"不支持的任务处理器：{name}");
        }
    }

    /// <summary>
    /// Require Next 运行（JobService.RequireNextRun）
    /// </summary>
    private static DateTime RequireNextRun(CronSchedule schedule, DateTime from)
        => schedule.GetNextOccurrence(from) ?? throw new BusinessException("Cron 表达式在未来 5 年内没有可执行时间");

    /// <summary>
    /// 查找（JobService.FindAsync）
    /// </summary>
    private async Task<SysJob> FindAsync(long id)
    {
        var entity = await _db.Queryable<SysJob>()
            .Where(x => x.Id == id && !x.IsDeleted)
            .FirstAsync();
        if (entity is null)
        {
            throw new BusinessException("定时任务不存在或已删除", 404);
        }

        return entity;
    }

    /// <summary>
    /// 规范化 Text（JobService.NormalizeText）
    /// </summary>
    private static string? NormalizeText(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;
    }

    /// <summary>
    /// 处理 Truncate 相关业务逻辑（JobService.Truncate）
    /// </summary>
    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        return value.Length <= maxLength ? value : value[..maxLength];
    }

    /// <summary>
    /// 转换为 DTO（JobService.ToDto）
    /// </summary>
    private static JobDto ToDto(SysJob x) => new()
    {
        Id = x.Id,
        Name = x.Name,
        Cron = x.Cron,
        Handler = x.Handler,
        Payload = x.Payload,
        Status = x.Status,
        NextRunTime = x.NextRunTime,
        LastRunTime = x.LastRunTime,
        RunCount = x.RunCount,
        Remark = x.Remark,
        CreateBy = x.CreateBy,
        CreateTime = x.CreateTime,
        UpdateTime = x.UpdateTime
    };

    /// <summary>
    /// 转日志 DTO（JobService.ToLogDto）
    /// </summary>
    private static JobLogDto ToLogDto(SysJobLog x) => new()
    {
        Id = x.Id,
        JobId = x.JobId,
        JobName = x.JobName,
        Handler = x.Handler,
        Status = x.Status,
        StartTime = x.StartTime,
        EndTime = x.EndTime,
        DurationMs = x.DurationMs,
        Result = x.Result,
        Error = x.Error
    };
}
