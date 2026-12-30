// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/Monitor/BackgroundTaskService.cs
// 主要职责：负责后台任务队列的业务管理，包括任务创建入队、分页查询、取消、失败/取消重试、
//           排队任务重新投递与任务执行调度；维护 sys_background_task 的任务状态（0 排队、1 执行中、
//           2 成功、3 失败、4 已取消）、执行结果与错误记录，并在任务完成时发布领域事件。
// ------------------------------------------------------------
using Microsoft.Extensions.Logging;
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Framework.Monitor;

/// <summary>
/// 后台任务应用服务：负责任务的持久化记录、队列投递与执行编排。任务状态使用整型编码：
/// 0 排队中、1 执行中、2 成功、3 失败、4 已取消；支持按注册的 ITaskHandler 名称路由执行，
/// 提供创建、取消、重试、启动补投、分页查询以及原子抢占式执行，任务结束或失败时发布完成事件。
/// </summary>
public class BackgroundTaskService
{
    /// <summary>SqlSugar 数据库客户端，用于读写 sys_background_task 任务记录。</summary>
    private readonly ISqlSugarClient _db;

    /// <summary>后台任务队列抽象，用于把待执行任务编号投递给后台消费者。</summary>
    private readonly IBackgroundTaskQueue _queue;

    /// <summary>进程内事件总线，用于在任务完成或失败后发布 BackgroundTaskFinishedEvent。</summary>
    private readonly IEventBus _eventBus;

    /// <summary>日志记录器，用于在发布任务完成事件失败时输出告警。</summary>
    private readonly ILogger<BackgroundTaskService> _logger;

    /// <summary>任务处理器注册表：统一提供内置与插件处理器列表、元数据与实例解析。</summary>
    private readonly TaskHandlerRegistry _registry;

    /// <summary>任务处理器使用守卫：创建任务时校验处理器存在性、JSON 参数结构与高风险权限。</summary>
    private readonly TaskHandlerGuardService _guard;

    /// <summary>自定义任务处理器服务：合并页面配置的处理器到列表，并在执行时按参数模板渲染后委托基础执行器。</summary>
    private readonly CustomJobHandlerService _customHandlers;

    /// <summary>执行中任务取消令牌注册表（单例），用于取消接口中断正在执行的后台任务。</summary>
    private readonly BackgroundTaskCancellationRegistry _cancellationRegistry;

    /// <summary>
    /// 注入数据库客户端、后台任务队列、事件总线、日志器、任务处理器注册表、使用守卫与自定义任务处理器服务；
    /// 处理器实例、插件目录与页面自定义处理器由注册表及自定义服务统一管理，创建任务前由守卫校验参数与权限。
    /// </summary>
    public BackgroundTaskService(
        ISqlSugarClient db,
        IBackgroundTaskQueue queue,
        IEventBus eventBus,
        ILogger<BackgroundTaskService> logger,
        TaskHandlerRegistry registry,
        TaskHandlerGuardService guard,
        CustomJobHandlerService customHandlers,
        BackgroundTaskCancellationRegistry cancellationRegistry)
    {
        _db = db;
        _queue = queue;
        _eventBus = eventBus;
        _logger = logger;
        _registry = registry;
        _guard = guard;
        _customHandlers = customHandlers;
        _cancellationRegistry = cancellationRegistry;
    }

