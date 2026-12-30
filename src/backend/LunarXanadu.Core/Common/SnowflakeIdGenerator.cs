// ------------------------------------------------------------
// 文件说明：雪花算法 ID 生成器（Core 通用层）。
// 主要职责：实现 ISnowflakeIdGenerator，生成 64 位全局唯一、趋势递增的 long 型 ID；
//           采用 41 位毫秒时间戳 + 5 位数据中心 + 5 位工作节点 + 12 位毫秒内序列的位布局，
//           通过进程内锁保证并发安全，检测到时钟回拨时拒绝生成以防止重复编号。
// ------------------------------------------------------------
using LunarXanadu.Core.Abstractions;

namespace LunarXanadu.Core.Common;

/// <summary>
/// 线程安全的雪花 ID 生成器。
/// 64 位 ID 布局为：1 位固定符号位 0、41 位相对纪元毫秒时间戳、5 位数据中心编号、5 位工作节点编号、12 位毫秒内序列；
/// 同一实例通过锁串行生成，单节点每毫秒最多产生 4096 个 ID。时间戳部分保证整体趋势递增，
/// 节点位需在集群中保持唯一；系统时钟回拨时直接抛出异常而不会复用旧时间戳或序列。
/// </summary>
public sealed class SnowflakeIdGenerator : ISnowflakeIdGenerator
{
    // 各字段位宽共同决定 64 位布局：41 位时间戳（左移 22 位）+ 5 位数据中心（左移 17 位）+ 5 位工作节点（左移 12 位）+ 12 位序列。

    /// <summary>
    /// 工作节点编号占用位数（5 位），决定每个数据中心最多支持 32 个工作节点。
    /// </summary>
    private const int WorkerIdBits = 5;

    /// <summary>
    /// 数据中心编号占用位数（5 位），决定集群最多支持 32 个数据中心。
    /// </summary>
    private const int DatacenterIdBits = 5;

    /// <summary>
    /// 同一毫秒内序列号占用位数（12 位），决定单节点每毫秒最多生成 4096 个不重复 ID。
    /// </summary>
    private const int SequenceBits = 12;

    // 节点编号与序列的最大值均由相应位宽全 1 得到：5 位节点编号范围 0-31，12 位序列范围 0-4095。

    /// <summary>
    /// 工作节点编号允许的最大值（31），构造时用于校验配置的 WorkerId 是否越界。
    /// </summary>
    private const int MaxWorkerId = (1 << WorkerIdBits) - 1;

    /// <summary>
    /// 数据中心编号允许的最大值（31），构造时用于校验配置的 DatacenterId 是否越界。
    /// </summary>
    private const int MaxDatacenterId = (1 << DatacenterIdBits) - 1;

    /// <summary>
    /// 12 位序列号掩码（4095），用于序列递增后的按位与截断并判断是否溢出归零。
    /// </summary>
    private const long SequenceMask = (1L << SequenceBits) - 1;

    // 位移量按“序列 -> 工作节点 -> 数据中心 -> 时间戳”从低位到高位排列，拼接时各字段互不重叠。

    /// <summary>
    /// 工作节点编号左移位数（12），使其位于 12 位序列字段的高位之后。
    /// </summary>
    private const int WorkerIdShift = SequenceBits;

    /// <summary>
    /// 数据中心编号左移位数（17），使其位于工作节点与序列字段的高位之后。
    /// </summary>
    private const int DatacenterIdShift = SequenceBits + WorkerIdBits;

    /// <summary>
    /// 41 位毫秒时间戳差值的左移位数（22），使其占据 64 位整型的最高数据段。
    /// </summary>
    private const int TimestampLeftShift = SequenceBits + WorkerIdBits + DatacenterIdBits;

    /// <summary>
    /// 生成互斥锁：保护 <c>_lastTimestamp</c> 与 <c>_sequence</c> 的复合读写，确保并发调用 NextId 时序列递增与时间推进具有原子性。
    /// </summary>
    private readonly object _lock = new();

    /// <summary>
    /// 起始纪元的 Unix 毫秒时间戳，构造时由 EpochUtc 统一转换为 UTC 得到；ID 中的时间戳字段保存当前时间与该值的差值。
    /// </summary>
    private readonly long _epochMillis;

    /// <summary>
    /// 当前实例的工作节点编号（0-31），写入 ID 的 12-16 位，用于区分同一数据中心内的不同实例。
    /// </summary>
    private readonly long _workerId;

    /// <summary>
    /// 当前实例的数据中心编号（0-31），写入 ID 的 17-21 位，用于区分不同机房或部署区域。
    /// </summary>
    private readonly long _datacenterId;

