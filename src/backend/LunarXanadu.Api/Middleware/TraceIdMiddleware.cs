// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Middleware/TraceIdMiddleware.cs（Web API 控制器、中间件、过滤器与后台服务）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
namespace LunarXanadu.Api.Middleware;

/// <summary>
/// TraceIdMiddleware：应用服务/处理器（src/backend/LunarXanadu.Api/Middleware/TraceIdMiddleware.cs）
/// </summary>
public class TraceIdMiddleware
{
    private const string HeaderName = "X-Trace-Id";
    private readonly RequestDelegate _next;
    private readonly ILogger<TraceIdMiddleware> _logger;

    /// <summary>
    /// 构造函数：初始化 TraceIdMiddleware 实例及其依赖
    /// </summary>
    public TraceIdMiddleware(RequestDelegate next, ILogger<TraceIdMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    /// <summary>
    /// 调用（TraceIdMiddleware.InvokeAsync）
    /// </summary>
    public async Task InvokeAsync(HttpContext context)
    {
        var traceId = context.Request.Headers[HeaderName].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(traceId) || traceId.Length > 64)
        {
            traceId = Guid.NewGuid().ToString("N");
        }

        context.TraceIdentifier = traceId;
        context.Response.Headers[HeaderName] = traceId;

        using (_logger.BeginScope(new Dictionary<string, object> { ["TraceId"] = traceId }))
        {
            await _next(context);
        }
    }
}
