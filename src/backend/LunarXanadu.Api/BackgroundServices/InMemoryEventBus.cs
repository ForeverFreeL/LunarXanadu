using System.Text.Json;
using SqlSugar;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Api.BackgroundServices;

/// <summary>进程内事件总线：持久化事件记录并分发到已注册的事件处理器。</summary>
public class InMemoryEventBus : IEventBus
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<InMemoryEventBus> _logger;
    private readonly LunarXanadu.Application.Services.RabbitMqEventPublisher _rabbitMq;
    private readonly ShardingSettings _shardingSettings;

    public InMemoryEventBus(
        IServiceScopeFactory scopeFactory,
        ILogger<InMemoryEventBus> logger,
        LunarXanadu.Application.Services.RabbitMqEventPublisher rabbitMq,
        ShardingSettings shardingSettings)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _rabbitMq = rabbitMq;
        _shardingSettings = shardingSettings;
    }

    public async Task PublishAsync<TEvent>(TEvent @event, CancellationToken cancellationToken = default)
    {
        if (@event is null)
        {
            return;
        }

        var eventName = typeof(TEvent).Name;
        var occurredAt = DateTime.Now;
        var payload = Truncate(JsonSerializer.Serialize(@event, JsonOptions), 4000);
        long eventId = 0;
        string? dispatchError = null;

        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ISqlSugarClient>();
            var record = new SysDomainEvent
            {
                EventName = eventName,
                Payload = payload,
                Status = 1,
                OccurredAt = occurredAt,
                CreateBy = "system",
                CreateTime = occurredAt
            };
            eventId = await DomainEventSharding.InsertAsync(db, _shardingSettings, record);

            var handlers = scope.ServiceProvider.GetServices<IEventHandler<TEvent>>().ToList();
            foreach (var handler in handlers)
            {
                try
                {
                    await handler.HandleAsync(@event, cancellationToken);
                }
                catch (Exception ex)
                {
                    dispatchError = Truncate(ex.Message, 1000);
                    _logger.LogError(ex, "事件处理器执行失败 Event={EventName} Handler={Handler}", eventName, handler.GetType().Name);
                }
            }

            if (dispatchError is not null)
            {
                await DomainEventSharding.MarkFailedAsync(db, _shardingSettings, record, dispatchError);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "发布领域事件失败 Event={EventName}", eventName);
        }

        await _rabbitMq.PublishAsync(eventName, payload);
    }

    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        return value.Length <= maxLength ? value : value[..maxLength];
    }
}
