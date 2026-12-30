// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/BackgroundServices/RabbitMqConsumerHostedService.cs（Web API 控制器、中间件、过滤器与后台服务）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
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

/// <summary>RabbitMQ 消费端：配置启用时消费队列并将消息记录到领域事件表；未启用时保持休眠。</summary>
public class RabbitMqConsumerHostedService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<RabbitMqConsumerHostedService> _logger;
    private readonly ShardingSettings _shardingSettings;

    /// <summary>
    /// 构造函数：初始化 RabbitMqConsumerHostedService 实例及其依赖
    /// </summary>
    public RabbitMqConsumerHostedService(IServiceScopeFactory scopeFactory, ILogger<RabbitMqConsumerHostedService> logger, ShardingSettings shardingSettings)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _shardingSettings = shardingSettings;
    }

    /// <summary>
    /// 执行（RabbitMqConsumerHostedService.ExecuteAsync）
    /// </summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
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

                using var connection = factory.CreateConnection();
                using var channel = connection.CreateModel();
                channel.ExchangeDeclare(exchange, ExchangeType.Topic, durable: true, autoDelete: false);
                channel.QueueDeclare(queue, durable: true, exclusive: false, autoDelete: false);
                channel.QueueBind(queue, exchange, queue);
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
                            using var doc = JsonDocument.Parse(raw);
                            if (doc.RootElement.TryGetProperty("eventName", out var nameEl) && nameEl.ValueKind == JsonValueKind.String)
                            {
                                eventName = nameEl.GetString() ?? eventName;
                            }
                        }
                        catch { }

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
                        channel.BasicAck(ea.DeliveryTag, false);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "消费 RabbitMQ 消息失败");
                        try { channel.BasicNack(ea.DeliveryTag, false, true); } catch { }
                    }
                };

                channel.BasicConsume(queue, autoAck: false, consumer);
                _logger.LogInformation("RabbitMQ 消费者已启动 Queue={Queue}", queue);
                while (!stoppingToken.IsCancellationRequested && connection.IsOpen)
                {
                    await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "RabbitMQ 消费连接异常，5 秒后重试");
                try { await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken); } catch { break; }
            }
        }
    }
}
