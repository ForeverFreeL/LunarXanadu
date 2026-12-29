using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Core.Abstractions;

public interface ICacheService
{
    Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default);
    Task SetAsync<T>(string key, T value, TimeSpan? expiry = null, CancellationToken cancellationToken = default);
    Task<bool> RemoveAsync(string key, CancellationToken cancellationToken = default);
    Task RemoveByPrefixAsync(string prefix, CancellationToken cancellationToken = default);
    Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default);
}

public sealed class RemoteRequestResult<T>
{
    public bool Success { get; set; }
    public int StatusCode { get; set; }
    public T? Data { get; set; }
    public string? Error { get; set; }
}

public interface IHttpClientService
{
    Task<RemoteRequestResult<T>> GetAsync<T>(string relativePath, CancellationToken cancellationToken = default);
    Task<RemoteRequestResult<T>> PostJsonAsync<T>(string relativePath, object? body = null, CancellationToken cancellationToken = default);
    Task<RemoteRequestResult<T>> PutJsonAsync<T>(string relativePath, object? body = null, CancellationToken cancellationToken = default);
    Task<RemoteRequestResult<T>> DeleteAsync<T>(string relativePath, CancellationToken cancellationToken = default);
}

public interface ISnowflakeIdGenerator
{
    long NextId();
}

public interface IObjectMapper
{
    TDestination Map<TDestination>(object source);
    TDestination Map<TSource, TDestination>(TSource source);
    List<TDestination> MapList<TSource, TDestination>(IEnumerable<TSource> source);
}

/// <summary>实时通知推送抽象：业务层只负责触发事件，具体传输由 API 层 SignalR 实现。</summary>
public interface IRealtimeNotifier
{
    Task NotifyNoticePublishedAsync(NoticePublishedEvent payload);
    Task NotifyMessageCreatedAsync(long receiverId, MessageCreatedEvent payload);
    Task ForceLogoutAsync(string sessionId, string? reason = null);
}

/// <summary>后台任务队列抽象，持久化状态由服务层维护。</summary>
public interface IBackgroundTaskQueue
{
    ValueTask EnqueueAsync(long taskId, CancellationToken cancellationToken = default);
    ValueTask<long> DequeueAsync(CancellationToken cancellationToken);
}

/// <summary>后台任务处理器抽象。</summary>
public interface ITaskHandler
{
    string Name { get; }
    string Description { get; }
    Task<string?> ExecuteAsync(string? payload, CancellationToken cancellationToken = default);
}

/// <summary>进程内领域事件总线。</summary>
public interface IEventBus
{
    Task PublishAsync<TEvent>(TEvent @event, CancellationToken cancellationToken = default);
}

public interface IEventHandler<in TEvent>
{
    Task HandleAsync(TEvent @event, CancellationToken cancellationToken = default);
}

public interface IFileStorageProvider
{
    string Name { get; }
    Task SaveAsync(string storagePath, Stream stream, string contentType, long length, CancellationToken cancellationToken = default);
    Task<Stream> OpenReadAsync(string storagePath, CancellationToken cancellationToken = default);
    Task DeleteAsync(string storagePath, CancellationToken cancellationToken = default);
}
