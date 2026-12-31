// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Infrastructure/Cache/TenantAwareCacheService.cs
// 主要职责：租户感知缓存服务：实现 ICacheService，根据 TenantContext 自动隔离缓存键前缀；
//           默认租户/共享模式使用平台全局缓存（Memory 或 Redis），配置了独立 Redis 的租户
//           使用其加密连接串创建独立 Redis 连接并缓存访问结果，配置变更可通过 InvalidateTenant 立即失效。
// ------------------------------------------------------------
using System.Collections.Concurrent;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SqlSugar;
using StackExchange.Redis;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Entities;
using LunarXanadu.Infrastructure.Data;
using CacheService = LunarXanadu.Core.Abstractions.ICacheService;

namespace LunarXanadu.Infrastructure.Cache;

/// <summary>
/// 租户感知缓存包装器：所有租户 ID 大于 1 的缓存键统一加 tenant:{租户ID}: 前缀，
/// 防止多个租户共享同一 Redis/Memory 时发生键冲突；dedicated 模式租户使用独立 Redis 连接。
/// </summary>
public sealed class TenantAwareCacheService : CacheService, IDisposable
{
    // 租户 Redis 配置短缓存（5 秒）：避免每次缓存操作都查询主库，同时保证配置保存后很快生效；支持静态主动失效。
    private static readonly ConcurrentDictionary<long, (DateTime ExpiresAt, string? Encrypted, string? Plain)> TenantConfigCache = new();
    // 租户独立 Redis 连接缓存：租户 ID -> (连接串, 多路复用器, 对应缓存服务)，连接串变化时重建。
    private readonly ConcurrentDictionary<long, (string Config, IConnectionMultiplexer Multiplexer, CacheService Cache)> _dedicatedCaches = new();
    private readonly CacheService _defaultCache;
    private readonly CacheSettings _settings;
    private readonly IConfiguration _configuration;
    private readonly IWebHostEnvironment _environment;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<TenantAwareCacheService> _logger;

    /// <summary>
    /// 构造租户感知缓存：按 Cache:Provider 初始化平台默认缓存（Memory 或全局 Redis），
    /// 并保存配置、环境与日志依赖用于解析租户独立 Redis。
    /// </summary>
    public TenantAwareCacheService(
        IServiceProvider serviceProvider,
        CacheSettings settings,
        IConfiguration configuration,
        IWebHostEnvironment environment,
        ILoggerFactory loggerFactory)
    {
        _settings = settings;
        _configuration = configuration;
        _environment = environment;
        _loggerFactory = loggerFactory;
        _logger = loggerFactory.CreateLogger<TenantAwareCacheService>();
        if (string.Equals(settings.Provider, "Redis", StringComparison.OrdinalIgnoreCase))
        {
            var connection = serviceProvider.GetRequiredService<IConnectionMultiplexer>();
            _defaultCache = new RedisCacheService(connection, settings, loggerFactory.CreateLogger<RedisCacheService>());
        }
        else
        {
            _defaultCache = new MemoryCacheService(settings);
        }
    }

    /// <summary>
    /// 主动失效指定租户的 Redis 配置缓存，配置保存或关闭后由控制器调用使下一次缓存操作立即重新读取配置。
    /// </summary>
    /// <param name="tenantId">租户主键。</param>
    public static void InvalidateTenant(long tenantId)
    {
        TenantConfigCache.TryRemove(tenantId, out _);
    }

    /// <summary>
    /// 构造当前租户隔离后的业务键：租户 ID 大于 1 时加 tenant:{id}: 前缀，默认租户保持原键兼容。
    /// </summary>
    private string ScopedKey(string key)
    {
        var tenantId = TenantContext.CurrentTenantId;
        return tenantId > 1 ? $"tenant:{tenantId}:{key}" : key;
    }

