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

    public Task<RemoteRequestResult<T>> GetAsync<T>(string relativePath, CancellationToken cancellationToken = default)
        => SendAsync<T>(HttpMethod.Get, relativePath, null, cancellationToken);

    public Task<RemoteRequestResult<T>> PostJsonAsync<T>(string relativePath, object? body = null, CancellationToken cancellationToken = default)
        => SendAsync<T>(HttpMethod.Post, relativePath, body, cancellationToken);

    public Task<RemoteRequestResult<T>> PutJsonAsync<T>(string relativePath, object? body = null, CancellationToken cancellationToken = default)
        => SendAsync<T>(HttpMethod.Put, relativePath, body, cancellationToken);

    public Task<RemoteRequestResult<T>> DeleteAsync<T>(string relativePath, CancellationToken cancellationToken = default)
        => SendAsync<T>(HttpMethod.Delete, relativePath, null, cancellationToken);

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

    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        return value.Length <= maxLength ? value : value[..maxLength];
    }
}
