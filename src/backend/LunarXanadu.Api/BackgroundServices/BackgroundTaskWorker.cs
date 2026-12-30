// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/BackgroundServices/BackgroundTaskWorker.cs
// 主要职责：后台任务队列的单消费者宿主服务。启动时先把数据库中仍处于排队状态的任务重新入队恢复，
//           随后循环从 BackgroundTaskQueue 取出任务 ID，在全新的 DI 作用域中调用 BackgroundTaskService
//           执行任务并持久化其状态，保证长耗时任务不阻塞 Web 请求且各任务使用独立的数据库/服务实例。
// ------------------------------------------------------------
using LunarXanadu.Core.Abstractions;

namespace LunarXanadu.Api.BackgroundServices;

/// <summary>
/// 后台任务消费者宿主服务：以单线程串行方式消费 <see cref="IBackgroundTaskQueue"/> 中的任务 ID，
/// 通过 <see cref="BackgroundTaskService"/> 完成任务的持久化状态推进与具体处理器调度。
/// 承担进程重启后的排队任务恢复职责，并对单个任务异常进行隔离与日志记录，避免一个失败任务终止整个消费循环。
/// </summary>
public class BackgroundTaskWorker : BackgroundService
{
    /// <summary>后台任务 ID 队列，由请求线程或本服务恢复逻辑写入，本类作为唯一消费者读取。</summary>
    private readonly IBackgroundTaskQueue _queue;
    /// <summary>作用域工厂：BackgroundTaskService、SqlSugar 客户端及任务处理器均为 Scoped，需要按任务创建独立作用域。</summary>
    private readonly IServiceScopeFactory _scopeFactory;
    /// <summary>日志记录器：记录任务恢复失败与任务执行异常，便于排查具体 TaskId 的失败原因。</summary>
    private readonly ILogger<BackgroundTaskWorker> _logger;
    /// <summary>并发消费数量：读取 BackgroundTask:Concurrency 配置（默认 2，限制 1-16），避免单个慢任务阻塞全部后台任务。</summary>
    private readonly int _concurrency;

    /// <summary>
    /// 注入后台任务队列、作用域工厂、配置与日志记录器，供宿主服务在启动与多个并发消费循环中使用。
    /// </summary>
    /// <param name="queue">承载待执行任务主键的队列。</param>
    /// <param name="scopeFactory">用于为每个任务创建独立依赖注入作用域。</param>
    /// <param name="configuration">应用配置，读取 BackgroundTask:Concurrency 并发消费数量。</param>
    /// <param name="logger">记录恢复与执行异常的日志器。</param>
    public BackgroundTaskWorker(
        IBackgroundTaskQueue queue,
        IServiceScopeFactory scopeFactory,
        IConfiguration configuration,
        ILogger<BackgroundTaskWorker> logger)
    {
        _queue = queue;
        _scopeFactory = scopeFactory;
        _logger = logger;
        _concurrency = Math.Clamp(configuration.GetValue<int?>("BackgroundTask:Concurrency") ?? 2, 1, 16);
    }

    /// <summary>
    /// 后台工作线程主循环。首先通过 <see cref="BackgroundTaskService.RequeuePendingAsync"/> 从数据库
    /// 恢复上次进程退出前仍处于排队/执行中状态的临时任务并重新入队；随后持续阻塞等待队列任务，
    /// 每取到一个任务便创建独立作用域调用 <see cref="BackgroundTaskService.ExecuteTaskAsync"/> 执行。
    /// 停止信号触发时正常退出；任务级异常被捕获记录而不影响后续任务消费。
    /// </summary>
    /// <param name="stoppingToken">应用宿主停止时触发，用于中止出队等待与当前任务执行。</param>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // 立即让出执行线程，避免在宿主启动阶段同步阻塞其他 HostedService 的启动流程。
        await Task.Yield();
        try
        {
            // 内存队列不跨进程持久化，重启后需扫描数据库把未完成任务重新投递到队列，避免任务丢失。
            using var scope = _scopeFactory.CreateScope();
            var service = scope.ServiceProvider.GetRequiredService<BackgroundTaskService>();
            await service.RequeuePendingAsync(stoppingToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // 恢复失败仅记录告警，不阻断服务启动；后续新提交的任务仍可正常消费。
            _logger.LogWarning(ex, "恢复排队中的后台任务失败");
        }

        // 启动多个并发消费循环共享同一通道，慢任务不再阻塞其他后台任务；同一任务由状态原子抢占保证仅执行一次。
        var consumers = Enumerable.Range(0, _concurrency)
            .Select(_ => ConsumeAsync(stoppingToken))
            .ToArray();
        await Task.WhenAll(consumers);
    }

    /// <summary>
    /// 单个后台任务消费循环：持续从队列读取任务主键，在独立 DI 作用域中调用 BackgroundTaskService 执行并持久化状态；
    /// 宿主停止时正常退出，单个任务异常记录后继续处理后续任务。
    /// </summary>
    private async Task ConsumeAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            long taskId;
            try
            {
                taskId = await _queue.DequeueAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                // 宿主停止导致出队等待被取消，结束消费循环。
                break;
            }

            try
            {
                // 每个任务使用独立作用域，确保数据库连接、缓存与处理器实例不跨任务复用或混用状态。
                using var scope = _scopeFactory.CreateScope();
                var service = scope.ServiceProvider.GetRequiredService<BackgroundTaskService>();
                await service.ExecuteTaskAsync(taskId, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // 仅在宿主主动停止时退出；若任务自身因其他原因取消，则按普通异常记录。
                break;
            }
            catch (Exception ex)
            {
                // 单个任务失败不能终止整个后台消费循环，记录错误后继续处理下一个任务。
                _logger.LogError(ex, "执行后台任务失败 TaskId={TaskId}", taskId);
            }
        }
    }
}
