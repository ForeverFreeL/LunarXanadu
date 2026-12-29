using System.Collections.Concurrent;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Infrastructure.Cache;

/// <summary>进程内缓存实现，适用于单实例部署与开发测试。</summary>
public sealed class MemoryCacheService : ICacheService
{
    private readonly ConcurrentDictionary<string, CacheEntry> _store = new(StringComparer.Ordinal);
    private readonly CacheSettings _settings;

    public MemoryCacheService(CacheSettings settings)
    {
        _settings = settings;
    }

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

    public Task<bool> RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return Task.FromResult(_store.TryRemove(BuildKey(key), out _));
    }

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

    private string BuildKey(string key) => $"{_settings.InstanceName}{key}";

    private sealed record CacheEntry(object? Value, DateTimeOffset ExpiresAt);
}
