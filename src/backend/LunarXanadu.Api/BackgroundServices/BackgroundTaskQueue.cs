// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/BackgroundServices/BackgroundTaskQueue.cs（Web API 控制器、中间件、过滤器与后台服务）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.Threading.Channels;
using LunarXanadu.Core.Abstractions;

namespace LunarXanadu.Api.BackgroundServices;

/// <summary>
/// BackgroundTaskQueue：类型定义（src/backend/LunarXanadu.Api/BackgroundServices/BackgroundTaskQueue.cs）
/// </summary>
public sealed class BackgroundTaskQueue : IBackgroundTaskQueue
{
    private readonly Channel<long> _channel = Channel.CreateUnbounded<long>(new UnboundedChannelOptions
    {
        SingleReader = true,
        SingleWriter = false
    });

    /// <summary>
    /// 处理 EnqueueAsync 相关业务逻辑（BackgroundTaskQueue.EnqueueAsync）
    /// </summary>
    public ValueTask EnqueueAsync(long taskId, CancellationToken cancellationToken = default)
        => _channel.Writer.WriteAsync(taskId, cancellationToken);

    /// <summary>
    /// 处理 DequeueAsync 相关业务逻辑（BackgroundTaskQueue.DequeueAsync）
    /// </summary>
    public ValueTask<long> DequeueAsync(CancellationToken cancellationToken)
        => _channel.Reader.ReadAsync(cancellationToken);
}
