// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/BackgroundTaskService.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using Microsoft.Extensions.Logging;
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

/// <summary>
/// BackgroundTaskService：应用服务/处理器（src/backend/LunarXanadu.Application/Services/BackgroundTaskService.cs）
/// </summary>
public class BackgroundTaskService
{
    private readonly ISqlSugarClient _db;
    private readonly IBackgroundTaskQueue _queue;
    private readonly IEventBus _eventBus;
    private readonly ILogger<BackgroundTaskService> _logger;
    private readonly Dictionary<string, ITaskHandler> _handlers;

    /// <summary>
    /// 构造函数：初始化 BackgroundTaskService 实例及其依赖
    /// </summary>
    public BackgroundTaskService(
        ISqlSugarClient db,
        IBackgroundTaskQueue queue,
        IEventBus eventBus,
        ILogger<BackgroundTaskService> logger,
        IEnumerable<ITaskHandler> handlers)
    {
        _db = db;
        _queue = queue;
        _eventBus = eventBus;
        _logger = logger;
        _handlers = handlers.ToDictionary(x => x.Name, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 获取 Handlers（BackgroundTaskService.GetHandlers）
    /// </summary>
    public List<TaskHandlerDto> GetHandlers()
        => _handlers.Values
            .OrderBy(x => x.Name)
            .Select(x => new TaskHandlerDto { Name = x.Name, Description = x.Description })
            .ToList();

    /// <summary>
    /// 分页查询（BackgroundTaskService.GetPageAsync）
    /// </summary>
    public async Task<PageResult<BackgroundTaskDto>> GetPageAsync(BackgroundTaskQuery query)
    {
        var keyword = query.Keyword?.Trim();
        var taskType = query.TaskType?.Trim();
        RefAsync<int> total = 0;
        var list = await _db.Queryable<SysBackgroundTask>()
            .Where(x => !x.IsDeleted)
            .WhereIF(query.Status.HasValue, x => x.Status == query.Status!.Value)
            .WhereIF(!string.IsNullOrWhiteSpace(taskType), x => x.TaskType == taskType)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x =>
                x.TaskType.Contains(keyword!) ||
                (x.Payload != null && x.Payload.Contains(keyword!)) ||
                (x.CreateBy != null && x.CreateBy.Contains(keyword!)))
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);

        return new PageResult<BackgroundTaskDto>
        {
            Items = list.Select(ToDto).ToList(),
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

    /// <summary>
    /// 获取（BackgroundTaskService.GetAsync）
    /// </summary>
    public async Task<BackgroundTaskDto> GetAsync(long id) => ToDto(await FindAsync(id));

    /// <summary>
    /// 创建（BackgroundTaskService.CreateAsync）
    /// </summary>
    public async Task<long> CreateAsync(CreateBackgroundTaskRequest request, string account)
    {
        var taskType = request.TaskType.Trim();
        if (!_handlers.ContainsKey(taskType))
        {
            throw new BusinessException($"不支持的后台任务类型：{taskType}");
        }

        var entity = new SysBackgroundTask
        {
            TaskType = taskType,
            Payload = string.IsNullOrWhiteSpace(request.Payload) ? null : request.Payload.Trim(),
            Status = 0,
            RetryCount = 0,
            CreateBy = account,
            CreateTime = DateTime.Now
        };
        var id = await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
        await _queue.EnqueueAsync(id);
        return id;
    }

    /// <summary>
    /// 取消（BackgroundTaskService.CancelAsync）
    /// </summary>
    public async Task CancelAsync(long id, string account)
    {
        var entity = await FindAsync(id);
        if (entity.Status == 1)
        {
            throw new BusinessException("任务执行中，无法取消");
        }

        if (entity.Status != 0)
        {
            throw new BusinessException("仅排队中的任务可以取消");
        }

        await _db.Updateable<SysBackgroundTask>()
            .SetColumns(x => new SysBackgroundTask
            {
                Status = 4,
                FinishedAt = DateTime.Now,
                UpdateBy = account,
                UpdateTime = DateTime.Now
            })
            .Where(x => x.Id == id && x.Status == 0)
            .ExecuteCommandAsync();
    }

    /// <summary>
    /// 重试（BackgroundTaskService.RetryAsync）
    /// </summary>
    public async Task RetryAsync(long id, string account)
    {
        var entity = await FindAsync(id);
        if (entity.Status is not (3 or 4))
        {
            throw new BusinessException("仅失败或已取消的任务允许重新入队");
        }

        var affected = await _db.Updateable<SysBackgroundTask>()
            .SetColumns(x => new SysBackgroundTask
            {
                Status = 0,
                Result = null,
                Error = null,
                StartedAt = null,
                FinishedAt = null,
                UpdateBy = account,
                UpdateTime = DateTime.Now
            })
            .Where(x => x.Id == id && (x.Status == 3 || x.Status == 4))
            .ExecuteCommandAsync();
        if (affected > 0)
        {
            await _queue.EnqueueAsync(id);
        }
    }

    /// <summary>
    /// Requeue 待处理（BackgroundTaskService.RequeuePendingAsync）
    /// </summary>
    public async Task RequeuePendingAsync(CancellationToken cancellationToken = default)
    {
        var taskIds = await _db.Queryable<SysBackgroundTask>()
            .Where(x => !x.IsDeleted && x.Status == 0)
            .OrderBy(x => x.Id)
            .Select(x => x.Id)
            .ToListAsync();
        foreach (var taskId in taskIds)
        {
            await _queue.EnqueueAsync(taskId, cancellationToken);
        }
    }

    /// <summary>
    /// 执行任务（BackgroundTaskService.ExecuteTaskAsync）
    /// </summary>
    public async Task ExecuteTaskAsync(long taskId, CancellationToken cancellationToken = default)
    {
        var task = await _db.Queryable<SysBackgroundTask>()
            .Where(x => x.Id == taskId && !x.IsDeleted)
            .FirstAsync();
        if (task is null || task.Status != 0)
        {
            return;
        }

        var startedAt = DateTime.Now;
        var affected = await _db.Updateable<SysBackgroundTask>()
            .SetColumns(x => new SysBackgroundTask
            {
                Status = 1,
                StartedAt = startedAt,
                RetryCount = task.RetryCount + 1
            })
            .Where(x => x.Id == taskId && x.Status == 0)
            .ExecuteCommandAsync();
        if (affected == 0)
        {
            return;
        }

        if (!_handlers.TryGetValue(task.TaskType, out var handler))
        {
            await MarkFailedAsync(task, $"未找到任务处理器：{task.TaskType}", startedAt);
            return;
        }

        try
        {
            var result = await handler.ExecuteAsync(task.Payload, cancellationToken);
            var finishedAt = DateTime.Now;
            await _db.Updateable<SysBackgroundTask>()
                .SetColumns(x => new SysBackgroundTask
                {
                    Status = 2,
                    Result = Truncate(result, 2000),
                    Error = null,
                    FinishedAt = finishedAt
                })
                .Where(x => x.Id == taskId)
                .ExecuteCommandAsync();
            await PublishFinishedAsync(task, true, null, finishedAt);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await _db.Updateable<SysBackgroundTask>()
                .SetColumns(x => new SysBackgroundTask
                {
                    Status = 0,
                    StartedAt = null
                })
                .Where(x => x.Id == taskId)
                .ExecuteCommandAsync();
            throw;
        }
        catch (Exception ex)
        {
            await MarkFailedAsync(task, ex.Message, startedAt);
        }
    }

    /// <summary>
    /// Mark 失败（BackgroundTaskService.MarkFailedAsync）
    /// </summary>
    private async Task MarkFailedAsync(SysBackgroundTask task, string error, DateTime startedAt)
    {
        var finishedAt = DateTime.Now;
        await _db.Updateable<SysBackgroundTask>()
            .SetColumns(x => new SysBackgroundTask
            {
                Status = 3,
                Error = Truncate(error, 2000),
                FinishedAt = finishedAt
            })
            .Where(x => x.Id == task.Id)
            .ExecuteCommandAsync();
        await PublishFinishedAsync(task, false, error, finishedAt);
    }

    /// <summary>
    /// 发布 Finished（BackgroundTaskService.PublishFinishedAsync）
    /// </summary>
    private async Task PublishFinishedAsync(SysBackgroundTask task, bool success, string? error, DateTime finishedAt)
    {
        try
        {
            await _eventBus.PublishAsync(new BackgroundTaskFinishedEvent
            {
                TaskId = task.Id,
                TaskType = task.TaskType,
                Success = success,
                Error = error,
                FinishedTime = finishedAt
            });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "发布后台任务事件失败 TaskId={TaskId}", task.Id);
        }
    }

    /// <summary>
    /// 查找（BackgroundTaskService.FindAsync）
    /// </summary>
    private async Task<SysBackgroundTask> FindAsync(long id)
    {
        var entity = await _db.Queryable<SysBackgroundTask>()
            .Where(x => x.Id == id && !x.IsDeleted)
            .FirstAsync();
        if (entity is null)
        {
            throw new BusinessException("后台任务不存在或已删除", 404);
        }

        return entity;
    }

    /// <summary>
    /// 处理 Truncate 相关业务逻辑（BackgroundTaskService.Truncate）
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
    /// 转换为 DTO（BackgroundTaskService.ToDto）
    /// </summary>
    private static BackgroundTaskDto ToDto(SysBackgroundTask x) => new()
    {
        Id = x.Id,
        TaskType = x.TaskType,
        Payload = x.Payload,
        Status = x.Status,
        RetryCount = x.RetryCount,
        Result = x.Result,
        Error = x.Error,
        StartedAt = x.StartedAt,
        FinishedAt = x.FinishedAt,
        CreateBy = x.CreateBy,
        CreateTime = x.CreateTime
    };
}