    /// <summary>
    /// 返回当前可用的后台任务处理器元数据（内置 + 插件 + 页面配置的自定义处理器），按名称升序排序，
    /// 包含分类、风险等级、参数示例与字段定义，供管理端展示与动态渲染任务参数表单。
    /// </summary>
    /// <returns>任务处理器 DTO 列表。</returns>
    public async Task<List<TaskHandlerDto>> GetHandlersAsync()
    {
        var result = _registry.GetHandlers();
        var names = result.Select(x => x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var custom in await _customHandlers.GetEnabledHandlersAsync())
        {
            if (names.Add(custom.Name))
            {
                result.Add(custom);
            }
        }

        return result.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// 分页查询未删除的后台任务：支持按任务状态、任务类型精确筛选，以及按任务类型、
    /// 负载内容或创建人关键字模糊搜索，结果按主键倒序返回并映射为 DTO。
    /// </summary>
    /// <param name="query">任务分页、状态、类型与关键字查询条件。</param>
    /// <returns>当前页后台任务 DTO 列表及总条数。</returns>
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
    /// 按主键查询未删除的后台任务详情并返回 DTO；任务不存在或已删除时抛出 404 业务异常。
    /// </summary>
    /// <param name="id">后台任务主键。</param>
    /// <returns>后台任务 DTO。</returns>
    public async Task<BackgroundTaskDto> GetAsync(long id) => ToDto(await FindAsync(id));

    /// <summary>
    /// 创建后台任务并入队：去除任务类型首尾空白后校验是否存在同名已注册处理器（忽略大小写），
    /// 不支持的类型抛出业务异常；随后以状态 0（排队中）、重试次数 0 写入 sys_background_task，
    /// 负载去除空白后为空则存 null，拿到主键后立即投递到后台任务队列并返回任务编号。
    /// </summary>
    /// <param name="request">创建请求，包含任务类型与可选负载。</param>
    /// <param name="account">创建人账号。</param>
    /// <returns>新建后台任务的主键编号。</returns>
    public async Task<long> CreateAsync(CreateBackgroundTaskRequest request, string account)
    {
        var taskType = request.TaskType.Trim();
        // 创建前统一校验处理器存在性、JSON 参数结构、高风险权限与 workflow 子步骤，避免产生无法执行或越权的任务。
        await _guard.EnsureCanUseAsync(taskType, request.Payload);
        var entity = new SysBackgroundTask
        {
            TaskType = taskType,
            Payload = string.IsNullOrWhiteSpace(request.Payload) ? null : request.Payload.Trim(),
            Status = 0,
            RetryCount = 0,
            CreateBy = account,
            CreateTime = DateTime.Now
        };
        // 先落库拿到任务编号再入队，保证后台消费者取到编号时任务记录已经存在。
        var id = await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
        await _queue.EnqueueAsync(id);
        return id;
    }

    /// <summary>
    /// 取消排队中的后台任务：执行中（状态 1）直接提示无法取消，非排队状态提示仅排队任务可取消；
    /// 通过带 Status=0 条件的更新将任务置为 4（已取消），并记录完成时间与操作人，
    /// 若任务已被执行线程抢占则不会覆盖其状态。
    /// </summary>
    /// <param name="id">要取消的后台任务主键。</param>
    /// <param name="account">执行取消操作的操作人账号。</param>
    public async Task CancelAsync(long id, string account)
    {
        var entity = await FindAsync(id);
        if (entity.Status == 0)
        {
            // 仅当记录仍为排队中时才写入已取消，防止与执行线程的状态抢占并发覆盖。
            var affected = await _db.Updateable<SysBackgroundTask>()
                .SetColumns(x => new SysBackgroundTask
                {
                    Status = 4,
                    FinishedAt = DateTime.Now,
                    UpdateBy = account,
                    UpdateTime = DateTime.Now
                })
                .Where(x => x.Id == id && x.Status == 0)
                .ExecuteCommandAsync();
            if (affected > 0)
            {
                return;
            }

            // 并发窗口内任务可能已被执行线程抢占，重新读取后按执行中取消流程处理。
            entity = await FindAsync(id);
        }

        if (entity.Status == 1)
        {
            // 执行中的任务通过当前进程取消令牌注册表发送取消信号，执行线程捕获取消后写入状态 4。
            if (_cancellationRegistry.TryCancel(id))
            {
                await _db.Updateable<SysBackgroundTask>()
                    .SetColumns(x => new SysBackgroundTask { UpdateBy = account, UpdateTime = DateTime.Now })
                    .Where(x => x.Id == id)
                    .ExecuteCommandAsync();
                return;
            }

            throw new BusinessException("任务执行中，当前实例未能发送取消信号，请稍后重试");
        }

        throw new BusinessException("仅排队中或执行中的任务可以取消");
    }

    /// <summary>
    /// 重试失败或已取消的后台任务：仅状态 3（失败）与 4（已取消）允许重试，其余状态抛出业务异常；
    /// 使用带原状态条件的更新将任务重置为 0（排队中）并清空结果、错误、开始/完成时间，
    /// 仅当实际更新成功时再把任务编号重新投递到后台队列，防止并发重复入队。
    /// </summary>
    /// <param name="id">要重试的后台任务主键。</param>
    /// <param name="account">执行重试操作的操作人账号。</param>
    public async Task RetryAsync(long id, string account)
    {
        var entity = await FindAsync(id);
        if (entity.Status is not (3 or 4))
        {
            throw new BusinessException("仅失败或已取消的任务允许重新入队");
        }

        // 以“原状态为失败或已取消”为条件重置任务，避免并发重试或状态变化导致重复调度。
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
            // 仅本次成功抢到重置权的请求负责入队，避免同一任务被投递多次。
            await _queue.EnqueueAsync(id);
        }
    }

    /// <summary>
    /// 重新投递所有待处理任务：查询未删除且状态为 0（排队中）的任务编号，按主键升序逐个写入
    /// 后台任务队列，通常用于应用启动时恢复进程重启前已落库但尚未执行的任务。
    /// </summary>
    /// <param name="cancellationToken">投递任务编号到队列时使用的取消令牌。</param>
    public async Task RequeuePendingAsync(CancellationToken cancellationToken = default)
    {
        var taskIds = await _db.Queryable<SysBackgroundTask>()
            .Where(x => !x.IsDeleted && x.Status == 0)
            .OrderBy(x => x.Id)
            .Select(x => x.Id)
            .ToListAsync();
        // 按主键顺序逐个入队，尽量保持任务创建顺序。
        foreach (var taskId in taskIds)
        {
            await _queue.EnqueueAsync(taskId, cancellationToken);
        }
    }

