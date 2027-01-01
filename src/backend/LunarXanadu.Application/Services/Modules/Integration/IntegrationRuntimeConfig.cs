// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Modules/Integration/IntegrationRuntimeConfig.cs
// 主要职责：集成运行期动态配置支持。IntegrationJson 提供对集成配置 JSON 的容错解析与
//           大小写不敏感的类型化字段读取；DynamicFileStorageProvider 根据数据库中激活的
//           storage 集成配置在本地存储与 MinIO 存储实现之间动态切换并缓存提供方实例。
// ------------------------------------------------------------
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Application.Services.Modules.Integration;

/// <summary>
/// 集成配置 JSON 读取工具：对数据库中以字符串保存的集成 ConfigJson 提供容错解析，
/// 并支持大小写不敏感地读取字符串、布尔和 32 位整数字段，类型不匹配或缺失时返回调用方给定默认值。
/// 供 RabbitMQ、Elasticsearch 与动态文件存储等适配器共享配置解析逻辑。
/// </summary>
public static class IntegrationJson
{
    /// <summary>
    /// 将可空 JSON 文本解析为脱离文档生命周期的 <see cref="JsonElement"/> 快照：
    /// 空串或纯空白返回 null；使用 using 释放原 JsonDocument 后返回 RootElement.Clone()，
    /// 非法 JSON 等解析异常统一吞掉并返回 null，让调用方回退到默认配置而非中断运行。
    /// </summary>
    public static JsonElement? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            // Clone 使元素在 JsonDocument 被 using 释放后仍可安全访问。
            return doc.RootElement.Clone();
        }
        catch
        {
            // 集成配置 JSON 可能被人工改坏，解析失败按“无配置”处理并交由调用方回退默认值。
            return null;
        }
    }

    /// <summary>
    /// 以大小写不敏感方式读取 JSON 对象中指定名称的字符串字段；
    /// 根元素为空、字段不存在或字段值不是 JSON 字符串（如数字/布尔）时返回 null，便于调用方用空合并回退默认值。
    /// </summary>
    public static string? GetString(JsonElement? el, string name)
    {
        if (el is null) return null;
        foreach (var p in el.Value.EnumerateObject())
            if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.String)
                return p.Value.GetString();
        return null;
    }

    /// <summary>
    /// 以大小写不敏感方式读取 JSON 对象中指定名称的布尔字段；仅接受 true/false 字面量，
    /// 字段缺失、值类型不符或根元素为空时返回 <paramref name="fallback"/> 默认值。
    /// </summary>
    public static bool GetBool(JsonElement? el, string name, bool fallback)
    {
        if (el is null) return fallback;
        foreach (var p in el.Value.EnumerateObject())
            if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind is JsonValueKind.True or JsonValueKind.False)
                return p.Value.GetBoolean();
        return fallback;
    }

    /// <summary>
    /// 以大小写不敏感方式读取 JSON 对象中指定名称的 32 位整数字段；
    /// 仅接受能成功转换为 int 的 JSON 数字，字段缺失、浮点/字符串或溢出时返回 <paramref name="fallback"/> 默认值。
    /// </summary>
    public static int GetInt(JsonElement? el, string name, int fallback)
    {
        if (el is null) return fallback;
        foreach (var p in el.Value.EnumerateObject())
            if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.Number && p.Value.TryGetInt32(out var v))
                return v;
        return fallback;
    }
}

/// <summary>
/// 动态文件存储提供方：实现 <see cref="IFileStorageProvider"/>，在每次保存、读取、删除前
/// 读取数据库 <c>storage</c> 分类当前激活的集成配置，按 provider（local 或其他值视为 minio）
/// 在 <see cref="LocalStorageProvider"/> 与 <see cref="MinioStorageProvider"/> 之间选择实际实现。
/// 使用 ConfigJson 与 Provider 拼接的签名缓存当前提供方实例，仅当配置变化时重建并记录切换日志；
/// 未配置激活项时回退到本地 FileStorageSettings 的本地存储。
/// </summary>
public class DynamicFileStorageProvider : IFileStorageProvider
{
    /// <summary>本地 appsettings 兜底存储配置：未启用动态配置或动态 JSON 缺少字段时提供根路径、大小限制、扩展名及 MinIO 默认值。</summary>
    private readonly FileStorageSettings _fallback;
    /// <summary>集成配置服务：查询 storage 分类最新启用的配置记录以决定实际存储提供方与连接参数。</summary>
    private readonly IntegrationConfigService _configService;
    /// <summary>日志记录器：提供方切换时输出 Information 日志，便于确认运行期存储切换结果。</summary>
    private readonly ILogger<DynamicFileStorageProvider> _logger;
    /// <summary>当前已解析并缓存的存储提供方实例（LocalStorageProvider 或 MinioStorageProvider）。</summary>
    private IFileStorageProvider? _current;
    /// <summary>当前缓存对应的配置签名（ConfigJson + "|" + Provider），用于判断是否需要切换提供方。</summary>
    private string _signature = string.Empty;

    /// <summary>
    /// 注入本地兜底存储配置、集成配置服务和日志记录器；构造时不立即解析提供方，首次文件操作时才按激活配置初始化。
    /// </summary>
    public DynamicFileStorageProvider(FileStorageSettings fallback, IntegrationConfigService configService, ILogger<DynamicFileStorageProvider> logger)
    {
        _fallback = fallback;
        _configService = configService;
        _logger = logger;
    }

    /// <summary>
    /// 返回当前提供方名称；若尚未解析过任何提供方，则默认报告 local，保证依赖方在首次文件操作前读取名称也有确定值。
    /// </summary>
    public string Name => _current?.Name ?? "local";

