// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Middleware/TraceIdMiddleware.cs
// 主要职责：为每个请求确定或生成链路追踪标识 TraceId，写入 HttpContext.TraceIdentifier、响应头 X-Trace-Id 与日志作用域，贯穿日志、异常响应和操作审计。
// ------------------------------------------------------------
namespace LunarXanadu.Api.Middleware;

/// <summary>
/// 链路追踪标识中间件，在 Program 的请求管道中注册为第一个中间件。
/// 读取请求头 X-Trace-Id：非空且长度不超过 64 时沿用上游传入值，否则生成 32 位无连字符 GUID；随后写入 HttpContext.TraceIdentifier、响应头 X-Trace-Id，并通过 ILogger.BeginScope 把 TraceId 注入本次请求的日志作用域，再调用下游管道。本中间件不捕获异常也不短路请求，using 作用域在正常返回或异常展开时自动释放。
/// </summary>
public class TraceIdMiddleware
{
    /// <summary>
    /// 请求与响应共用的追踪标识头名称，客户端可携带该头传入上游链路 ID，服务端也会在响应头回写最终采用的 TraceId。
    /// </summary>
    private const string HeaderName = "X-Trace-Id";
    /// <summary>
    /// 请求管道中的下一个中间件委托，在其执行期间 TraceIdentifier 与日志作用域均已生效。
    /// </summary>
    private readonly RequestDelegate _next;
    /// <summary>
    /// 当前中间件的日志记录器，用于创建包含 TraceId 的日志作用域，使下游日志自动携带该追踪字段。
    /// </summary>
    private readonly ILogger<TraceIdMiddleware> _logger;

    /// <summary>
    /// 初始化 TraceId 中间件并保存后续管道委托与日志记录器。
    /// next 与 logger 由依赖注入提供；构造阶段不处理任何请求。
    /// </summary>
    public TraceIdMiddleware(RequestDelegate next, ILogger<TraceIdMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    /// <summary>
    /// 为当前请求确定 TraceId 并建立追踪上下文，然后继续执行下游管道。
    /// 优先沿用请求头 X-Trace-Id 的值以支持网关或调用方传入链路标识；请求头缺失、为空白或长度超过 64 时改用 Guid.NewGuid().ToString("N") 生成 32 位十六进制标识，避免超长头值污染日志与响应头。确定后写入 context.TraceIdentifier 供操作日志、异常处理和 TraceIdResultFilter 读取，并写入响应头 X-Trace-Id 返回给客户端；随后在包含 TraceId 的日志作用域内调用 _next。下游异常不在此捕获，会穿过 using 作用域向上抛给全局异常处理中间件。
    /// </summary>
    public async Task InvokeAsync(HttpContext context)
    {
        var traceId = context.Request.Headers[HeaderName].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(traceId) || traceId.Length > 64)
        {
            // 缺失或超长时生成新的 32 位无连字符 GUID，限制长度并避免不可信头值直接进入日志与响应头。
            traceId = Guid.NewGuid().ToString("N");
        }

        // 写入 ASP.NET Core 请求标识，供操作日志、异常处理中间件与 TraceIdResultFilter 共用同一个追踪号。
        context.TraceIdentifier = traceId;
        // 正常响应会回写 X-Trace-Id；异常响应体也通过 TraceIdentifier 携带同一追踪号。
        context.Response.Headers[HeaderName] = traceId;

        // 将 TraceId 注入结构化日志作用域，使本次请求内下游中间件、服务和控制器输出的日志都能按该字段检索。
        using (_logger.BeginScope(new Dictionary<string, object> { ["TraceId"] = traceId }))
        {
            // 继续执行下游管道；若下游抛出异常，作用域会随异常展开自动释放。
            await _next(context);
        }
    }
}