    /// <summary>
    /// 解析当前租户应使用的缓存实例：默认/共享模式返回平台默认缓存；dedicated 模式解密连接串并创建/复用独立 Redis。
    /// </summary>
    private async Task<CacheService> ResolveCacheAsync()
    {
        var tenantId = TenantContext.CurrentTenantId;
        if (tenantId <= 1) return _defaultCache;
        var now = DateTime.UtcNow;
        if (!TenantConfigCache.TryGetValue(tenantId, out var cached) || cached.ExpiresAt <= now)
        {
            try
            {
                var dbType = SqlSugarSetup.ResolveDbType(_configuration);
                var connectionString = SqlSugarSetup.ResolveMainConnectionString(_configuration, dbType, _environment);
                using var main = new SqlSugarClient(new ConnectionConfig
                {
                    ConnectionString = connectionString,
                    DbType = dbType,
                    IsAutoCloseConnection = true,
                    InitKeyType = InitKeyType.Attribute
                });
                var row = await main.Queryable<SysTenant>()
                    .Where(x => x.Id == tenantId && !x.IsDeleted)
                    .Select(x => new { x.RedisMode, x.RedisConnection })
                    .FirstAsync();
                if (row is null || !string.Equals(row.RedisMode, "dedicated", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(row.RedisConnection))
                {
                    cached = (now.AddSeconds(5), null, null);
                }
                else
                {
                    var plain = TenantSecretProtector.Unprotect(_configuration, row.RedisConnection);
                    cached = (now.AddSeconds(5), row.RedisConnection, plain);
                }
                TenantConfigCache[tenantId] = cached;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "解析租户 Redis 配置失败，回退平台共享缓存 TenantId={TenantId}", tenantId);
                return _defaultCache;
            }
        }

        if (string.IsNullOrWhiteSpace(cached.Plain)) return _defaultCache;
        try
        {
            if (_dedicatedCaches.TryGetValue(tenantId, out var existing) && existing.Config == cached.Plain)
            {
                return existing.Cache;
            }
            if (existing.Multiplexer is not null)
            {
                try { existing.Multiplexer.Dispose(); } catch { }
            }
            var options = ConfigurationOptions.Parse(cached.Plain);
            options.AbortOnConnectFail = false;
            options.ConnectTimeout = Math.Min(options.ConnectTimeout <= 0 ? 3000 : options.ConnectTimeout, 5000);
            var multiplexer = ConnectionMultiplexer.Connect(options);
            var cache = new RedisCacheService(multiplexer, _settings, _loggerFactory.CreateLogger<RedisCacheService>());
            _dedicatedCaches[tenantId] = (cached.Plain, multiplexer, cache);
            return cache;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "连接租户独立 Redis 失败，回退平台共享缓存 TenantId={TenantId}", tenantId);
            return _defaultCache;
        }
    }

    /// <summary>读取当前租户隔离键的缓存值。</summary>
    public async Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
    {
        var cache = await ResolveCacheAsync();
        return await cache.GetAsync<T>(ScopedKey(key), cancellationToken);
    }

    /// <summary>写入当前租户隔离键的缓存值。</summary>
    public async Task SetAsync<T>(string key, T value, TimeSpan? expiry = null, CancellationToken cancellationToken = default)
    {
        var cache = await ResolveCacheAsync();
        await cache.SetAsync(ScopedKey(key), value, expiry, cancellationToken);
    }

    /// <summary>删除当前租户隔离键的缓存值。</summary>
    public async Task<bool> RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        var cache = await ResolveCacheAsync();
        return await cache.RemoveAsync(ScopedKey(key), cancellationToken);
    }

    /// <summary>按当前租户前缀批量清除缓存。</summary>
    public async Task RemoveByPrefixAsync(string prefix, CancellationToken cancellationToken = default)
    {
        var cache = await ResolveCacheAsync();
        await cache.RemoveByPrefixAsync(ScopedKey(prefix), cancellationToken);
    }

    /// <summary>判断当前租户隔离键是否存在。</summary>
    public async Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default)
    {
        var cache = await ResolveCacheAsync();
        return await cache.ExistsAsync(ScopedKey(key), cancellationToken);
    }

    /// <summary>释放租户独立 Redis 连接资源。</summary>
    public void Dispose()
    {
        foreach (var entry in _dedicatedCaches.Values)
        {
            try { entry.Multiplexer.Dispose(); } catch { }
        }
        _dedicatedCaches.Clear();
    }
}
