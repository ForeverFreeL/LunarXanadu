// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/BackgroundServices/MqttConsumerHostedService.cs
// 主要职责：MQTT 消息消费宿主服务。根据 Mqtt 配置开关决定是否连接 Broker 并订阅指定主题，
//           将收到的每条消息解析出事件名后作为领域事件写入 sys_domain_event 表，供后续审计或分发；
//           Log 模式、未启用或未配置主题时仅定时休眠，连接异常时 5 秒后自动重连。
// ------------------------------------------------------------
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Api.BackgroundServices;

/// <summary>
/// MQTT 订阅消费后台服务：仅在 <see cref="MqttSettings.Enabled"/> 为 true、
/// <see cref="MqttSettings.Mode"/> 为 Real 且配置了订阅主题时才真正连接 Broker。
/// 通过 <see cref="MqttWireClient.SubscribeAsync"/> 订阅主题，消息回调中解析可选的事件名并将
/// “topic=主题;原始报文” 截断至 4000 字符后持久化为 <see cref="SysDomainEvent"/> 记录；
/// Log 模式或配置未就绪时保持休眠轮询，连接中断或异常时按 5 秒间隔自动重试。
/// </summary>
public class MqttConsumerHostedService : BackgroundService
{
    /// <summary>作用域工厂：消息回调中需要按条创建独立作用域解析 Scoped 的 SqlSugar 客户端。</summary>
    private readonly IServiceScopeFactory _scopeFactory;
    /// <summary>MQTT 连接配置：包含启用开关、运行模式（Real/Log）、Broker 地址、认证信息与订阅主题。</summary>
    private readonly MqttSettings _settings;
    /// <summary>日志记录器：记录订阅连接异常与重连告警。</summary>
    private readonly ILogger<MqttConsumerHostedService> _logger;
    /// <summary>分表配置：写入领域事件时用于决定 SysDomainEvent 的物理分表路由。</summary>
    private readonly ShardingSettings _shardingSettings;

    /// <summary>
    /// 注入作用域工厂、MQTT 配置、日志记录器与分表配置，供订阅循环与消息回调持久化使用。
    /// </summary>
    /// <param name="scopeFactory">为每条消息创建独立依赖注入作用域。</param>
    /// <param name="settings">MQTT 启用开关、模式、Broker 与主题配置。</param>
    /// <param name="logger">记录连接异常与重连日志。</param>
    /// <param name="shardingSettings">领域事件分表路由配置。</param>
    public MqttConsumerHostedService(IServiceScopeFactory scopeFactory, MqttSettings settings, ILogger<MqttConsumerHostedService> logger, ShardingSettings shardingSettings)
    {
        _scopeFactory = scopeFactory;
        _settings = settings;
        _logger = logger;
        _shardingSettings = shardingSettings;
    }

    /// <summary>
    /// MQTT 消费主循环：配置未启用、非 Real 模式或未配置订阅主题时每 5 秒检查一次配置并休眠；
    /// 配置就绪后建立订阅并持续阻塞在 <see cref="MqttWireClient.SubscribeAsync"/> 上，
    /// 每条消息回调解析事件名并写入领域事件表。订阅断开或抛出异常时记录告警并延时 5 秒重连；
    /// 宿主停止时响应取消令牌退出循环。
    /// </summary>
    /// <param name="stoppingToken">宿主停止信号，用于取消订阅阻塞、延时与停止循环。</param>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // 让出启动线程，避免 MQTT 连接过程阻塞应用启动。
        await Task.Yield();
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // 通过配置开关与模式双重判断是否真正连接 Broker；Log 模式仅用于演练/记录而不建立外部连接。
                if (!_settings.Enabled || !string.Equals(_settings.Mode, "Real", StringComparison.OrdinalIgnoreCase)
                    || string.IsNullOrWhiteSpace(_settings.SubscribeTopic))
                {
                    await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                    continue;
                }

                await MqttWireClient.SubscribeAsync(_settings, _settings.SubscribeTopic, async (topic, payload) =>
                {
                    // 默认事件名用于非 JSON 或未携带 eventName 字段的原始消息。
                    string eventName = "MqttConsumed";
                    try
                    {
                        // 尝试从 JSON 报文顶层提取 eventName，便于按业务事件类型检索；
                        // 解析失败时不影响消息入库，仍使用默认事件名保留原文。
                        using var doc = JsonDocument.Parse(payload);
                        if (doc.RootElement.ValueKind == JsonValueKind.Object
                            && doc.RootElement.TryGetProperty("eventName", out var nameEl)
                            && nameEl.ValueKind == JsonValueKind.String)
                        {
                            eventName = nameEl.GetString() ?? eventName;
                        }
                    }
                    catch (JsonException)
                    {
                        // 非 JSON 消息保留原始内容。
                    }

                    // 回调运行在 MQTT 客户端线程上，按条创建作用域获取 Scoped 数据库客户端，避免跨线程共享连接。
                    using var scope = _scopeFactory.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<ISqlSugarClient>();
                    // 事件负载统一拼接主题前缀并在 4000 字符处截断，防止超长报文撑爆事件表字段。
                    await DomainEventSharding.InsertAsync(db, _shardingSettings, new SysDomainEvent
                    {
                        EventName = eventName,
                        Payload = $"topic={topic};{payload}".Length > 4000 ? $"topic={topic};{payload}"[..4000] : $"topic={topic};{payload}",
                        Status = 1,
                        OccurredAt = DateTime.Now,
                        CreateBy = "mqtt",
                        CreateTime = DateTime.Now
                    });
                }, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // 仅宿主停止时触发的中止直接退出；其他取消继续走异常重试分支。
                break;
            }
            catch (Exception ex)
            {
                // 网络抖动或 Broker 不可用时记录告警，等待 5 秒后进行下一轮重连尝试。
                _logger.LogWarning(ex, "MQTT 订阅连接异常，5 秒后重试");
                try { await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken); } catch { break; }
            }
        }
    }
}
