// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/BackgroundServices/JobSchedulerHostedService.cs
// 主要职责：定时任务调度宿主服务。以固定间隔轮询调用 JobService 扫描数据库或内存中已到执行时间的任务，
//           替代外部调度器在进程内完成调度触发；单次扫描异常被隔离记录，避免影响后续调度周期。
// ------------------------------------------------------------

namespace LunarXanadu.Api.BackgroundServices;

/// <summary>
/// 定时任务调度后台服务：默认每 1 秒唤醒一次（可通过 JobScheduler:ScanIntervalMs 配置，范围 500-60000 毫秒），
/// 在独立依赖注入作用域内解析 <see cref="JobService"/> 并调用 <see cref="JobService.ExecuteDueJobsAsync"/> 执行到期任务，
/// 支持固定间隔秒级调度；作为 <see cref="BackgroundService"/> 随应用宿主一同启动与优雅停止。
/// </summary>
public class JobSchedulerHostedService : BackgroundService
{
    /// <summary>作用域工厂：JobService 及其底层数据库客户端为 Scoped 生命周期，需每轮扫描创建新作用域。</summary>
    private readonly IServiceScopeFactory _scopeFactory;
    /// <summary>日志记录器：记录调度扫描过程中的未处理异常。</summary>
    private readonly ILogger<JobSchedulerHostedService> _logger;
    /// <summary>调度扫描间隔：默认 1000 毫秒，允许通过 JobScheduler:ScanIntervalMs 配置以平衡实时性与数据库开销。</summary>
    private readonly TimeSpan _scanInterval;

    /// <summary>
    /// 注入作用域工厂、应用配置与日志记录器：读取 JobScheduler:ScanIntervalMs（默认 1000 毫秒并限制在 500-60000 毫秒），
    /// 用于周期性解析定时任务服务并执行到期任务。
    /// </summary>
    /// <param name="scopeFactory">用于为每轮扫描创建独立 DI 作用域。</param>
    /// <param name="configuration">应用配置，用于读取调度扫描间隔。</param>
    /// <param name="logger">记录调度扫描异常的日志器。</param>
    public JobSchedulerHostedService(IServiceScopeFactory scopeFactory, IConfiguration configuration, ILogger<JobSchedulerHostedService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        var configuredMs = configuration.GetValue<int?>("JobScheduler:ScanIntervalMs") ?? 1000;
        _scanInterval = TimeSpan.FromMilliseconds(Math.Clamp(configuredMs, 500, 60000));
    }

    /// <summary>
    /// 调度主循环：每轮先按配置的扫描间隔等待，再在独立作用域中调用 <see cref="JobService.ExecuteDueJobsAsync"/>
    /// 执行所有到期任务；取消令牌触发时跳出循环，单轮异常记录后继续下一轮轮询。
    /// </summary>
    /// <param name="stoppingToken">应用宿主停止时触发，用于中断延时与本轮任务执行。</param>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // 让出启动线程，防止同步阻塞宿主启动流程。
        await Task.Yield();
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // 按配置的扫描间隔轮询（默认 1 秒）；使用 stoppingToken 使宿主停止时能立即结束等待。
                await Task.Delay(_scanInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                // 停止信号到达，结束调度循环。
                break;
            }

            try
            {
                // 每轮扫描创建独立作用域，避免长期持有数据库连接与 Scoped 服务造成状态累积。
                using var scope = _scopeFactory.CreateScope();
                var jobService = scope.ServiceProvider.GetRequiredService<JobService>();
                await jobService.ExecuteDueJobsAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // 仅宿主停止导致的中止才退出循环；其余取消按普通异常记录。
                break;
            }
            catch (Exception ex)
            {
                // 单轮调度异常不终止后台服务，记录后等待下一周期重试。
                _logger.LogError(ex, "扫描定时任务失败");
            }
        }
    }
}
