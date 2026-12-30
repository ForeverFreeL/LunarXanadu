// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Modules/Integration/MqttService.cs
// 主要职责：MQTT 3.1.1 集成应用服务。提供 MQTT 配置状态摘要、按 Log（模拟）/Real（真实 Broker）模式
//           发布消息并写入领域事件审计；同时实现基于原生 TCP 的最小 MQTT 协议客户端
//           MqttWireClient，支持 CONNECT/CONNACK 握手、QoS0 发布、SUBSCRIBE/SUBACK 订阅、
//           心跳响应、QoS1 PUBACK 确认以及报文编解码。
// ------------------------------------------------------------
using System.Net.Sockets;
using System.Text;
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Modules.Integration;

/// <summary>
/// MQTT 集成业务服务：负责读取 MQTT 配置状态，以及校验发布请求后在 Log 模式执行模拟发布、
/// 在 Real 模式通过 <see cref="MqttWireClient"/> 将消息发布到真实 Broker。
/// 无论哪种模式，发布成功后都会把本次发布以 <c>SysDomainEvent</c> 形式持久化（载荷超过 4000 字符会截断），
/// 形成可审计的事件日志；后台订阅消费端复用同一 MQTT 线协议客户端接收消息。
/// </summary>
public class MqttService
{
    /// <summary>SqlSugar 数据库客户端：用于将发布记录写入领域事件表（含分表路由）。</summary>
    private readonly ISqlSugarClient _db;
    /// <summary>MQTT 配置：控制启用开关、Log/Real 模式、Broker 地址端口、认证、客户端标识与发布/订阅主题。</summary>
    private readonly MqttSettings _settings;
    /// <summary>分表配置：写入领域事件时用于决定 SysDomainEvent 的物理分表。</summary>
    private readonly ShardingSettings _shardingSettings;

    /// <summary>
    /// 注入数据库客户端、MQTT 配置与分表配置，供状态查询、消息发布和领域事件持久化使用。
    /// </summary>
    public MqttService(ISqlSugarClient db, MqttSettings settings, ShardingSettings shardingSettings)
    {
        _db = db;
        _settings = settings;
        _shardingSettings = shardingSettings;
    }

    /// <summary>
    /// 构造 MQTT 配置状态摘要，不建立任何 Broker 网络连接。
    /// 仅当 Mode 忽略大小写等于 Real 时返回 Real，其余（Log、空值或未知值）统一归一化为 Log；
    /// Configured 仅在 Host 非空且 Port 大于 0 时为 true，供后台页面评估是否具备真实连接条件。
    /// </summary>
    public MqttStatusDto GetStatus() => new()
    {
        Enabled = _settings.Enabled,
        // 运行模式白名单归一化：未知模式一律降级为 Log，避免因配置拼写错误向未预期 Broker 真实发送消息。
        Mode = string.Equals(_settings.Mode, "Real", StringComparison.OrdinalIgnoreCase) ? "Real" : "Log",
        Host = _settings.Host,
        Port = _settings.Port,
        PublishTopic = _settings.PublishTopic,
        SubscribeTopic = _settings.SubscribeTopic,
        Configured = !string.IsNullOrWhiteSpace(_settings.Host) && _settings.Port > 0
    };

    /// <summary>
    /// 发布一条 MQTT 消息：要求集成已启用，主题优先取请求中的 <c>Topic</c>，为空时回退到配置的默认发布主题，
    /// 两者均为空则抛出业务异常；事件名默认 <c>MqttPublished</c>。Real 模式先校验 Broker Host/Port，
    /// 再调用 <see cref="MqttWireClient.PublishAsync"/> 真正发布，底层网络异常统一转换为业务异常；
    /// Log 模式不发起网络请求。两种模式最后都会把事件名、截断至 4000 字符的载荷、操作人等写入领域事件表，
    /// 返回实际模式、主题、事件名和面向用户的发布结果说明。
    /// </summary>
    public async Task<MqttPublishResultDto> PublishAsync(MqttPublishRequest request, string account)
    {
        if (!_settings.Enabled) throw new BusinessException("MQTT 未启用");
        // 仅显式配置为 Real（忽略大小写）才真实连接 Broker，其他任何值都按安全的 Log 模拟模式处理。
        var mode = string.Equals(_settings.Mode, "Real", StringComparison.OrdinalIgnoreCase) ? "Real" : "Log";
        var topic = string.IsNullOrWhiteSpace(request.Topic) ? _settings.PublishTopic : request.Topic.Trim();
        if (string.IsNullOrWhiteSpace(topic)) throw new BusinessException("MQTT 发布主题不能为空");
        var eventName = string.IsNullOrWhiteSpace(request.EventName) ? "MqttPublished" : request.EventName.Trim();
        var payload = request.Payload;
        if (mode == "Real")
        {
            if (string.IsNullOrWhiteSpace(_settings.Host) || _settings.Port <= 0) throw new BusinessException("MQTT Broker 未配置");
            try
            {
                await MqttWireClient.PublishAsync(_settings, topic, payload);
            }
            catch (Exception ex) when (ex is not BusinessException)
            {
                // 将 Socket 超时、连接拒绝、协议异常等底层错误包装为业务异常，避免向调用方泄漏实现细节。
                throw new BusinessException($"MQTT 发布失败：{ex.Message}");
            }
        }

        // 无论 Log 模拟还是 Real 发布成功，都写入领域事件作为审计记录；事件载荷字段有长度上限，超长部分直接截断。
        await DomainEventSharding.InsertAsync(_db, _shardingSettings, new SysDomainEvent
        {
            EventName = eventName,
            Payload = payload.Length > 4000 ? payload[..4000] : payload,
            Status = 1,
            OccurredAt = DateTime.Now,
            CreateBy = account,
            CreateTime = DateTime.Now
        });
        return new MqttPublishResultDto
        {
            Mode = mode,
            Topic = topic,
            EventName = eventName,
            Message = mode == "Log" ? "已模拟发布到 MQTT 主题并写入事件日志" : "已发布到 MQTT Broker"
        };
    }
}

