// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/BackgroundServices/ApprovalTimeoutHostedService.cs（审批超时扫描后台服务）
// 主要职责：按配置间隔创建独立依赖注入作用域并调用 ApprovalService.ScanTimeoutTasksAsync，
//           处理审批节点超时提醒与自动通过/驳回；单轮扫描异常记录日志并在下一轮重试。
// ------------------------------------------------------------
using LunarXanadu.Application.Services.Modules.Workflow;

namespace LunarXanadu.Api.BackgroundServices;

/// <summary>
/// 审批超时扫描后台服务：应用启动后按 Approval:TimeoutScanIntervalSeconds（默认 30 秒，最小 5 秒）周期扫描超时任务，
/// 每次扫描通过作用域创建独立服务实例，避免长生命周期持有数据库连接与当前请求上下文。
/// </summary>
public class ApprovalTimeoutHostedService : BackgroundService
{
    /// <summary>作用域工厂：用于每轮扫描创建独立 DI 作用域并解析审批服务。</summary>
    private readonly IServiceScopeFactory _scopeFactory;
    /// <summary>应用配置：读取扫描间隔配置。</summary>
    private readonly IConfiguration _configuration;
    /// <summary>日志记录器：记录扫描异常，不阻断后续周期执行。</summary>
    private readonly ILogger<ApprovalTimeoutHostedService> _logger;

    /// <summary>
    /// 构造审批超时后台服务：注入作用域工厂、配置与日志记录器。
    /// </summary>
    /// <param name="scopeFactory">DI 作用域工厂。</param>
    /// <param name="configuration">应用配置。</param>
    /// <param name="logger">日志记录器。</param>
    public ApprovalTimeoutHostedService(IServiceScopeFactory scopeFactory, IConfiguration configuration, ILogger<ApprovalTimeoutHostedService> logger)
    {
        _scopeFactory = scopeFactory;
        _configuration = configuration;
        _logger = logger;
    }

    /// <summary>
    /// 后台执行循环：读取扫描间隔配置（非法或过小值回退为 30 秒并限制最小 5 秒），
    /// 周期性调用审批超时扫描方法，捕获异常记录告警后继续等待下一周期。
    /// </summary>
    /// <param name="stoppingToken">应用停止令牌。</param>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var configured = _configuration.GetValue<int?>("Approval:TimeoutScanIntervalSeconds") ?? 30;
        var intervalSeconds = configured < 5 ? 30 : configured;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(intervalSeconds));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var approvalService = scope.ServiceProvider.GetRequiredService<ApprovalService>();
                await approvalService.ScanTimeoutTasksAsync();
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // 单轮扫描失败只记录告警，等待下一周期继续，避免后台服务整体退出。
                _logger.LogWarning(ex, "审批超时任务定时扫描失败");
            }

            try
            {
                await timer.WaitForNextTickAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}
