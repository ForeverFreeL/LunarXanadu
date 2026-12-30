// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/BackgroundServices/MqttConsumerHostedService.cs（Web API 控制器、中间件、过滤器与后台服务）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Api.BackgroundServices;

/// <summary>MQTT 订阅消费：Real 模式连接 Broker 订阅主题并写入领域事件表；Log 模式保持休眠。</summary>
public class MqttConsumerHostedService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly MqttSettings _settings;
    private readonly ILogger<MqttConsumerHostedService> _logger;
    private readonly ShardingSettings _shardingSettings;

    /// <summary>
    /// 构造函数：初始化 MqttConsumerHostedService 实例及其依赖
    /// </summary>
    public MqttConsumerHostedService(IServiceScopeFactory scopeFactory, MqttSettings settings, ILogger<MqttConsumerHostedService> logger, ShardingSettings shardingSettings)
    {
        _scopeFactory = scopeFactory;
        _settings = settings;
        _logger = logger;
        _shardingSettings = shardingSettings;
    }

    /// <summary>
    /// 执行（MqttConsumerHostedService.ExecuteAsync）
    /// </summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!_settings.Enabled || !string.Equals(_settings.Mode, "Real", StringComparison.OrdinalIgnoreCase)
                    || string.IsNullOrWhiteSpace(_settings.SubscribeTopic))
                {
                    await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                    continue;
                }

                await MqttWireClient.SubscribeAsync(_settings, _settings.SubscribeTopic, async (topic, payload) =>
                {
                    string eventName = "MqttConsumed";
                    try
                    {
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

                    using var scope = _scopeFactory.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<ISqlSugarClient>();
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
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "MQTT 订阅连接异常，5 秒后重试");
                try { await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken); } catch { break; }
            }
        }
    }
}