/// <summary>
/// 轻量级 MQTT 3.1.1 协议客户端，仅依赖 TCP 实现 CONNECT/CONNACK 握手、QoS0 PUBLISH 发布与断开、
/// SUBSCRIBE/SUBACK 订阅、心跳 PINGREQ/PINGRESP 响应以及 QoS1 消息的 PUBACK 确认。
/// 供 MQTT 发布接口与后台订阅消费宿主服务共用，不引入第三方 MQTT SDK。
/// </summary>
public static class MqttWireClient
{
    /// <summary>
    /// 以一次性短连接向指定主题发布 QoS0 消息：建立 TCP 连接后发送 CONNECT 并校验 CONNACK 返回码，
    /// 再发送携带主题名和 UTF-8 载荷的 PUBLISH 报文，最后发送 DISCONNECT 正常断开。
    /// 任一步骤失败抛出网络或 IO 异常，由上层转换为业务异常；连接和网络流通过 using 自动释放。
    /// </summary>
    public static async Task PublishAsync(MqttSettings settings, string topic, string payload, CancellationToken cancellationToken = default)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(settings.Host, settings.Port, cancellationToken);
        using var stream = client.GetStream();
        await SendConnectAsync(stream, settings, cancellationToken);
        await ReadConnAckAsync(stream, cancellationToken);
        var body = BuildPublishBody(topic, payload);
        // 固定头 0x30 表示 PUBLISH 且 DUP=0、QoS=0、RETAIN=0；QoS0 无需报文标识符和 PUBACK。
        await SendPacketAsync(stream, 0x30, body, cancellationToken);
        // 0xE0 为 DISCONNECT 报文，发送后由 using 关闭 TCP 连接，避免 Broker 将连接视为异常掉线。
        await SendPacketAsync(stream, 0xE0, [], cancellationToken);
    }

    /// <summary>
    /// 建立持久订阅连接并持续消费消息：完成 CONNECT/CONNACK 后发送 SUBSCRIBE（报文标识符固定为 1，请求 QoS0），
    /// 等待 SUBACK；随后循环读取服务端报文，收到 PINGREQ 时回复 PINGRESP，收到 PUBLISH 时解析主题、可选报文标识符
    /// 与 UTF-8 载荷并回调 <paramref name="onMessage"/>，对 QoS1 消息回发 PUBACK。
    /// 阻塞直到取消令牌触发、连接关闭或协议读取异常，TcpClient 与 NetworkStream 会被释放。
    /// </summary>
    public static async Task SubscribeAsync(
        MqttSettings settings,
        string topic,
        Func<string, string, Task> onMessage,
        CancellationToken cancellationToken = default)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(settings.Host, settings.Port, cancellationToken);
        using var stream = client.GetStream();
        await SendConnectAsync(stream, settings, cancellationToken);
        await ReadConnAckAsync(stream, cancellationToken);
        var topicBytes = Encoding.UTF8.GetBytes(topic);
        var subBody = new List<byte> { 0x00, 0x01, (byte)(topicBytes.Length >> 8), (byte)topicBytes.Length };
        subBody.AddRange(topicBytes);
        subBody.Add(0x00);
        // 0x82 为 SUBSCRIBE 固定头（QoS1 标志位必须为 1），变长部分包含报文标识符 1、主题过滤器和请求 QoS0。
        await SendPacketAsync(stream, 0x82, subBody.ToArray(), cancellationToken);
        // 在进入常规消息循环前先读到 SUBACK（报文类型 9），丢弃订阅确认报文避免误当作业务发布消息。
        while (true)
        {
            var (header, _) = await ReadPacketAsync(stream, cancellationToken);
            if ((header >> 4) == 9) break;
        }

        while (!cancellationToken.IsCancellationRequested)
        {
            var (header, payload) = await ReadPacketAsync(stream, cancellationToken);
            var type = header >> 4;
            // 报文类型 12 是 Broker 发来的 PINGREQ，必须回复 PINGRESP（0xD0）以维持会话活性。
            if (type == 12)
            {
                await SendPacketAsync(stream, 0xD0, [], cancellationToken);
                continue;
            }

            // 仅处理 PUBLISH（类型 3）；固定头低两位 QoS 与主题长度决定后续协议字段布局。
            if (type != 3 || payload.Length < 2) continue;
            var qos = (header >> 1) & 0x03;
            var topicLength = (payload[0] << 8) | payload[1];
            if (payload.Length < 2 + topicLength) continue;
            var messageTopic = Encoding.UTF8.GetString(payload, 2, topicLength);
            var index = 2 + topicLength;
            ushort packetId = 0;
            // QoS1/QoS2 的 PUBLISH 在主题后带 2 字节报文标识符，QoS0 则没有；QoS2 当前未做完整握手，仅按同一布局跳读并回调。
            if (qos > 0)
            {
                if (payload.Length < index + 2) continue;
                packetId = (ushort)((payload[index] << 8) | payload[index + 1]);
                index += 2;
            }

            var message = Encoding.UTF8.GetString(payload, index, payload.Length - index);
            await onMessage(messageTopic, message);
            // QoS1 需要回复 PUBACK（0x40）并回显报文标识符，否则 Broker 会重发该消息。
            if (qos == 1)
            {
                await SendPacketAsync(stream, 0x40, new[] { (byte)(packetId >> 8), (byte)packetId }, cancellationToken);
            }
        }
    }

    /// <summary>
    /// 组装 QoS0 PUBLISH 报文的变长部分：前 2 字节为大端序主题名 UTF-8 字节长度，随后是主题名与 UTF-8 载荷，
    /// 不包含 QoS>0 才需要的报文标识符。网络传输前由 SendPacketAsync 补齐固定头与剩余长度字段。
    /// </summary>
    private static byte[] BuildPublishBody(string topic, string payload)
    {
        var topicBytes = Encoding.UTF8.GetBytes(topic);
        var payloadBytes = Encoding.UTF8.GetBytes(payload);
        var body = new byte[2 + topicBytes.Length + payloadBytes.Length];
        body[0] = (byte)(topicBytes.Length >> 8);
        body[1] = (byte)topicBytes.Length;
        Buffer.BlockCopy(topicBytes, 0, body, 2, topicBytes.Length);
        Buffer.BlockCopy(payloadBytes, 0, body, 2 + topicBytes.Length, payloadBytes.Length);
        return body;
    }

    /// <summary>
    /// 构造并发送 MQTT 3.1.1 CONNECT 报文：协议名 MQTT、协议级别 4（3.1.1）、Clean Session 置位，
    /// 心跳周期 60 秒；按配置可选附带用户名与密码标志位，ClientId 为空时自动生成带随机后缀的临时客户端标识。
    /// 固定头为 0x10，实际连接结果由随后的 ReadConnAckAsync 校验。
    /// </summary>
    private static async Task SendConnectAsync(NetworkStream stream, MqttSettings settings, CancellationToken cancellationToken)
    {
        var body = new List<byte>();
        // 协议名长度 4 + "MQTT" + 协议级别 0x04（MQTT 3.1.1）。
        body.AddRange(new byte[] { 0x00, 0x04, (byte)'M', (byte)'Q', (byte)'T', (byte)'T', 0x04 });
        var hasUsername = !string.IsNullOrEmpty(settings.Username);
        var hasPassword = !string.IsNullOrEmpty(settings.Password);
        // 连接标志：Clean Session=1（0x02），用户名存在置 0x80，密码存在置 0x40。
        var flags = (byte)(0x02 | (hasUsername ? 0x80 : 0) | (hasPassword ? 0x40 : 0));
        body.Add(flags);
        // Keep Alive 为大端 60 秒（0x003C），用于 Broker 检测死连接。
        body.Add(0x00);
        body.Add(0x3C);
        // 客户端标识为空时生成临时唯一值，避免多实例共用配置的默认 ClientId 相互踢下线。
        var clientId = string.IsNullOrWhiteSpace(settings.ClientId) ? "lunarxanadu_" + Guid.NewGuid().ToString("N")[..8] : settings.ClientId;
        AddString(body, clientId);
        if (hasUsername) AddString(body, settings.Username);
        if (hasPassword) AddString(body, settings.Password);
        await SendPacketAsync(stream, 0x10, body.ToArray(), cancellationToken);
    }

    /// <summary>
    /// 按 MQTT UTF-8 字符串编码规则向缓冲区写入字段：先写入 2 字节大端序无符号长度，再写入 UTF-8 字节内容；
    /// 用于 CONNECT 报文中的 ClientId、用户名和密码字段。
    /// </summary>
    private static void AddString(List<byte> buffer, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        buffer.Add((byte)(bytes.Length >> 8));
        buffer.Add((byte)bytes.Length);
        buffer.AddRange(bytes);
    }

    /// <summary>
    /// 读取 CONNECT 的响应报文并校验：报文类型必须为 2（CONNACK）且负载至少 2 字节，
    /// 第二字节为连接返回码，0 表示连接已接受，非 0 时抛出包含返回码的 IO 异常由调用方记录并重试。
    /// </summary>
    private static async Task ReadConnAckAsync(NetworkStream stream, CancellationToken cancellationToken)
    {
        var (header, payload) = await ReadPacketAsync(stream, cancellationToken);
        if ((header >> 4) != 2 || payload.Length < 2) throw new IOException("MQTT CONNACK 无效");
        if (payload[1] != 0) throw new IOException($"MQTT 连接被拒绝，返回码 {payload[1]}");
    }

    /// <summary>
    /// 按 MQTT 报文格式发送单个控制报文：拼接 1 字节固定头、可变长度“剩余长度”编码与负载。
    /// 剩余长度采用 7 位一组的变长编码，最高位表示后续是否还有长度字节，最多 4 字节；写入并刷新网络流确保立即发出。
    /// </summary>
    private static async Task SendPacketAsync(NetworkStream stream, byte header, byte[] body, CancellationToken cancellationToken)
    {
        var lengthBytes = new List<byte>();
        var remaining = body.Length;
        do
        {
            var encoded = (byte)(remaining % 128);
            remaining /= 128;
            if (remaining > 0) encoded |= 0x80;
            lengthBytes.Add(encoded);
        } while (remaining > 0);

        var packet = new byte[1 + lengthBytes.Count + body.Length];
        packet[0] = header;
        for (var i = 0; i < lengthBytes.Count; i++) packet[1 + i] = lengthBytes[i];
        Buffer.BlockCopy(body, 0, packet, 1 + lengthBytes.Count, body.Length);
        await stream.WriteAsync(packet, cancellationToken);
        await stream.FlushAsync(cancellationToken);
    }

    /// <summary>
    /// 从网络流读取一个完整 MQTT 控制报文并返回固定头字节与负载：先读取 1 字节固定头，
    /// 再按最多 4 字节的变长编码解析剩余长度，校验上限为 1 MiB 以防止恶意或损坏的长度字段导致超大内存分配，
    /// 最后精确读取指定长度负载。连接断开或长度超限时抛出 IO 异常。
    /// </summary>
    private static async Task<(byte Header, byte[] Payload)> ReadPacketAsync(NetworkStream stream, CancellationToken cancellationToken)
    {
        var first = new byte[1];
        await ReadExactAsync(stream, first, cancellationToken);
        var header = first[0];
        var multiplier = 1;
        var remaining = 0;
        for (var i = 0; i < 4; i++)
        {
            var one = new byte[1];
            await ReadExactAsync(stream, one, cancellationToken);
            remaining += (one[0] & 0x7F) * multiplier;
            if ((one[0] & 0x80) == 0) break;
            multiplier *= 128;
        }

        // 限制单个报文大小防止异常长度导致内存膨胀；当前业务发布/订阅消息远小于 1 MiB。
        if (remaining > 1024 * 1024) throw new IOException("MQTT 报文过大");
        var payload = new byte[remaining];
        if (remaining > 0) await ReadExactAsync(stream, payload, cancellationToken);
        return (header, payload);
    }

    /// <summary>
    /// 从网络流循环读取直到填满目标缓冲区：单次 ReadAsync 可能只返回部分字节，因此累加 offset 直至达到 buffer 长度；
    /// 若流返回 0 表示对端已关闭连接，抛出“MQTT 连接已关闭”IO 异常终止当前读取。
    /// </summary>
    private static async Task ReadExactAsync(NetworkStream stream, byte[] buffer, CancellationToken cancellationToken)
    {
        var offset = 0;
        while (offset < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(offset, buffer.Length - offset), cancellationToken);
            if (read <= 0) throw new IOException("MQTT 连接已关闭");
            offset += read;
        }
    }
}
