using LunarXanadu.Core.Abstractions;

namespace LunarXanadu.Core.Common;

/// <summary>
/// 线程安全的雪花 ID 生成器：41 位毫秒时间戳 + 5 位数据中心 + 5 位工作节点 + 12 位序列。
/// </summary>
public sealed class SnowflakeIdGenerator : ISnowflakeIdGenerator
{
    private const int WorkerIdBits = 5;
    private const int DatacenterIdBits = 5;
    private const int SequenceBits = 12;
    private const int MaxWorkerId = (1 << WorkerIdBits) - 1;
    private const int MaxDatacenterId = (1 << DatacenterIdBits) - 1;
    private const long SequenceMask = (1L << SequenceBits) - 1;
    private const int WorkerIdShift = SequenceBits;
    private const int DatacenterIdShift = SequenceBits + WorkerIdBits;
    private const int TimestampLeftShift = SequenceBits + WorkerIdBits + DatacenterIdBits;

    private readonly object _lock = new();
    private readonly long _epochMillis;
    private readonly long _workerId;
    private readonly long _datacenterId;
    private long _lastTimestamp = -1L;
    private long _sequence;

    public SnowflakeIdGenerator(SnowflakeSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.WorkerId is < 0 or > MaxWorkerId)
        {
            throw new ArgumentOutOfRangeException(nameof(settings), $"WorkerId 必须在 0-{MaxWorkerId} 之间");
        }

        if (settings.DatacenterId is < 0 or > MaxDatacenterId)
        {
            throw new ArgumentOutOfRangeException(nameof(settings), $"DatacenterId 必须在 0-{MaxDatacenterId} 之间");
        }

        var epoch = settings.EpochUtc.Kind == DateTimeKind.Unspecified
            ? DateTime.SpecifyKind(settings.EpochUtc, DateTimeKind.Utc)
            : settings.EpochUtc.ToUniversalTime();
        _epochMillis = new DateTimeOffset(epoch).ToUnixTimeMilliseconds();
        if (_epochMillis >= DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())
        {
            throw new InvalidOperationException("Snowflake:EpochUtc 必须早于当前时间");
        }

        _workerId = settings.WorkerId;
        _datacenterId = settings.DatacenterId;
    }

    public long NextId()
    {
        lock (_lock)
        {
            var timestamp = CurrentMillis();
            if (timestamp < _lastTimestamp)
            {
                throw new InvalidOperationException($"系统时钟回拨 {_lastTimestamp - timestamp} 毫秒，拒绝生成雪花 ID");
            }

            if (timestamp == _lastTimestamp)
            {
                _sequence = (_sequence + 1) & SequenceMask;
                if (_sequence == 0)
                {
                    timestamp = WaitNextMillis(_lastTimestamp);
                }
            }
            else
            {
                _sequence = 0;
            }

            _lastTimestamp = timestamp;
            return ((timestamp - _epochMillis) << TimestampLeftShift)
                | (_datacenterId << DatacenterIdShift)
                | (_workerId << WorkerIdShift)
                | _sequence;
        }
    }

    private static long CurrentMillis() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    private static long WaitNextMillis(long lastTimestamp)
    {
        var timestamp = CurrentMillis();
        while (timestamp <= lastTimestamp)
        {
            Thread.Sleep(1);
            timestamp = CurrentMillis();
        }

        return timestamp;
    }
}
