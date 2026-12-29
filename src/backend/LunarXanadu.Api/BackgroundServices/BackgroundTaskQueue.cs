using System.Threading.Channels;
using LunarXanadu.Core.Abstractions;

namespace LunarXanadu.Api.BackgroundServices;

public sealed class BackgroundTaskQueue : IBackgroundTaskQueue
{
    private readonly Channel<long> _channel = Channel.CreateUnbounded<long>(new UnboundedChannelOptions
    {
        SingleReader = true,
        SingleWriter = false
    });

    public ValueTask EnqueueAsync(long taskId, CancellationToken cancellationToken = default)
        => _channel.Writer.WriteAsync(taskId, cancellationToken);

    public ValueTask<long> DequeueAsync(CancellationToken cancellationToken)
        => _channel.Reader.ReadAsync(cancellationToken);
}