    /// <summary>
    /// 执行指定后台任务：查询未删除且状态为 0（排队中）的任务，若不存在或状态不符则直接返回；
    /// 以 Status=0 为条件原子抢占并更新为状态 1（执行中）、记录开始时间、重试次数加 1，
    /// 抢占失败则直接返回；找不到对应 ITaskHandler 时标记为失败；否则调用处理器执行，
    /// 成功时写入状态 2（成功）、截断结果并发布完成事件；若因取消令牌触发 OperationCanceledException，
    /// 则把任务回退为 0（排队中）并清空开始时间后继续抛出；其他异常统一标记状态 3（失败）并发布失败事件。
    /// </summary>
    /// <param name="taskId">要执行的后台任务主键。</param>
    /// <param name="cancellationToken">传递给任务处理器的取消令牌。</param>
    public async Task ExecuteTaskAsync(long taskId, CancellationToken cancellationToken = default)
    {
        var task = await _db.Queryable<SysBackgroundTask>()
            .Where(x => x.Id == taskId && !x.IsDeleted)
            .FirstAsync();
        // 仅处理仍未删除且处于排队中的任务，终态任务重复投递时直接忽略。
        if (task is null || task.Status != 0)
        {
            return;
        }

        var startedAt = DateTime.Now;
        // 以 Status=0 为条件原子抢占任务并累加重试次数，确保同一任务不会被多个消费者并发执行。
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
            // 抢占失败说明任务已被取消或被其他执行者取走，本次无需继续执行。
            return;
        }

        using var cts = _cancellationRegistry.Register(taskId, cancellationToken);
        var taskToken = cts.Token;
        try
        {
            // 按名称解析内置/插件处理器；未命中时交给自定义任务处理器按参数模板渲染后执行基础执行器，
            // 处理器缺失、插件卸载或模板异常均统一转为任务失败终态，避免异常穿透导致任务停留在执行中。
            var handler = _registry.Resolve(task.TaskType);
            var result = handler is not null
                ? await handler.ExecuteAsync(task.Payload, taskToken)
                : await _customHandlers.ExecuteAsync(task.TaskType, task.Payload, taskToken);
            var finishedAt = DateTime.Now;
            // 执行成功：记录状态 2（成功）、截断后的结果文本，并清空历史错误信息。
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
            // 宿主停机导致执行中断时，将任务回退为排队中，待下次重新投递而不是记为失败。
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
        catch (OperationCanceledException) when (taskToken.IsCancellationRequested)
        {
            // 管理员调用取消接口中断执行中任务：写入已取消终态并发布完成事件，不重新入队。
            var finishedAt = DateTime.Now;
            await _db.Updateable<SysBackgroundTask>()
                .SetColumns(x => new SysBackgroundTask
                {
                    Status = 4,
                    Result = null,
                    Error = null,
                    FinishedAt = finishedAt
                })
                .Where(x => x.Id == taskId)
                .ExecuteCommandAsync();
            await PublishFinishedAsync(task, false, "任务已取消", finishedAt);
        }
        catch (Exception ex)
        {
            // 业务或系统异常统一写入失败终态并记录截断后的错误消息，再发布失败事件。
            await MarkFailedAsync(task, ex.Message, startedAt);
        }
        finally
        {
            _cancellationRegistry.Unregister(taskId, cts);
        }
    }

    /// <summary>
    /// 将任务记录标记为失败终态（状态 3）：写入截断到 2000 字符的错误信息与完成时间，
    /// 随后发布失败完成事件通知关注方；供处理器缺失与执行抛异常两种失败路径共用。
    /// </summary>
    /// <param name="task">执行失败的后台任务实体。</param>
    /// <param name="error">失败原因文本，会按结果列长度截断。</param>
    /// <param name="startedAt">任务开始执行时间，保留参数用于调用方上下文一致。</param>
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
    /// 向进程内事件总线发布 BackgroundTaskFinishedEvent，携带任务编号、类型、成功标志、
    /// 错误信息与完成时间；事件总线异常会被捕获并记录告警，避免通知失败影响任务状态结果。
    /// </summary>
    /// <param name="task">已执行结束的后台任务实体。</param>
    /// <param name="success">任务是否执行成功。</param>
    /// <param name="error">失败时的错误摘要，成功时为 null。</param>
    /// <param name="finishedAt">任务完成时间。</param>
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
            // 事件发布失败仅告警，不回滚已经写入的任务状态。
            _logger.LogWarning(ex, "发布后台任务事件失败 TaskId={TaskId}", task.Id);
        }
    }

    /// <summary>
    /// 按主键查询未删除的后台任务实体；记录不存在或已软删除时抛出 404 业务异常。
    /// </summary>
    /// <param name="id">后台任务主键。</param>
    /// <returns>有效的后台任务实体。</returns>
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
    /// 按指定最大长度截断字符串：空值原样返回，超长时截取前 maxLength 个字符，
    /// 用于把任务结果与错误信息限制在数据库列长度（2000）以内。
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

    /// <summary>
    /// 将后台任务实体映射为对外 DTO，包含任务类型、负载、状态、重试次数、执行结果/错误、
    /// 起止时间与创建信息，不暴露内部审计修改字段。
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