    /// <summary>
    /// 上一次生成 ID 使用的绝对 Unix 毫秒时间戳，初值 -1 表示尚未生成；用于判断同毫秒递增、新毫秒重置序列以及时钟回拨。
    /// </summary>
    private long _lastTimestamp = -1L;

    /// <summary>
    /// 当前毫秒内已经使用的序列号（0-4095），同一毫秒内递增，进入新毫秒后归零；耗尽时等待下一毫秒。
    /// </summary>
    private long _sequence;

    /// <summary>
    /// 校验并初始化雪花 ID 生成器。
    /// WorkerId 与 DatacenterId 必须分别在 0-31 范围内，EpochUtc 会统一按 UTC 解释并必须早于当前 UTC 时间；
    /// 任一参数非法会立即抛出异常，避免运行期生成冲突或负数 ID。
    /// </summary>
    /// <param name="settings">雪花节点配置，包含节点编号与时间纪元。</param>
    /// <exception cref="ArgumentOutOfRangeException">WorkerId 或 DatacenterId 超出 0-31 范围时抛出。</exception>
    /// <exception cref="InvalidOperationException">EpochUtc 不早于当前 UTC 时间时抛出。</exception>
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

        // 未指定 Kind 的纪元按 UTC 解释，已知本地时间则转换为 UTC，保证不同部署时区下纪元毫秒值一致。
        var epoch = settings.EpochUtc.Kind == DateTimeKind.Unspecified
            ? DateTime.SpecifyKind(settings.EpochUtc, DateTimeKind.Utc)
            : settings.EpochUtc.ToUniversalTime();
        _epochMillis = new DateTimeOffset(epoch).ToUnixTimeMilliseconds();
        // 纪元必须早于当前时刻，否则时间戳差值为负或为 0，无法在 41 位正数空间内表示。
        if (_epochMillis >= DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())
        {
            throw new InvalidOperationException("Snowflake:EpochUtc 必须早于当前时间");
        }

        _workerId = settings.WorkerId;
        _datacenterId = settings.DatacenterId;
    }

    /// <summary>
    /// 生成下一个全局唯一且趋势递增的雪花 ID。
    /// 在当前毫秒内递增 12 位序列，序列耗尽（归零）时短暂等待下一毫秒；进入新毫秒时将序列重置为 0；
    /// 若系统时钟早于上次生成时间（回拨），直接抛出异常拒绝生成以防重复 ID。
    /// </summary>
    /// <returns>按位拼接后的 64 位雪花 ID。</returns>
    /// <exception cref="InvalidOperationException">检测到系统时钟回拨时抛出。</exception>
    public long NextId()
    {
        // 锁内完成时间读取、序列更新与位拼接，保证多线程并发调用时不会分配出相同时间戳与序列组合。
        lock (_lock)
        {
            var timestamp = CurrentMillis();
            if (timestamp < _lastTimestamp)
            {
                // 时钟回拨时不做等待或补偿，直接拒绝生成，避免相同时间戳与序列被重复分配或被外部误认为有效 ID。
                throw new InvalidOperationException($"系统时钟回拨 {_lastTimestamp - timestamp} 毫秒，拒绝生成雪花 ID");
            }

            if (timestamp == _lastTimestamp)
            {
                // 同一毫秒内将序列加一并掩码到 12 位；结果归零说明 4096 个序列号已耗尽，必须等待下一毫秒。
                _sequence = (_sequence + 1) & SequenceMask;
                if (_sequence == 0)
                {
                    timestamp = WaitNextMillis(_lastTimestamp);
                }
            }
            else
            {
                // 进入新的毫秒后序列从 0 重新计数。
                _sequence = 0;
            }

            _lastTimestamp = timestamp;
            // 将相对纪元的时间戳左移 22 位，再按位或入数据中心、工作节点与序列，拼接成 64 位 long 型 ID。
            return ((timestamp - _epochMillis) << TimestampLeftShift)
                | (_datacenterId << DatacenterIdShift)
                | (_workerId << WorkerIdShift)
                | _sequence;
        }
    }

    /// <summary>
    /// 获取当前 UTC Unix 毫秒时间戳，作为雪花 ID 的时间基准；统一使用 UTC 避免受服务器本地时区或夏令时调整影响。
    /// </summary>
    private static long CurrentMillis() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    /// <summary>
    /// 等待系统时钟推进到严格大于上次时间戳的下一毫秒并返回。
    /// 序列耗尽时在持锁状态下循环检查，每轮短睡眠 1 毫秒以降低 CPU 占用，直到时间戳超过 <paramref name="lastTimestamp"/>。
    /// </summary>
    /// <param name="lastTimestamp">刚耗尽的上一毫秒时间戳。</param>
    /// <returns>大于 <paramref name="lastTimestamp"/> 的新毫秒时间戳。</returns>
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
