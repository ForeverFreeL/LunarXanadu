// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/BackgroundServices/InMemoryEventBus.cs
// 主要职责：进程内领域事件总线实现。发布事件时先将事件序列化并落库到领域事件表，
//           再在同一作用域内按事件类型解析并逐个调用 IEventHandler<TEvent> 处理器；
//           处理器失败会标记事件记录为失败并记录日志，最后将事件转发给 RabbitMQ 发布器供外部消费。
// ------------------------------------------------------------
using System.Text.Json;
using SqlSugar;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Api.BackgroundServices;

/// <summary>
/// 基于进程内 DI 的领域事件总线：负责事件记录的持久化、同步分发给当前进程内注册的所有
/// <see cref="IEventHandler{TEvent}"/> 实现，以及通过 <see cref="RabbitMqEventPublisher"/> 向消息队列外发。
/// 单个处理器抛出的异常不会中断其他处理器与消息外发，而是把首个错误信息回写到事件记录用于排查。
/// </summary>
public class InMemoryEventBus : IEventBus
{
    /// <summary>事件序列化采用 Web 默认命名规则（camelCase、忽略循环引用等），与前后端及 JSON 字段约定保持一致。</summary>
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    /// <summary>作用域工厂：事件处理器与 SqlSugar 客户端均为 Scoped，需要为每次发布创建独立作用域。</summary>
    private readonly IServiceScopeFactory _scopeFactory;
    /// <summary>日志记录器：记录处理器执行失败、事件发布失败等异常。</summary>
    private readonly ILogger<InMemoryEventBus> _logger;
    /// <summary>RabbitMQ 事件发布器：将已持久化的事件负载转发到外部消息队列，供跨进程消费者订阅。</summary>
    private readonly LunarXanadu.Application.Services.RabbitMqEventPublisher _rabbitMq;
    /// <summary>分表配置：控制领域事件记录写入时的分表路由。</summary>
    private readonly ShardingSettings _shardingSettings;

    /// <summary>
    /// 注入作用域工厂、日志记录器、RabbitMQ 发布器与分表配置，供事件持久化和分发流程使用。
    /// </summary>
    /// <param name="scopeFactory">用于创建事件处理器与数据库客户端所在的作用域。</param>
    /// <param name="logger">记录事件分发与持久化异常的日志器。</param>
    /// <param name="rabbitMq">把事件外发到 RabbitMQ 的发布器。</param>
    /// <param name="shardingSettings">领域事件分表配置。</param>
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

    /// <summary>
    /// 发布一个领域事件：事件为空时直接忽略；否则把事件序列化为 JSON（截断至 4000 字符）并写入
    /// <see cref="SysDomainEvent"/> 表，随后解析所有匹配 <typeparamref name="TEvent"/> 的处理器依次执行。
    /// 任一处理器异常都会记录错误并把事件状态标记为失败，但不影响其余处理器；持久化阶段的异常仅记录日志。
    /// 无论进程内处理结果如何，最后都会尝试通过 RabbitMQ 外发事件。
    /// </summary>
    /// <typeparam name="TEvent">领域事件类型，其类型名作为事件名称。</typeparam>
    /// <param name="event">待发布的领域事件实例。</param>
    /// <param name="cancellationToken">传递给事件处理器的取消令牌。</param>
    public async Task PublishAsync<TEvent>(TEvent @event, CancellationToken cancellationToken = default)
    {
        if (@event is null)
        {
            return;
        }

        // 以事件类型名作为事件标识，并记录发生时间与截断后的事件负载用于落库审计。
        var eventName = typeof(TEvent).Name;
        var occurredAt = DateTime.Now;
        var payload = Truncate(JsonSerializer.Serialize(@event, JsonOptions), 4000);
        long eventId = 0;
        string? dispatchError = null;

        try
        {
            // 每次发布使用独立作用域，确保处理器与数据库连接随事件结束释放。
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
                    // 捕获单个处理器异常并继续分发其余处理器，同时保留首个错误信息用于回写事件状态。
                    dispatchError = Truncate(ex.Message, 1000);
                    _logger.LogError(ex, "事件处理器执行失败 Event={EventName} Handler={Handler}", eventName, handler.GetType().Name);
                }
            }

            // 只要存在处理器失败，就把事件标记为失败并记录错误摘要，便于后续补偿或排查。
            if (dispatchError is not null)
            {
                await DomainEventSharding.MarkFailedAsync(db, _shardingSettings, record, dispatchError);
            }
        }
        catch (Exception ex)
        {
            // 持久化或作用域解析失败不能再向上抛出，避免影响调用方主业务流程。
            _logger.LogError(ex, "发布领域事件失败 Event={EventName}", eventName);
        }

        await _rabbitMq.PublishAsync(eventName, payload);
    }

    /// <summary>
    /// 将字符串按最大长度截断，防止超长事件负载或错误信息超出数据库字段长度限制；
    /// 空值直接原样返回，未超长时不产生拷贝。
    /// </summary>
    /// <param name="value">待截断的字符串。</param>
    /// <param name="maxLength">允许保留的最大字符数。</param>
    /// <returns>截断后的字符串或原始空值。</returns>
    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        return value.Length <= maxLength ? value : value[..maxLength];
    }
}
