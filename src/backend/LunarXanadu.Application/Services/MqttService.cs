// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/MqttService.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.Net.Sockets;
using System.Text;
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

/// <summary>
/// MqttService：应用服务/处理器（src/backend/LunarXanadu.Application/Services/MqttService.cs）
/// </summary>
public class MqttService
{
    private readonly ISqlSugarClient _db;
    private readonly MqttSettings _settings;
    private readonly ShardingSettings _shardingSettings;

    /// <summary>
    /// 构造函数：初始化 MqttService 实例及其依赖
    /// </summary>
    public MqttService(ISqlSugarClient db, MqttSettings settings, ShardingSettings shardingSettings)
    {
        _db = db;
        _settings = settings;
        _shardingSettings = shardingSettings;
    }

    /// <summary>
    /// 获取状态（MqttService.GetStatus）
    /// </summary>
    public MqttStatusDto GetStatus() => new()
    {
        Enabled = _settings.Enabled,
        Mode = string.Equals(_settings.Mode, "Real", StringComparison.OrdinalIgnoreCase) ? "Real" : "Log",
        Host = _settings.Host,
        Port = _settings.Port,
        PublishTopic = _settings.PublishTopic,
        SubscribeTopic = _settings.SubscribeTopic,
        Configured = !string.IsNullOrWhiteSpace(_settings.Host) && _settings.Port > 0
    };

    /// <summary>
    /// 发布（MqttService.PublishAsync）
    /// </summary>
    public async Task<MqttPublishResultDto> PublishAsync(MqttPublishRequest request, string account)
    {
        if (!_settings.Enabled) throw new BusinessException("MQTT 未启用");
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
                throw new BusinessException($"MQTT 发布失败：{ex.Message}");
            }
        }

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

/// <summary>最小 MQTT 3.1.1 客户端（TCP CONNECT / PUBLISH QoS0 / SUBSCRIBE / PUBACK）。</summary>
public static class MqttWireClient
{
    /// <summary>
    /// 发布（MqttWireClient.PublishAsync）
    /// </summary>
    public static async Task PublishAsync(MqttSettings settings, string topic, string payload, CancellationToken cancellationToken = default)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(settings.Host, settings.Port, cancellationToken);
        using var stream = client.GetStream();
        await SendConnectAsync(stream, settings, cancellationToken);
        await ReadConnAckAsync(stream, cancellationToken);
        var body = BuildPublishBody(topic, payload);
        await SendPacketAsync(stream, 0x30, body, cancellationToken);
        await SendPacketAsync(stream, 0xE0, [], cancellationToken);
    }

    /// <summary>
    /// 订阅（MqttWireClient.SubscribeAsync）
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
        await SendPacketAsync(stream, 0x82, subBody.ToArray(), cancellationToken);
        while (true)
        {
            var (header, _) = await ReadPacketAsync(stream, cancellationToken);
            if ((header >> 4) == 9) break;
        }

        while (!cancellationToken.IsCancellationRequested)
        {
            var (header, payload) = await ReadPacketAsync(stream, cancellationToken);
            var type = header >> 4;
            if (type == 12)
            {
                await SendPacketAsync(stream, 0xD0, [], cancellationToken);
                continue;
            }

            if (type != 3 || payload.Length < 2) continue;
            var qos = (header >> 1) & 0x03;
            var topicLength = (payload[0] << 8) | payload[1];
            if (payload.Length < 2 + topicLength) continue;
            var messageTopic = Encoding.UTF8.GetString(payload, 2, topicLength);
            var index = 2 + topicLength;
            ushort packetId = 0;
            if (qos > 0)
            {
                if (payload.Length < index + 2) continue;
                packetId = (ushort)((payload[index] << 8) | payload[index + 1]);
                index += 2;
            }

            var message = Encoding.UTF8.GetString(payload, index, payload.Length - index);
            await onMessage(messageTopic, message);
            if (qos == 1)
            {
                await SendPacketAsync(stream, 0x40, new[] { (byte)(packetId >> 8), (byte)packetId }, cancellationToken);
            }
        }
    }

    /// <summary>
    /// 构建发布 Body（MqttWireClient.BuildPublishBody）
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
    /// 发送 Connect（MqttWireClient.SendConnectAsync）
    /// </summary>
    private static async Task SendConnectAsync(NetworkStream stream, MqttSettings settings, CancellationToken cancellationToken)
    {
        var body = new List<byte>();
        body.AddRange(new byte[] { 0x00, 0x04, (byte)'M', (byte)'Q', (byte)'T', (byte)'T', 0x04 });
        var hasUsername = !string.IsNullOrEmpty(settings.Username);
        var hasPassword = !string.IsNullOrEmpty(settings.Password);
        var flags = (byte)(0x02 | (hasUsername ? 0x80 : 0) | (hasPassword ? 0x40 : 0));
        body.Add(flags);
        body.Add(0x00);
        body.Add(0x3C);
        var clientId = string.IsNullOrWhiteSpace(settings.ClientId) ? "lunarxanadu_" + Guid.NewGuid().ToString("N")[..8] : settings.ClientId;
        AddString(body, clientId);
        if (hasUsername) AddString(body, settings.Username);
        if (hasPassword) AddString(body, settings.Password);
        await SendPacketAsync(stream, 0x10, body.ToArray(), cancellationToken);
    }

    /// <summary>
    /// 新增 String（MqttWireClient.AddString）
    /// </summary>
    private static void AddString(List<byte> buffer, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        buffer.Add((byte)(bytes.Length >> 8));
        buffer.Add((byte)bytes.Length);
        buffer.AddRange(bytes);
    }

    /// <summary>
    /// 读取 Conn Ack（MqttWireClient.ReadConnAckAsync）
    /// </summary>
    private static async Task ReadConnAckAsync(NetworkStream stream, CancellationToken cancellationToken)
    {
        var (header, payload) = await ReadPacketAsync(stream, cancellationToken);
        if ((header >> 4) != 2 || payload.Length < 2) throw new IOException("MQTT CONNACK 无效");
        if (payload[1] != 0) throw new IOException($"MQTT 连接被拒绝，返回码 {payload[1]}");
    }

    /// <summary>
    /// 发送 Packet（MqttWireClient.SendPacketAsync）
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

        if (remaining > 1024 * 1024) throw new IOException("MQTT 报文过大");
        var payload = new byte[remaining];
        if (remaining > 0) await ReadExactAsync(stream, payload, cancellationToken);
        return (header, payload);
    }

    /// <summary>
    /// 读取 Exact（MqttWireClient.ReadExactAsync）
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
