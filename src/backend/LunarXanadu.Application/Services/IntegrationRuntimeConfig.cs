// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/IntegrationRuntimeConfig.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Application.Services;

/// <summary>
/// IntegrationJson：类型定义（src/backend/LunarXanadu.Application/Services/IntegrationRuntimeConfig.cs）
/// </summary>
public static class IntegrationJson
{
    /// <summary>
    /// 解析（IntegrationJson.Parse）
    /// </summary>
    public static JsonElement? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.Clone();
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// 获取 String（IntegrationJson.GetString）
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
    /// 获取 Bool（IntegrationJson.GetBool）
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
    /// 获取 Int（IntegrationJson.GetInt）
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
/// DynamicFileStorageProvider：应用服务/处理器（src/backend/LunarXanadu.Application/Services/IntegrationRuntimeConfig.cs）
/// </summary>
public class DynamicFileStorageProvider : IFileStorageProvider
{
    private readonly FileStorageSettings _fallback;
    private readonly IntegrationConfigService _configService;
    private readonly ILogger<DynamicFileStorageProvider> _logger;
    private IFileStorageProvider? _current;
    private string _signature = string.Empty;

    /// <summary>
    /// 构造函数：初始化 DynamicFileStorageProvider 实例及其依赖
    /// </summary>
    public DynamicFileStorageProvider(FileStorageSettings fallback, IntegrationConfigService configService, ILogger<DynamicFileStorageProvider> logger)
    {
        _fallback = fallback;
        _configService = configService;
        _logger = logger;
    }

    /// <summary>
    /// Name 属性：名称
    /// </summary>
    public string Name => _current?.Name ?? "local";

    /// <summary>
    /// 保存（DynamicFileStorageProvider.SaveAsync）
    /// </summary>
    public async Task SaveAsync(string storagePath, Stream stream, string contentType, long length, CancellationToken cancellationToken = default)
    {
        var provider = await ResolveAsync();
        await provider.SaveAsync(storagePath, stream, contentType, length, cancellationToken);
    }

    /// <summary>
    /// 打开读取（DynamicFileStorageProvider.OpenReadAsync）
    /// </summary>
    public async Task<Stream> OpenReadAsync(string storagePath, CancellationToken cancellationToken = default)
    {
        var provider = await ResolveAsync();
        return await provider.OpenReadAsync(storagePath, cancellationToken);
    }

    /// <summary>
    /// 删除（DynamicFileStorageProvider.DeleteAsync）
    /// </summary>
    public async Task DeleteAsync(string storagePath, CancellationToken cancellationToken = default)
    {
        var provider = await ResolveAsync();
        await provider.DeleteAsync(storagePath, cancellationToken);
    }

    /// <summary>
    /// 解析（DynamicFileStorageProvider.ResolveAsync）
    /// </summary>
    private async Task<IFileStorageProvider> ResolveAsync()
    {
        var cfg = await _configService.GetActiveAsync("storage");
        if (_current is not null && string.Equals(_signature, cfg?.ConfigJson + "|" + cfg?.Provider, StringComparison.Ordinal))
        {
            return _current;
        }

        if (cfg is null)
        {
            _current = new LocalStorageProvider(_fallback);
            _signature = "|";
            return _current;
        }

        var json = IntegrationJson.Parse(cfg.ConfigJson);
        var providerName = (IntegrationJson.GetString(json, "provider") ?? cfg.Provider ?? "local").Trim();
        var settings = new FileStorageSettings
        {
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
        _current = string.Equals(providerName, "local", StringComparison.OrdinalIgnoreCase)
            ? new LocalStorageProvider(settings)
            : new MinioStorageProvider(settings);
        _signature = cfg.ConfigJson + "|" + cfg.Provider;
        _logger.LogInformation("文件存储 Provider 已切换为 {Provider}", _current.Name);
        return _current;
    }
}
