using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Application.Services;

public static class IntegrationJson
{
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

    public static string? GetString(JsonElement? el, string name)
    {
        if (el is null) return null;
        foreach (var p in el.Value.EnumerateObject())
            if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.String)
                return p.Value.GetString();
        return null;
    }

    public static bool GetBool(JsonElement? el, string name, bool fallback)
    {
        if (el is null) return fallback;
        foreach (var p in el.Value.EnumerateObject())
            if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind is JsonValueKind.True or JsonValueKind.False)
                return p.Value.GetBoolean();
        return fallback;
    }

    public static int GetInt(JsonElement? el, string name, int fallback)
    {
        if (el is null) return fallback;
        foreach (var p in el.Value.EnumerateObject())
            if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.Number && p.Value.TryGetInt32(out var v))
                return v;
        return fallback;
    }
}

public class DynamicFileStorageProvider : IFileStorageProvider
{
    private readonly FileStorageSettings _fallback;
    private readonly IntegrationConfigService _configService;
    private readonly ILogger<DynamicFileStorageProvider> _logger;
    private IFileStorageProvider? _current;
    private string _signature = string.Empty;

    public DynamicFileStorageProvider(FileStorageSettings fallback, IntegrationConfigService configService, ILogger<DynamicFileStorageProvider> logger)
    {
        _fallback = fallback;
        _configService = configService;
        _logger = logger;
    }

    public string Name => _current?.Name ?? "local";

    public async Task SaveAsync(string storagePath, Stream stream, string contentType, long length, CancellationToken cancellationToken = default)
    {
        var provider = await ResolveAsync();
        await provider.SaveAsync(storagePath, stream, contentType, length, cancellationToken);
    }

    public async Task<Stream> OpenReadAsync(string storagePath, CancellationToken cancellationToken = default)
    {
        var provider = await ResolveAsync();
        return await provider.OpenReadAsync(storagePath, cancellationToken);
    }

    public async Task DeleteAsync(string storagePath, CancellationToken cancellationToken = default)
    {
        var provider = await ResolveAsync();
        await provider.DeleteAsync(storagePath, cancellationToken);
    }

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
