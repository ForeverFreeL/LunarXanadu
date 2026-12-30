// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/BackgroundServices/JobSchedulerHostedService.cs（Web API 控制器、中间件、过滤器与后台服务）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using LunarXanadu.Application.Services;

namespace LunarXanadu.Api.BackgroundServices;

/// <summary>定时任务调度器：周期扫描到期任务并执行。</summary>
public class JobSchedulerHostedService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<JobSchedulerHostedService> _logger;

    /// <summary>
    /// 构造函数：初始化 JobSchedulerHostedService 实例及其依赖
    /// </summary>
    public JobSchedulerHostedService(IServiceScopeFactory scopeFactory, ILogger<JobSchedulerHostedService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    /// <summary>
    /// 执行（JobSchedulerHostedService.ExecuteAsync）
    /// </summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            try
            {
                using var scope = _scopeFactory.CreateScope();
                var jobService = scope.ServiceProvider.GetRequiredService<JobService>();
                await jobService.ExecuteDueJobsAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "扫描定时任务失败");
            }
        }
    }
}
