// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Infrastructure/Cache/RedisCacheService.cs（基础设施：数据库、缓存、迁移、安全实现）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.Text.Json;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Infrastructure.Cache;

/// <summary>Redis 缓存实现，通过 Cache:Provider=Redis 启用。</summary>
public sealed class RedisCacheService : ICacheService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly IConnectionMultiplexer _connection;
    private readonly CacheSettings _settings;
    private readonly ILogger<RedisCacheService> _logger;

    /// <summary>
    /// 构造函数：初始化 RedisCacheService 实例及其依赖
    /// </summary>
    public RedisCacheService(
        IConnectionMultiplexer connection,
        CacheSettings settings,
        ILogger<RedisCacheService> logger)
    {
        _connection = connection;
        _settings = settings;
        _logger = logger;
    }

    /// <summary>
    /// 获取（RedisCacheService.GetAsync）
    /// </summary>
    public async Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        var value = await _connection.GetDatabase().StringGetAsync(BuildKey(key));
        if (!value.HasValue)
        {
            return default;
        }

        try
        {
            return JsonSerializer.Deserialize<T>(value.ToString(), JsonOptions);
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "Redis 缓存反序列化失败，Key={Key}", key);
            return default;
        }
    }

    /// <summary>
    /// 设置（RedisCacheService.SetAsync）
    /// </summary>
    public Task SetAsync<T>(string key, T value, TimeSpan? expiry = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        var ttl = expiry ?? TimeSpan.FromSeconds(Math.Max(1, _settings.DefaultExpirationSeconds));
        var payload = JsonSerializer.Serialize(value, JsonOptions);
        var database = _connection.GetDatabase();
        if (ttl <= TimeSpan.Zero)
        {
            return database.StringSetAsync(BuildKey(key), payload);
        }

        return database.StringSetAsync(BuildKey(key), payload, ttl);
    }

    /// <summary>
    /// 移除（RedisCacheService.RemoveAsync）
    /// </summary>
    public Task<bool> RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return _connection.GetDatabase().KeyDeleteAsync(BuildKey(key));
    }

    /// <summary>
    /// 移除按 Prefix（RedisCacheService.RemoveByPrefixAsync）
    /// </summary>
    public async Task RemoveByPrefixAsync(string prefix, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prefix);
        var pattern = $"{BuildKey(prefix)}*";
        var database = _connection.GetDatabase();
        foreach (var server in _connection.GetServers())
        {
            if (!server.IsConnected)
            {
                continue;
            }

            foreach (var redisKey in server.Keys(pattern: pattern))
            {
                await database.KeyDeleteAsync(redisKey);
            }
        }
    }

    /// <summary>
    /// 处理 ExistsAsync 相关业务逻辑（RedisCacheService.ExistsAsync）
    /// </summary>
    public Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return _connection.GetDatabase().KeyExistsAsync(BuildKey(key));
    }

    /// <summary>
    /// 构建密钥（RedisCacheService.BuildKey）
    /// </summary>
    private string BuildKey(string key) => $"{_settings.InstanceName}{key}";
}
