// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Infrastructure/Cache/MemoryCacheService.cs
// 主要职责：提供基于 ConcurrentDictionary 的进程内缓存实现，作为单实例部署与开发测试环境下的 ICacheService 默认实现；
//           负责缓存键的实例前缀隔离、绝对过期时间（TTL）判定、读取时的惰性过期清理以及按前缀批量失效。
// ------------------------------------------------------------
using System.Collections.Concurrent;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Infrastructure.Cache;

/// <summary>
/// 进程内内存缓存服务：使用线程安全的 ConcurrentDictionary 保存缓存值与绝对过期时间。
/// 适用于单实例部署和开发测试；多实例部署时应切换为 RedisCacheService，避免各节点缓存不一致。
/// 所有业务键都会拼接 CacheSettings.InstanceName 前缀，实现实例级命名空间隔离并避免不同模块键冲突。
/// </summary>
public sealed class MemoryCacheService : ICacheService
{
    // 缓存主体：键为拼接 InstanceName 前缀后的完整键，值为包含原始对象与绝对 UTC 过期时间的缓存条目。
    // 使用 Ordinal 比较保证键区分大小写，同时避免区域性比较带来的性能开销。
    private readonly ConcurrentDictionary<string, CacheEntry> _store = new(StringComparer.Ordinal);
    // 缓存配置：提供 InstanceName（键前缀）与 DefaultExpirationSeconds（未显式指定 TTL 时的默认过期秒数）。
    private readonly CacheSettings _settings;

    /// <summary>
    /// 使用缓存配置构造内存缓存服务。仅保存配置引用，不执行后台过期扫描；
    /// 过期条目在读取或判断存在性时按需清理，写入同名键时也会直接覆盖旧值。
    /// </summary>
    public MemoryCacheService(CacheSettings settings)
    {
        _settings = settings;
    }

    /// <summary>
    /// 按键读取缓存并返回泛型值。键为空或仅空白时抛出 ArgumentException；
    /// 键不存在、条目已过期或存储值不是请求的 T 类型时返回 default(T?)。
    /// 命中过期条目时会顺带将其从字典中移除（惰性清理），不依赖定时器。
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
            // 惰性过期：读取时发现已过期立即清理，避免内存中残留不可达的过期条目。
            _store.TryRemove(fullKey, out _);
            return Task.FromResult(default(T?));
        }

        return Task.FromResult(entry.Value is T typed ? typed : default);
    }

    /// <summary>
    /// 写入或覆盖指定键的缓存值。expiry 为 null 时使用 CacheSettings.DefaultExpirationSeconds
    /// （至少 1 秒）；过期时间小于等于零时不会写入，而是立即删除同名键，避免产生已过期或永不过期的脏数据。
    /// </summary>
    public Task SetAsync<T>(string key, T value, TimeSpan? expiry = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        var ttl = expiry ?? TimeSpan.FromSeconds(Math.Max(1, _settings.DefaultExpirationSeconds));
        if (ttl <= TimeSpan.Zero)
        {
            // 非正数 TTL 视为立即失效：直接删除已有键，而不是写入一个过期时间早于当前时间的条目。
            _store.TryRemove(BuildKey(key), out _);
            return Task.CompletedTask;
        }

        _store[BuildKey(key)] = new CacheEntry(value, DateTimeOffset.UtcNow.Add(ttl));
        return Task.CompletedTask;
    }

    /// <summary>
    /// 按键删除缓存，返回字典中是否确实存在并移除了对应条目。
    /// 注意：无论条目是否已过期，只要尚未被清理，删除时都会返回 true。键为空白时抛出 ArgumentException。
    /// </summary>
    public Task<bool> RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return Task.FromResult(_store.TryRemove(BuildKey(key), out _));
    }

    /// <summary>
    /// 删除所有以指定前缀开头的缓存键（前缀会自动拼接 InstanceName）。
    /// 删除前先将匹配键物化为快照列表，再逐个移除，避免遍历 ConcurrentDictionary 键集合期间修改导致并发问题。
    /// 前缀为空白时抛出 ArgumentException。
    /// </summary>
    public Task RemoveByPrefixAsync(string prefix, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prefix);
        var fullPrefix = BuildKey(prefix);
        // 先物化键快照再删除，避免在并发写入场景下遍历期间集合发生变化。
        foreach (var key in _store.Keys.Where(x => x.StartsWith(fullPrefix, StringComparison.Ordinal)).ToList())
        {
            _store.TryRemove(key, out _);
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// 判断指定键是否存在且未过期。未命中或发现条目已过期时返回 false；
    /// 发现过期条目时会顺带将其从字典移除。键为空白时抛出 ArgumentException。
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
    /// 使用 CacheSettings.InstanceName 作为统一前缀拼接业务键，
    /// 使同一进程内不同缓存实例或不同业务模块的键互不干扰。
    /// </summary>
    private string BuildKey(string key) => $"{_settings.InstanceName}{key}";

    /// <summary>
    /// 缓存条目记录：Value 保存调用方写入的原始值，ExpiresAt 保存绝对 UTC 过期时间，
    /// 读写与存在性判断均通过 ExpiresAt 与当前 UTC 时间比较来判定是否仍然有效。
    /// </summary>
    private sealed record CacheEntry(object? Value, DateTimeOffset ExpiresAt);
}
