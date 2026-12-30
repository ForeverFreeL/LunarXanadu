// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Infrastructure/Clients/RemoteHttpClient.cs（基础设施：数据库、缓存、迁移、安全实现）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Infrastructure.Clients;

/// <summary>
/// 基于 IHttpClientFactory 的远程请求封装：统一 JSON 序列化、超时、日志与错误降级。
/// 只允许访问配置 BaseAddress 下的相对路径，并校验 Host 白名单，避免 SSRF。
/// </summary>
public sealed class RemoteHttpClient : IHttpClientService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _client;
    private readonly RemoteHttpSettings _settings;
    private readonly ILogger<RemoteHttpClient> _logger;
    private readonly IHttpContextAccessor _httpContextAccessor;

    /// <summary>
    /// 构造函数：初始化 RemoteHttpClient 实例及其依赖
    /// </summary>
    public RemoteHttpClient(
        HttpClient client,
        RemoteHttpSettings settings,
        ILogger<RemoteHttpClient> logger,
        IHttpContextAccessor httpContextAccessor)
    {
        _client = client;
        _settings = settings;
        _logger = logger;
        _httpContextAccessor = httpContextAccessor;
    }

    /// <summary>
    /// 获取（RemoteHttpClient.GetAsync）
    /// </summary>
    public Task<RemoteRequestResult<T>> GetAsync<T>(string relativePath, CancellationToken cancellationToken = default)
        => SendAsync<T>(HttpMethod.Get, relativePath, null, cancellationToken);

    /// <summary>
    /// 处理 PostJsonAsync 相关业务逻辑（RemoteHttpClient.PostJsonAsync）
    /// </summary>
    public Task<RemoteRequestResult<T>> PostJsonAsync<T>(string relativePath, object? body = null, CancellationToken cancellationToken = default)
        => SendAsync<T>(HttpMethod.Post, relativePath, body, cancellationToken);

    /// <summary>
    /// 处理 PutJsonAsync 相关业务逻辑（RemoteHttpClient.PutJsonAsync）
    /// </summary>
    public Task<RemoteRequestResult<T>> PutJsonAsync<T>(string relativePath, object? body = null, CancellationToken cancellationToken = default)
        => SendAsync<T>(HttpMethod.Put, relativePath, body, cancellationToken);

    /// <summary>
    /// 删除（RemoteHttpClient.DeleteAsync）
    /// </summary>
    public Task<RemoteRequestResult<T>> DeleteAsync<T>(string relativePath, CancellationToken cancellationToken = default)
        => SendAsync<T>(HttpMethod.Delete, relativePath, null, cancellationToken);

    /// <summary>
    /// 发送（RemoteHttpClient.SendAsync）
    /// </summary>
    private async Task<RemoteRequestResult<T>> SendAsync<T>(
        HttpMethod method,
        string relativePath,
        object? body,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
        {
            throw new BusinessException("远程请求路径不能为空");
        }

        if (Uri.TryCreate(relativePath, UriKind.Absolute, out _))
        {
            throw new BusinessException("远程请求仅支持相对路径");
        }

        if (_client.BaseAddress is null)
        {
            throw new InvalidOperationException("RemoteHttp:BaseAddress 未配置");
        }

        var target = new Uri(_client.BaseAddress, relativePath.TrimStart('/'));
        EnsureHostAllowed(target);

        using var request = new HttpRequestMessage(method, target);
        if (body is not null)
        {
            request.Content = new StringContent(JsonSerializer.Serialize(body, JsonOptions), Encoding.UTF8, "application/json");
        }

        var stopwatch = Stopwatch.StartNew();
        var traceId = _httpContextAccessor.HttpContext?.TraceIdentifier;
        try
        {
            using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            var statusCode = (int)response.StatusCode;
            var content = await response.Content.ReadAsStringAsync(cancellationToken);
            stopwatch.Stop();

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "远程请求失败 TraceId={TraceId} Method={Method} Url={Url} Status={Status} ElapsedMs={ElapsedMs}",
                    traceId, method.Method, target, statusCode, stopwatch.ElapsedMilliseconds);
                return new RemoteRequestResult<T>
                {
                    Success = false,
                    StatusCode = statusCode,
                    Error = Truncate(content, 512)
                };
            }

            _logger.LogInformation(
                "远程请求成功 TraceId={TraceId} Method={Method} Url={Url} Status={Status} ElapsedMs={ElapsedMs}",
                traceId, method.Method, target, statusCode, stopwatch.ElapsedMilliseconds);

            if (string.IsNullOrWhiteSpace(content))
            {
                return new RemoteRequestResult<T> { Success = true, StatusCode = statusCode };
            }

            if (typeof(T) == typeof(string))
            {
                return new RemoteRequestResult<T>
                {
                    Success = true,
                    StatusCode = statusCode,
                    Data = (T)(object)content
                };
            }

            try
            {
                var data = JsonSerializer.Deserialize<T>(content, JsonOptions);
                return new RemoteRequestResult<T> { Success = true, StatusCode = statusCode, Data = data };
            }
            catch (JsonException ex)
            {
                _logger.LogWarning(ex,
                    "远程响应解析失败 TraceId={TraceId} Method={Method} Url={Url}",
                    traceId, method.Method, target);
                return new RemoteRequestResult<T>
                {
                    Success = false,
                    StatusCode = statusCode,
                    Error = "远程响应解析失败"
                };
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            stopwatch.Stop();
            _logger.LogWarning(
                "远程请求超时 TraceId={TraceId} Method={Method} Url={Url} ElapsedMs={ElapsedMs}",
                traceId, method.Method, target, stopwatch.ElapsedMilliseconds);
            return new RemoteRequestResult<T> { Success = false, StatusCode = 504, Error = "远程请求超时" };
        }
        catch (HttpRequestException ex)
        {
            stopwatch.Stop();
            _logger.LogError(ex,
                "远程请求异常 TraceId={TraceId} Method={Method} Url={Url} ElapsedMs={ElapsedMs}",
                traceId, method.Method, target, stopwatch.ElapsedMilliseconds);
            return new RemoteRequestResult<T> { Success = false, StatusCode = 502, Error = "远程服务不可用" };
        }
    }

    /// <summary>
    /// 确保主机 Allowed（RemoteHttpClient.EnsureHostAllowed）
    /// </summary>
    private void EnsureHostAllowed(Uri target)
    {
        if (_settings.AllowedHosts.Length == 0)
        {
            return;
        }

        var allowed = _settings.AllowedHosts.Any(host =>
            string.Equals(host?.Trim(), target.Host, StringComparison.OrdinalIgnoreCase));
        if (!allowed)
        {
            throw new BusinessException("远程请求目标主机不在白名单中", 403);
        }
    }

    /// <summary>
    /// 处理 Truncate 相关业务逻辑（RemoteHttpClient.Truncate）
    /// </summary>
    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        return value.Length <= maxLength ? value : value[..maxLength];
    }
}
