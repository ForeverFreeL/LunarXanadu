// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/BackgroundServices/RabbitMqConsumerHostedService.cs
// 主要职责：RabbitMQ 消费端宿主服务。周期读取集成配置中启用的 mq 配置，动态建立连接、声明交换机与队列、
//           绑定并以手动确认模式消费消息；每条消息提取可选事件名后持久化到领域事件表并 ACK，
//           处理失败则 NACK 重新入队；配置未启用时休眠轮询，连接异常时 5 秒后重连。
// ------------------------------------------------------------
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using SqlSugar;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Api.BackgroundServices;

/// <summary>
/// RabbitMQ 消费后台服务：通过 <see cref="IntegrationConfigService"/> 动态读取键为 "mq" 的启用集成配置，
/// 据此构建 <see cref="ConnectionFactory"/> 并声明持久化的 Topic 交换机与队列、以队列名作为路由键完成绑定。
/// 消费者采用手动 ACK，消息成功写入 <see cref="SysDomainEvent"/> 后确认，异常时 NACK 并重新入队；
/// 配置缺失或停用时保持 5 秒休眠轮询，连接断开或异常时记录告警并 5 秒后重试。
/// </summary>
public class RabbitMqConsumerHostedService : BackgroundService
{
    /// <summary>作用域工厂：每轮读取集成配置以及每条消息回调中都需要创建独立作用域获取 Scoped 服务与数据库客户端。</summary>
    private readonly IServiceScopeFactory _scopeFactory;
    /// <summary>日志记录器：记录消费者启动、消息消费失败与连接异常重连信息。</summary>
    private readonly ILogger<RabbitMqConsumerHostedService> _logger;
    /// <summary>分表配置：写入领域事件记录时决定 SysDomainEvent 的物理分表路由。</summary>
    private readonly ShardingSettings _shardingSettings;

    /// <summary>
    /// 注入作用域工厂、日志记录器与分表配置，供动态读取 MQ 配置、消费回调持久化消息使用。
    /// </summary>
    /// <param name="scopeFactory">用于创建读取配置与落库所需的作用域。</param>
    /// <param name="logger">记录消费者生命周期与异常日志。</param>
    /// <param name="shardingSettings">领域事件分表配置。</param>
    public RabbitMqConsumerHostedService(IServiceScopeFactory scopeFactory, ILogger<RabbitMqConsumerHostedService> logger, ShardingSettings shardingSettings)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _shardingSettings = shardingSettings;
    }

    /// <summary>
    /// RabbitMQ 消费主循环：每轮先读取启用的 mq 集成配置，未启用则等待 5 秒后重试；
    /// 启用后解析连接参数、建立连接与信道、声明并绑定持久化队列、设置单条预取并启动手动确认消费者。
    /// 消费回调将消息解析出事件名后写入领域事件表，成功 ACK、失败 NACK 重入队。
    /// 连接保持期间每 2 秒检查一次连接与停止信号；连接关闭或抛出异常时记录告警并延时 5 秒重连。
    /// </summary>
    /// <param name="stoppingToken">宿主停止信号，用于取消延时、等待与跳出循环。</param>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // 让出启动线程，避免配置读取和网络连接阻塞应用宿主启动。
        await Task.Yield();
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // 每轮读取一次数据库中的 mq 集成配置，支持运行期启用/停用或修改连接参数后自动生效。
                using var scope = _scopeFactory.CreateScope();
                var configService = scope.ServiceProvider.GetRequiredService<IntegrationConfigService>();
                var dto = await configService.GetActiveAsync("mq");
                if (dto is null || dto.Status != 1)
                {
                    await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                    continue;
                }

                var json = IntegrationJson.Parse(dto.ConfigJson);
                var factory = new ConnectionFactory
                {
                    HostName = IntegrationJson.GetString(json, "host") ?? "localhost",
                    Port = IntegrationJson.GetInt(json, "port", 5672),
                    UserName = IntegrationJson.GetString(json, "userName") ?? "guest",
                    Password = IntegrationJson.GetString(json, "password") ?? "guest",
                    VirtualHost = IntegrationJson.GetString(json, "virtualHost") ?? "/"
                };
                var exchange = IntegrationJson.GetString(json, "exchange") ?? "lunarxanadu.events";
                var queue = IntegrationJson.GetString(json, "queue") ?? "lunarxanadu.events";

                // 连接与信道均为非线程安全且持有网络资源，使用 using 确保退出循环或异常时释放。
                using var connection = factory.CreateConnection();
                using var channel = connection.CreateModel();
                // 交换机与队列均声明为持久化，避免 Broker 重启后丢失拓扑；以队列名作为路由键绑定到 Topic 交换机。
                channel.ExchangeDeclare(exchange, ExchangeType.Topic, durable: true, autoDelete: false);
                channel.QueueDeclare(queue, durable: true, exclusive: false, autoDelete: false);
                channel.QueueBind(queue, exchange, queue);
                // 每次仅预取一条消息，保证顺序处理并降低未确认消息积压风险。
                channel.BasicQos(0, 1, false);

                var consumer = new EventingBasicConsumer(channel);
                consumer.Received += (_, ea) =>
                {
                    try
                    {
                        var raw = Encoding.UTF8.GetString(ea.Body.ToArray());
                        string eventName = "RabbitMqConsumed";
                        try
                        {
                            // 优先使用消息 JSON 顶层的 eventName 字段作为事件名，解析失败则回退默认名称。
                            using var doc = JsonDocument.Parse(raw);
                            if (doc.RootElement.TryGetProperty("eventName", out var nameEl) && nameEl.ValueKind == JsonValueKind.String)
                            {
                                eventName = nameEl.GetString() ?? eventName;
                            }
                        }
                        catch { }

                        // RabbitMQ 客户端回调为同步模型，这里为每条消息创建作用域并同步等待落库完成后再 ACK。
                        using var msgScope = _scopeFactory.CreateScope();
                        var db = msgScope.ServiceProvider.GetRequiredService<ISqlSugarClient>();
                        DomainEventSharding.InsertAsync(db, _shardingSettings, new SysDomainEvent
                        {
                            EventName = eventName,
                            Payload = raw.Length > 4000 ? raw[..4000] : raw,
                            Status = 1,
                            OccurredAt = DateTime.Now,
                            CreateBy = "rabbitmq",
                            CreateTime = DateTime.Now
                        }).GetAwaiter().GetResult();
                        // 落库成功后才手动确认，确保至少一次投递语义。
                        channel.BasicAck(ea.DeliveryTag, false);
                    }
                    catch (Exception ex)
                    {
                        // 落库或确认失败时记录告警并 NACK 要求重新入队，避免消息静默丢失。
                        _logger.LogWarning(ex, "消费 RabbitMQ 消息失败");
                        try { channel.BasicNack(ea.DeliveryTag, false, true); } catch { }
                    }
                };

                channel.BasicConsume(queue, autoAck: false, consumer);
                _logger.LogInformation("RabbitMQ 消费者已启动 Queue={Queue}", queue);
                // 保持连接存活期间持续心跳等待，定期轮询连接状态以便断线后退出重新建连。
                while (!stoppingToken.IsCancellationRequested && connection.IsOpen)
                {
                    await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // 仅宿主停止导致的中止直接退出；其他取消按异常进入重连流程。
                break;
            }
            catch (Exception ex)
            {
                // 配置解析、网络连接或消费中断等异常记录告警，5 秒后由外层循环重新尝试。
                _logger.LogWarning(ex, "RabbitMQ 消费连接异常，5 秒后重试");
                try { await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken); } catch { break; }
            }
        }
    }
}
