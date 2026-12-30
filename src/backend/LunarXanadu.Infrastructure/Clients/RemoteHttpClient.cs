// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Infrastructure/Clients/RemoteHttpClient.cs
// 主要职责：提供基于 IHttpClientFactory 的远程 HTTP 调用封装，统一处理相对路径约束、目标主机白名单校验（SSRF 防护）、
//           JSON 序列化/反序列化、超时与网络异常降级，以及带 TraceId 的结构化请求日志。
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
/// 远程 HTTP 请求客户端封装：所有请求只能以配置的 BaseAddress 为根使用相对路径发起，
/// 并在发送前对解析出的目标 URI 校验主机白名单，降低 SSRF 风险。
/// 内部统一将请求体序列化为 JSON，并把非成功状态码、超时与网络异常转换为 RemoteRequestResult 失败结果返回，
/// 仅路径非法、主机不在白名单或 BaseAddress 未配置等配置/调用错误会抛出异常。
/// </summary>
public sealed class RemoteHttpClient : IHttpClientService
{
    // JSON 序列化选项：使用 Web 默认约定（属性名小驼峰、反序列化大小写不敏感），与系统 API 的 JSON 约定一致。
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    // 由 IHttpClientFactory 创建并配置的 HttpClient；BaseAddress 必须已在注册时设置，超时通常也由注册配置决定。
    private readonly HttpClient _client;
    // 远程请求配置：当前仅使用 AllowedHosts 白名单，数组为空表示不限制目标主机。
    private readonly RemoteHttpSettings _settings;
    // 日志器：记录请求成功/失败、超时、网络异常与响应解析失败等结构化日志。
    private readonly ILogger<RemoteHttpClient> _logger;
    // HTTP 上下文访问器：提取当前请求的 TraceIdentifier 关联远程调用日志，无 HTTP 上下文时 TraceId 为 null。
    private readonly IHttpContextAccessor _httpContextAccessor;

    /// <summary>
    /// 注入 HttpClient、远程请求配置、日志器与 HTTP 上下文访问器构造客户端。
    /// 构造函数不做 BaseAddress 或白名单校验，这些校验在首次请求发送时执行。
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
    /// 向 BaseAddress 下的相对路径发送 GET 请求，并将 JSON 响应反序列化为 T。
    /// 等价于 SendAsync 使用 HttpMethod.Get 且不携带请求体；错误处理语义同 SendAsync。
    /// </summary>
    public Task<RemoteRequestResult<T>> GetAsync<T>(string relativePath, CancellationToken cancellationToken = default)
        => SendAsync<T>(HttpMethod.Get, relativePath, null, cancellationToken);

    /// <summary>
    /// 向 BaseAddress 下的相对路径发送 POST 请求，body 非 null 时按 JSON 提交并设置 application/json 内容类型。
    /// 响应按 T 反序列化，错误处理语义同 SendAsync。
    /// </summary>
    public Task<RemoteRequestResult<T>> PostJsonAsync<T>(string relativePath, object? body = null, CancellationToken cancellationToken = default)
        => SendAsync<T>(HttpMethod.Post, relativePath, body, cancellationToken);

    /// <summary>
    /// 向 BaseAddress 下的相对路径发送 PUT 请求，body 非 null 时按 JSON 提交并设置 application/json 内容类型。
    /// 响应按 T 反序列化，错误处理语义同 SendAsync。
    /// </summary>
    public Task<RemoteRequestResult<T>> PutJsonAsync<T>(string relativePath, object? body = null, CancellationToken cancellationToken = default)
        => SendAsync<T>(HttpMethod.Put, relativePath, body, cancellationToken);

    /// <summary>
    /// 向 BaseAddress 下的相对路径发送 DELETE 请求，不携带请求体。
    /// 响应按 T 反序列化，错误处理语义同 SendAsync。
    /// </summary>
    public Task<RemoteRequestResult<T>> DeleteAsync<T>(string relativePath, CancellationToken cancellationToken = default)
        => SendAsync<T>(HttpMethod.Delete, relativePath, null, cancellationToken);

    /// <summary>
    /// 所有 HTTP 动词共用的请求发送流程：校验相对路径与 BaseAddress，解析目标 URI 并校验主机白名单，
    /// 序列化请求体，发送请求并按状态码返回结果。非 2xx 响应返回 Success=false 与截断后的响应正文（StatusCode 为远端状态码）；
    /// 响应 JSON 解析失败返回 Success=false 与提示；HttpClient 超时（非调用方主动取消）返回 StatusCode=504；
    /// 网络或连接异常返回 StatusCode=502。调用方主动取消导致的 OperationCanceledException 不在此捕获，会继续向上传播。
    /// 以下情况会抛出异常：relativePath 为空白或为绝对 URI、目标主机不在白名单时抛出 BusinessException；
    /// BaseAddress 未配置时抛出 InvalidOperationException。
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

        // 仅允许相对路径：阻止调用方传入绝对 URL 绕过 BaseAddress 与目标主机白名单校验。
        if (Uri.TryCreate(relativePath, UriKind.Absolute, out _))
        {
            throw new BusinessException("远程请求仅支持相对路径");
        }

        if (_client.BaseAddress is null)
        {
            throw new InvalidOperationException("RemoteHttp:BaseAddress 未配置");
        }

        // 以配置的 BaseAddress 为根解析最终 URI，并基于解析结果再次校验主机白名单（防止路径中的斜杠/编码绕过）。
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
            // 仅等待响应头返回就继续，正文由后续 ReadAsStringAsync 读取，便于精确统计整个请求耗时。
            using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            var statusCode = (int)response.StatusCode;
            var content = await response.Content.ReadAsStringAsync(cancellationToken);
            stopwatch.Stop();

            if (!response.IsSuccessStatusCode)
            {
                // 非 2xx 不抛异常，而是转为失败结果并截断错误正文，便于调用方统一按结果对象处理。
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
                // 调用方显式要求 string 时直接返回原始响应正文，跳过 JSON 反序列化。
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
        // 仅当并非调用方主动取消时，才把 OperationCanceledException 视为请求超时并降级为 504。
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
            // DNS 解析失败、连接拒绝、TLS 握手失败等传输层异常统一降级为 502，避免底层异常穿透业务层。
            stopwatch.Stop();
            _logger.LogError(ex,
                "远程请求异常 TraceId={TraceId} Method={Method} Url={Url} ElapsedMs={ElapsedMs}",
                traceId, method.Method, target, stopwatch.ElapsedMilliseconds);
            return new RemoteRequestResult<T> { Success = false, StatusCode = 502, Error = "远程服务不可用" };
        }
    }

    /// <summary>
    /// 校验目标 URI 的主机是否在 RemoteHttpSettings.AllowedHosts 白名单中。
    /// 白名单为空表示不限制主机；匹配时忽略首尾空白与大小写。
    /// 若目标主机不在白名单内则抛出状态码为 403 的 BusinessException，阻止请求发出。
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
    /// 将字符串截断到最大长度 maxLength，避免把第三方超长错误页面写入返回结果或日志。
    /// value 为 null 或空字符串时原样返回；长度不超过上限时也原样返回。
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
