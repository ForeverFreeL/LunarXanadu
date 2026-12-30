// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Middleware/SecurityHeadersMiddleware.cs（Web API 控制器、中间件、过滤器与后台服务）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
namespace LunarXanadu.Api.Middleware;

/// <summary>
/// SecurityHeadersMiddleware：应用服务/处理器（src/backend/LunarXanadu.Api/Middleware/SecurityHeadersMiddleware.cs）
/// </summary>
public class SecurityHeadersMiddleware
{
    private readonly RequestDelegate _next;

    /// <summary>
    /// 构造函数：初始化 SecurityHeadersMiddleware 实例及其依赖
    /// </summary>
    public SecurityHeadersMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    /// <summary>
    /// 调用（SecurityHeadersMiddleware.InvokeAsync）
    /// </summary>
    public async Task InvokeAsync(HttpContext context)
    {
        ApplyHeaders(context.Response);
        if (context.Request.IsHttps)
        {
            context.Response.Headers["Strict-Transport-Security"] = "max-age=31536000; includeSubDomains";
        }

        await _next(context);
    }

    /// <summary>
    /// 应用 Headers（SecurityHeadersMiddleware.ApplyHeaders）
    /// </summary>
    public static void ApplyHeaders(HttpResponse response)
    {
        response.Headers["X-Content-Type-Options"] = "nosniff";
        response.Headers["X-Frame-Options"] = "DENY";
        response.Headers["Referrer-Policy"] = "no-referrer";
        response.Headers["Permissions-Policy"] = "geolocation=(), microphone=(), camera=()";
        response.Headers["Cross-Origin-Opener-Policy"] = "same-origin";
        response.Headers["X-Permitted-Cross-Domain-Policies"] = "none";
        response.Headers["Content-Security-Policy"] =
            "default-src 'self'; img-src 'self' data: blob:; style-src 'self' 'unsafe-inline'; " +
            "script-src 'self' 'unsafe-inline'; font-src 'self' data:; connect-src 'self' ws: wss:; " +
            "frame-ancestors 'none'; base-uri 'self'; form-action 'self'";
    }
}
