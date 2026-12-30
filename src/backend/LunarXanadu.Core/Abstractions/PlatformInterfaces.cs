// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Abstractions/PlatformInterfaces.cs（核心领域模型、DTO、通用配置与抽象接口）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Core.Abstractions;

/// <summary>
/// ICacheService：接口定义（src/backend/LunarXanadu.Core/Abstractions/PlatformInterfaces.cs）
/// </summary>
public interface ICacheService
{
    /// <summary>
    /// 获取（ICacheService.GetAsync）
    /// </summary>
    Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default);
    /// <summary>
    /// 设置（ICacheService.SetAsync）
    /// </summary>
    Task SetAsync<T>(string key, T value, TimeSpan? expiry = null, CancellationToken cancellationToken = default);
    /// <summary>
    /// 移除（ICacheService.RemoveAsync）
    /// </summary>
    Task<bool> RemoveAsync(string key, CancellationToken cancellationToken = default);
    /// <summary>
    /// 移除按 Prefix（ICacheService.RemoveByPrefixAsync）
    /// </summary>
    Task RemoveByPrefixAsync(string prefix, CancellationToken cancellationToken = default);
    /// <summary>
    /// ExistsAsync（ICacheService.ExistsAsync）
    /// </summary>
    Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default);
}

/// <summary>
/// RemoteRequestResult：数据传输对象（src/backend/LunarXanadu.Core/Abstractions/PlatformInterfaces.cs）
/// </summary>
public sealed class RemoteRequestResult<T>
{
    /// <summary>
    /// Success 属性：成功
    /// </summary>
    public bool Success { get; set; }
    /// <summary>
    /// StatusCode 属性：状态编码
    /// </summary>
    public int StatusCode { get; set; }
    /// <summary>
    /// Data 属性：数据
    /// </summary>
    public T? Data { get; set; }
    /// <summary>
    /// Error 属性：错误
    /// </summary>
    public string? Error { get; set; }
}

/// <summary>
/// IHttpClientService：接口定义（src/backend/LunarXanadu.Core/Abstractions/PlatformInterfaces.cs）
/// </summary>
public interface IHttpClientService
{
    /// <summary>
    /// 获取（IHttpClientService.GetAsync）
    /// </summary>
    Task<RemoteRequestResult<T>> GetAsync<T>(string relativePath, CancellationToken cancellationToken = default);
    /// <summary>
    /// PostJsonAsync（IHttpClientService.PostJsonAsync）
    /// </summary>
    Task<RemoteRequestResult<T>> PostJsonAsync<T>(string relativePath, object? body = null, CancellationToken cancellationToken = default);
    /// <summary>
    /// PutJsonAsync（IHttpClientService.PutJsonAsync）
    /// </summary>
    Task<RemoteRequestResult<T>> PutJsonAsync<T>(string relativePath, object? body = null, CancellationToken cancellationToken = default);
    /// <summary>
    /// 删除（IHttpClientService.DeleteAsync）
    /// </summary>
    Task<RemoteRequestResult<T>> DeleteAsync<T>(string relativePath, CancellationToken cancellationToken = default);
}

/// <summary>
/// ISnowflakeIdGenerator：接口定义（src/backend/LunarXanadu.Core/Abstractions/PlatformInterfaces.cs）
/// </summary>
public interface ISnowflakeIdGenerator
{
    /// <summary>
    /// Next 编号（ISnowflakeIdGenerator.NextId）
    /// </summary>
    long NextId();
}

/// <summary>
/// IObjectMapper：接口定义（src/backend/LunarXanadu.Core/Abstractions/PlatformInterfaces.cs）
/// </summary>
public interface IObjectMapper
{
    /// <summary>
    /// 映射（IObjectMapper.Map）
    /// </summary>
    TDestination Map<TDestination>(object source);
    /// <summary>
    /// 映射（IObjectMapper.Map）
    /// </summary>
    TDestination Map<TSource, TDestination>(TSource source);
    /// <summary>
    /// 映射列表（IObjectMapper.MapList）
    /// </summary>
    List<TDestination> MapList<TSource, TDestination>(IEnumerable<TSource> source);
}

/// <summary>实时通知推送抽象：业务层只负责触发事件，具体传输由 API 层 SignalR 实现。</summary>
public interface IRealtimeNotifier
{
    /// <summary>
    /// 通知公告 Published（IRealtimeNotifier.NotifyNoticePublishedAsync）
    /// </summary>
    Task NotifyNoticePublishedAsync(NoticePublishedEvent payload);
    /// <summary>
    /// 通知消息 Created（IRealtimeNotifier.NotifyMessageCreatedAsync）
    /// </summary>
    Task NotifyMessageCreatedAsync(long receiverId, MessageCreatedEvent payload);
    /// <summary>
    /// Force 退出登录（IRealtimeNotifier.ForceLogoutAsync）
    /// </summary>
    Task ForceLogoutAsync(string sessionId, string? reason = null);
}

/// <summary>后台任务队列抽象，持久化状态由服务层维护。</summary>
public interface IBackgroundTaskQueue
{
    /// <summary>
    /// EnqueueAsync（IBackgroundTaskQueue.EnqueueAsync）
    /// </summary>
    ValueTask EnqueueAsync(long taskId, CancellationToken cancellationToken = default);
    /// <summary>
    /// DequeueAsync（IBackgroundTaskQueue.DequeueAsync）
    /// </summary>
    ValueTask<long> DequeueAsync(CancellationToken cancellationToken);
}

/// <summary>后台任务处理器抽象。</summary>
public interface ITaskHandler
{
    /// <summary>
    /// 名称（ITaskHandler.Name）
    /// </summary>
    string Name { get; }
    /// <summary>
    /// 描述（ITaskHandler.Description）
    /// </summary>
    string Description { get; }
    /// <summary>
    /// 执行（ITaskHandler.ExecuteAsync）
    /// </summary>
    Task<string?> ExecuteAsync(string? payload, CancellationToken cancellationToken = default);
}

/// <summary>进程内领域事件总线。</summary>
public interface IEventBus
{
    /// <summary>
    /// 发布（IEventBus.PublishAsync）
    /// </summary>
    Task PublishAsync<TEvent>(TEvent @event, CancellationToken cancellationToken = default);
}

/// <summary>
/// IEventHandler：接口定义（src/backend/LunarXanadu.Core/Abstractions/PlatformInterfaces.cs）
/// </summary>
public interface IEventHandler<in TEvent>
{
    /// <summary>
    /// 处理（IEventHandler.HandleAsync）
    /// </summary>
    Task HandleAsync(TEvent @event, CancellationToken cancellationToken = default);
}

/// <summary>
/// IFileStorageProvider：接口定义（src/backend/LunarXanadu.Core/Abstractions/PlatformInterfaces.cs）
/// </summary>
public interface IFileStorageProvider
{
    /// <summary>
    /// 名称（IFileStorageProvider.Name）
    /// </summary>
    string Name { get; }
    /// <summary>
    /// 保存（IFileStorageProvider.SaveAsync）
    /// </summary>
    Task SaveAsync(string storagePath, Stream stream, string contentType, long length, CancellationToken cancellationToken = default);
    /// <summary>
    /// 打开读取（IFileStorageProvider.OpenReadAsync）
    /// </summary>
    Task<Stream> OpenReadAsync(string storagePath, CancellationToken cancellationToken = default);
    /// <summary>
    /// 删除（IFileStorageProvider.DeleteAsync）
    /// </summary>
    Task DeleteAsync(string storagePath, CancellationToken cancellationToken = default);
}
