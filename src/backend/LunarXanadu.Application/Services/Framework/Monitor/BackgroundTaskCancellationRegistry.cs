// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/Monitor/BackgroundTaskCancellationRegistry.cs
// 主要职责：维护执行中后台任务的取消令牌注册表（进程内单例），使取消接口能够向正在执行的任务发送取消信号，
//           避免后台任务只能取消排队状态、执行中的耗时任务无法中止。任务结束或宿主停止时由执行流程注销令牌。
// ------------------------------------------------------------
using System.Collections.Concurrent;
using LunarXanadu.Core.Abstractions;

namespace LunarXanadu.Application.Services.Framework.Monitor;

/// <summary>
/// 后台任务取消令牌注册表（单例）：按任务主键保存与宿主停止令牌关联的 CancellationTokenSource，
/// 执行线程开始处理任务时注册、结束时注销，取消接口通过 TryCancel 触发对应任务取消；
/// 同一任务重复注册时取消旧令牌，防止状态竞争产生多个取消源。
/// </summary>
[AutoService(AutoServiceLifetime.Singleton)]
public sealed class BackgroundTaskCancellationRegistry
{
    /// <summary>执行中任务主键到取消源的并发字典，键为后台任务 ID。</summary>
    private readonly ConcurrentDictionary<long, CancellationTokenSource> _running = new();

    /// <summary>
    /// 为指定后台任务创建并注册取消源：新取消源链接宿主停止令牌，使应用停止与显式取消都能中断任务；
    /// 若同一任务已存在旧取消源则先取消并移除。返回创建的 CancellationTokenSource，调用方使用 using 释放并在结束时注销。
    /// </summary>
    public CancellationTokenSource Register(long taskId, CancellationToken hostToken)
    {
        var cts = CancellationTokenSource.CreateLinkedTokenSource(hostToken);
        if (_running.TryRemove(taskId, out var existing))
        {
            try
            {
                existing.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // 旧令牌可能已随任务结束释放，忽略即可。
            }
        }

        _running[taskId] = cts;
        return cts;
    }

    /// <summary>注销指定任务的取消源登记；仅当登记值与传入取消源一致时移除，避免误删后续重新注册的新取消源。</summary>
    public void Unregister(long taskId, CancellationTokenSource cts)
    {
        _running.TryRemove(new KeyValuePair<long, CancellationTokenSource>(taskId, cts));
    }

    /// <summary>
    /// 向执行中的任务发送取消信号：任务在当前进程正在执行且登记存在时取消其令牌并返回 true；
    /// 任务未开始、已完成或不在当前实例执行时返回 false。
    /// </summary>
    public bool TryCancel(long taskId)
    {
        if (!_running.TryGetValue(taskId, out var cts))
        {
            return false;
        }

        try
        {
            cts.Cancel();
            return true;
        }
        catch (ObjectDisposedException)
        {
            // 任务刚好执行结束释放了取消源，视为取消失败交由调用方提示重试。
            return false;
        }
    }
}
