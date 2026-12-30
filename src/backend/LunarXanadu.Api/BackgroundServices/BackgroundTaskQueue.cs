// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/BackgroundServices/BackgroundTaskQueue.cs
// 主要职责：提供基于内存通道的后台任务 ID 队列实现。控制器或业务服务提交后台任务后，
//           只需把持久化任务主键入队；由 BackgroundTaskWorker 单消费者出队并执行，
//           从而将“任务登记”与“任务执行”解耦。
// ------------------------------------------------------------
using System.Threading.Channels;
using LunarXanadu.Core.Abstractions;

namespace LunarXanadu.Api.BackgroundServices;

/// <summary>
/// 后台任务队列的进程内实现：以无界 <see cref="Channel{T}"/> 缓冲待执行任务的主键（任务 ID）。
/// 队列本身不保存任务业务数据，真实状态由数据库中的后台任务表维护；生产方入队、后台工作线程出队，
/// 实现异步削峰与请求线程解耦。队列内容在进程重启后会丢失，因此启动时需由工作线程从数据库恢复待处理任务。
/// </summary>
public sealed class BackgroundTaskQueue : IBackgroundTaskQueue
{
    /// <summary>
    /// 存放待执行任务 ID 的无界通道。允许多个请求线程并发写入（SingleWriter=false），
    /// 也允许多个 BackgroundTaskWorker 消费循环并发读取（SingleReader=false），配合任务状态原子抢占保证同一任务仅执行一次。
    /// </summary>
    private readonly Channel<long> _channel = Channel.CreateUnbounded<long>(new UnboundedChannelOptions
    {
        SingleReader = false,
        SingleWriter = false
    });

    /// <summary>
    /// 将待执行任务的主键写入队列，供后台工作线程稍后消费执行。
    /// 启动时恢复任务或业务请求创建任务后调用；写入为异步操作，取消令牌可中止等待。
    /// </summary>
    /// <param name="taskId">已持久化的后台任务主键。</param>
    /// <param name="cancellationToken">用于取消入队等待的令牌。</param>
    public ValueTask EnqueueAsync(long taskId, CancellationToken cancellationToken = default)
        => _channel.Writer.WriteAsync(taskId, cancellationToken);

    /// <summary>
    /// 从队列中异步取出下一个待执行任务的主键；若队列为空则挂起等待新任务或取消信号。
    /// 仅由 BackgroundTaskWorker 调用，发生取消时抛出 <see cref="OperationCanceledException"/>。
    /// </summary>
    /// <param name="cancellationToken">宿主停止时传入的取消令牌。</param>
    /// <returns>下一个待执行任务的主键。</returns>
    public ValueTask<long> DequeueAsync(CancellationToken cancellationToken)
        => _channel.Reader.ReadAsync(cancellationToken);
}