    /// <summary>
    /// 保存文件到当前生效的存储提供方：先按最新激活配置解析/切换提供方，再透传存储路径、内容流、MIME 类型、
    /// 字节长度与取消令牌。具体大小限制、扩展名校验和落盘/上传逻辑由 LocalStorageProvider 或 MinioStorageProvider 执行。
    /// </summary>
    public async Task SaveAsync(string storagePath, Stream stream, string contentType, long length, CancellationToken cancellationToken = default)
    {
        var provider = await ResolveAsync();
        await provider.SaveAsync(storagePath, stream, contentType, length, cancellationToken);
    }

    /// <summary>
    /// 打开当前生效存储提供方中的文件读取流：先解析动态提供方，再按存储路径返回可读流；
    /// 文件不存在等错误由底层提供方按既有约定抛出，调用方负责释放返回的流。
    /// </summary>
    public async Task<Stream> OpenReadAsync(string storagePath, CancellationToken cancellationToken = default)
    {
        var provider = await ResolveAsync();
        return await provider.OpenReadAsync(storagePath, cancellationToken);
    }

    /// <summary>
    /// 从当前生效存储提供方删除指定存储路径的文件：先解析动态提供方，再透传路径与取消令牌，
    /// 具体对象删除或本地文件移除行为由 LocalStorageProvider/MinioStorageProvider 承担。
    /// </summary>
    public async Task DeleteAsync(string storagePath, CancellationToken cancellationToken = default)
    {
        var provider = await ResolveAsync();
        await provider.DeleteAsync(storagePath, cancellationToken);
    }

    /// <summary>
    /// 根据数据库最新激活的 storage 配置解析出实际文件存储提供方并缓存：
    /// 若缓存的提供方签名与当前 cfg.ConfigJson|Provider 一致则直接复用；无激活配置时创建基于兜底配置的本地存储并缓存签名 "|"；
    /// 否则解析 JSON，provider 取 JSON 的 provider 字段、记录 Provider 或 local（去空白），
    /// 根路径/大小/扩展名沿用兜底配置，MinIO 端点、密钥、桶与 SSL 优先取 JSON 并逐项回退兜底值；
    /// provider 为 local（忽略大小写）时使用本地存储，其余值使用 MinIO 存储，更新签名并记录切换日志。
    /// </summary>
    private async Task<IFileStorageProvider> ResolveAsync()
    {
        var cfg = await _configService.GetActiveAsync("storage");
        if (cfg is null)
        {
            // 无任何启用的 storage 集成配置时回退到 FileStorageSettings 兜底配置：
            // 兜底配置的 Provider、RootPath、MaxSizeMb 与 MinIO 参数均可通过运行配置中心热更新，
            // 将其拼入签名后任一字段变化都会触发对应提供方重建（本地存储或 MinIO 对象存储）。
            var fallbackSignature = string.Join('|', "fallback", _fallback.Provider, _fallback.RootPath, _fallback.MaxSizeMb,
                _fallback.MinioEndpoint, _fallback.MinioAccessKey, _fallback.MinioSecretKey, _fallback.MinioBucket, _fallback.MinioUseSsl);
            if (_current is not null && string.Equals(_signature, fallbackSignature, StringComparison.Ordinal))
            {
                return _current;
            }

            _current = string.Equals(_fallback.Provider, "local", StringComparison.OrdinalIgnoreCase)
                ? new LocalStorageProvider(_fallback)
                : new MinioStorageProvider(_fallback);
            _signature = fallbackSignature;
            _logger.LogInformation("文件存储 Provider 已按兜底配置初始化为 {Provider}", _current.Name);
            return _current;
        }

        // 配置签名比较：ConfigJson 或 Provider 任一变化都会触发提供方重建，使后台修改集成配置后无需重启即可生效。
        if (_current is not null && string.Equals(_signature, cfg.ConfigJson + "|" + cfg.Provider, StringComparison.Ordinal))
        {
            return _current;
        }

        var json = IntegrationJson.Parse(cfg.ConfigJson);
        // 提供方名称优先取 ConfigJson 内的 provider，其次取配置记录的 Provider 列，最后默认 local。
        var providerName = (IntegrationJson.GetString(json, "provider") ?? cfg.Provider ?? "local").Trim();
        var settings = new FileStorageSettings
        {
            // 根路径、单文件大小上限和允许扩展名统一沿用本地兜底配置，动态配置仅调整提供方和 MinIO 连接参数。
            RootPath = _fallback.RootPath,
            MaxSizeMb = _fallback.MaxSizeMb,
            AllowedExtensions = _fallback.AllowedExtensions,
            Provider = providerName,
            MinioEndpoint = IntegrationJson.GetString(json, "endpoint") ?? _fallback.MinioEndpoint,
            MinioAccessKey = IntegrationJson.GetString(json, "accessKey") ?? _fallback.MinioAccessKey,
            MinioSecretKey = IntegrationJson.GetString(json, "secretKey") ?? _fallback.MinioSecretKey,
            MinioBucket = IntegrationJson.GetString(json, "bucket") ?? _fallback.MinioBucket,
            MinioUseSsl = IntegrationJson.GetBool(json, "useSsl", _fallback.MinioUseSsl)
        };
        // 仅 local 走本地磁盘实现，其余提供方值由 MinioStorageProvider 处理（当前产品仅支持这两种实现）。
        _current = string.Equals(providerName, "local", StringComparison.OrdinalIgnoreCase)
            ? new LocalStorageProvider(settings)
            : new MinioStorageProvider(settings);
        _signature = cfg.ConfigJson + "|" + cfg.Provider;
        _logger.LogInformation("文件存储 Provider 已切换为 {Provider}", _current.Name);
        return _current;
    }
}
