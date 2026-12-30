// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Infrastructure/Cache/RedisCacheService.cs
// 主要职责：提供基于 StackExchange.Redis 的分布式缓存实现，通过 Cache:Provider=Redis 启用；
//           负责缓存键的实例前缀隔离、JSON 序列化/反序列化、TTL 写入、按前缀跨节点失效以及反序列化失败降级。
// ------------------------------------------------------------
using System.Text.Json;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Infrastructure.Cache;

/// <summary>
/// Redis 分布式缓存服务：通过注入的 IConnectionMultiplexer 复用连接，将缓存值按 Web JSON 约定序列化后存入 Redis。
/// 所有键均拼接 CacheSettings.InstanceName 前缀以实现多应用共用 Redis 时的命名空间隔离；
/// 读取到损坏或类型不匹配的 JSON 时记录警告并降级为未命中，避免缓存异常中断业务流程。
/// </summary>
public sealed class RedisCacheService : ICacheService
{
    // JSON 序列化选项：采用 Web 默认约定（属性名小驼峰、反序列化大小写不敏感），与 ASP.NET Core API 的 JSON 行为保持一致。
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    // Redis 连接多路复用器：由 DI 以单例方式提供，所有读写命令通过 GetDatabase() 复用底层连接。
    private readonly IConnectionMultiplexer _connection;
    // 缓存配置：提供 InstanceName（键前缀）与 DefaultExpirationSeconds（默认 TTL 秒数）。
    private readonly CacheSettings _settings;
    // 日志器：仅在缓存值反序列化失败等降级场景记录警告，便于排查脏缓存与类型变更问题。
    private readonly ILogger<RedisCacheService> _logger;

    /// <summary>
    /// 注入 Redis 连接、缓存配置与日志器构造服务。构造阶段不主动连接或探测 Redis，
    /// 实际连接由 IConnectionMultiplexer 单例在首次命令时建立并由 StackExchange.Redis 自动重连。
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
    /// 按键读取 Redis 缓存并反序列化为泛型 T。键为空白时抛出 ArgumentException；
    /// 键不存在返回 default(T?)；值不是合法 JSON 或目标类型不匹配时记录警告日志并降级返回 default(T?)，不向上抛出异常。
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
            // 缓存数据损坏或类型不匹配时降级为未命中，避免反序列化异常扩散到业务层。
            _logger.LogWarning(ex, "Redis 缓存反序列化失败，Key={Key}", key);
            return default;
        }
    }

    /// <summary>
    /// 将值序列化为 JSON 并写入 Redis。expiry 为 null 时使用 CacheSettings.DefaultExpirationSeconds（至少 1 秒）；
    /// ttl 小于等于零时按永久键写入（不带过期时间），需由调用方主动删除或依赖 Redis 淘汰策略。
    /// 键为空白时抛出 ArgumentException；JSON 序列化失败会向上抛出异常。
    /// </summary>
    public Task SetAsync<T>(string key, T value, TimeSpan? expiry = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        var ttl = expiry ?? TimeSpan.FromSeconds(Math.Max(1, _settings.DefaultExpirationSeconds));
        var payload = JsonSerializer.Serialize(value, JsonOptions);
        var database = _connection.GetDatabase();
        if (ttl <= TimeSpan.Zero)
        {
            // 未指定有效 TTL 时按永久键写入，与 Redis SET 不带过期时间的语义保持一致。
            return database.StringSetAsync(BuildKey(key), payload);
        }

        return database.StringSetAsync(BuildKey(key), payload, ttl);
    }

    /// <summary>
    /// 按键删除 Redis 键，返回 Redis 是否实际删除了至少一个键。键为空白时抛出 ArgumentException。
    /// </summary>
    public Task<bool> RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return _connection.GetDatabase().KeyDeleteAsync(BuildKey(key));
    }

    /// <summary>
    /// 删除所有以指定前缀开头的 Redis 键（前缀会自动拼接 InstanceName）。
    /// 遍历所有已连接的服务器节点按模式枚举匹配键并逐个删除，跳过未连接节点；
    /// 多节点/集群部署时各分片都会被扫描。前缀为空白时抛出 ArgumentException。
    /// </summary>
    public async Task RemoveByPrefixAsync(string prefix, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prefix);
        var pattern = $"{BuildKey(prefix)}*";
        var database = _connection.GetDatabase();
        // 多节点/集群部署下需遍历每台已连接实例的键空间；pattern 已包含实例前缀，避免误删其他应用缓存。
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
    /// 判断指定键在 Redis 中是否存在，不检查值能否反序列化。
    /// 键为空白时抛出 ArgumentException。
    /// </summary>
    public Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return _connection.GetDatabase().KeyExistsAsync(BuildKey(key));
    }

    /// <summary>
    /// 使用 CacheSettings.InstanceName 作为统一前缀拼接业务键，
    /// 使多个应用实例共用同一 Redis 时缓存命名空间互不干扰。
    /// </summary>
    private string BuildKey(string key) => $"{_settings.InstanceName}{key}";
}
