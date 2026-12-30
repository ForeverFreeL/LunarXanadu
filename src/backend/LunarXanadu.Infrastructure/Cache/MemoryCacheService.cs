// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Infrastructure/Cache/MemoryCacheService.cs（基础设施：数据库、缓存、迁移、安全实现）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.Collections.Concurrent;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Infrastructure.Cache;

/// <summary>进程内缓存实现，适用于单实例部署与开发测试。</summary>
public sealed class MemoryCacheService : ICacheService
{
    private readonly ConcurrentDictionary<string, CacheEntry> _store = new(StringComparer.Ordinal);
    private readonly CacheSettings _settings;

    /// <summary>
    /// 构造函数：初始化 MemoryCacheService 实例及其依赖
    /// </summary>
    public MemoryCacheService(CacheSettings settings)
    {
        _settings = settings;
    }

    /// <summary>
    /// 获取（MemoryCacheService.GetAsync）
    /// </summary>
    public Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        var fullKey = BuildKey(key);
        if (!_store.TryGetValue(fullKey, out var entry))
        {
            return Task.FromResult(default(T?));
        }

        if (entry.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            _store.TryRemove(fullKey, out _);
            return Task.FromResult(default(T?));
        }

        return Task.FromResult(entry.Value is T typed ? typed : default);
    }

    /// <summary>
    /// 设置（MemoryCacheService.SetAsync）
    /// </summary>
    public Task SetAsync<T>(string key, T value, TimeSpan? expiry = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        var ttl = expiry ?? TimeSpan.FromSeconds(Math.Max(1, _settings.DefaultExpirationSeconds));
        if (ttl <= TimeSpan.Zero)
        {
            _store.TryRemove(BuildKey(key), out _);
            return Task.CompletedTask;
        }

        _store[BuildKey(key)] = new CacheEntry(value, DateTimeOffset.UtcNow.Add(ttl));
        return Task.CompletedTask;
    }

    /// <summary>
    /// 移除（MemoryCacheService.RemoveAsync）
    /// </summary>
    public Task<bool> RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return Task.FromResult(_store.TryRemove(BuildKey(key), out _));
    }

    /// <summary>
    /// 移除按 Prefix（MemoryCacheService.RemoveByPrefixAsync）
    /// </summary>
    public Task RemoveByPrefixAsync(string prefix, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prefix);
        var fullPrefix = BuildKey(prefix);
        foreach (var key in _store.Keys.Where(x => x.StartsWith(fullPrefix, StringComparison.Ordinal)).ToList())
        {
            _store.TryRemove(key, out _);
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// 处理 ExistsAsync 相关业务逻辑（MemoryCacheService.ExistsAsync）
    /// </summary>
    public Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        var fullKey = BuildKey(key);
        if (!_store.TryGetValue(fullKey, out var entry))
        {
            return Task.FromResult(false);
        }

        if (entry.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            _store.TryRemove(fullKey, out _);
            return Task.FromResult(false);
        }

        return Task.FromResult(true);
    }

    /// <summary>
    /// 构建密钥（MemoryCacheService.BuildKey）
    /// </summary>
    private string BuildKey(string key) => $"{_settings.InstanceName}{key}";

    /// <summary>
    /// CacheEntry：记录类型（src/backend/LunarXanadu.Infrastructure/Cache/MemoryCacheService.cs）
    /// </summary>
    private sealed record CacheEntry(object? Value, DateTimeOffset ExpiresAt);
}
