// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Middleware/SecurityHeadersMiddleware.cs
// 主要职责：为 HTTP 响应统一添加安全响应头（含条件性 HSTS 与内容安全策略），并供全局异常处理中间件在重建响应时复用同一套头配置。
// ------------------------------------------------------------
namespace LunarXanadu.Api.Middleware;

/// <summary>
/// 安全响应头中间件，在请求管道中位于全局异常处理之后、CORS 与认证授权之前。
/// 每次请求先调用 ApplyHeaders 写入通用安全头，HTTPS 请求再追加 HSTS；随后继续执行下游管道，不读取业务数据、不短路请求，也不捕获异常。全局异常处理中间件清空响应后会再次调用静态 ApplyHeaders，保证正常响应与错误响应使用同一安全基线。
/// </summary>
public class SecurityHeadersMiddleware
{
    /// <summary>
    /// 请求管道中的下一个中间件委托，安全头在调用它之前写入，随后由其继续处理请求。
    /// </summary>
    private readonly RequestDelegate _next;

    /// <summary>
    /// 初始化安全响应头中间件并保存后续管道委托。
    /// next 由 ASP.NET Core 构建管道时注入；构造阶段不写任何响应头。
    /// </summary>
    public SecurityHeadersMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    /// <summary>
    /// 为当前响应写入安全头并按需追加 HSTS，然后继续执行下游请求管道。
    /// 先在调用 _next 前写入通用安全头，使正常响应、下游短路响应都默认携带；仅当 context.Request.IsHttps 为 true 时写入 Strict-Transport-Security，避免在纯 HTTP 环境下发无效 HSTS。方法不修改响应状态码与响应体，也不处理下游抛出的异常。
    /// </summary>
    public async Task InvokeAsync(HttpContext context)
    {
        // 在调用下游前写入通用安全头，覆盖正常响应与任何未清空响应头的短路响应。
        ApplyHeaders(context.Response);
        if (context.Request.IsHttps)
        {
            // HSTS 仅在 HTTPS 请求下有效，有效期一年并覆盖子域名，要求浏览器后续只使用 HTTPS 访问。
            context.Response.Headers["Strict-Transport-Security"] = "max-age=31536000; includeSubDomains";
        }

        await _next(context);
    }

    /// <summary>
    /// 向指定 HttpResponse 写入统一安全响应头集合，可重复调用。
    /// 依次设置禁止 MIME 嗅探、禁止页面被嵌入、禁止发送 Referrer、关闭地理定位/麦克风/摄像头、同源浏览上下文隔离、禁用跨域策略文件，以及同时兼容前端内联样式脚本和 SignalR WebSocket 连接的 Content-Security-Policy。该方法只操作响应头集合，不检查响应是否已开始写出，供正常请求管道与异常处理中间件共用。
    /// </summary>
    public static void ApplyHeaders(HttpResponse response)
    {
        // 禁止浏览器把响应内容猜测为其它 MIME 类型，降低内容嗅探引发的脚本执行风险。
        response.Headers["X-Content-Type-Options"] = "nosniff";
        // 禁止页面被任意站点用 iframe/frame/object 嵌入，防御点击劫持与界面伪造。
        response.Headers["X-Frame-Options"] = "DENY";
        // 不向目标站点传递来源页面地址，减少敏感路径与查询参数通过 Referer 泄露。
        response.Headers["Referrer-Policy"] = "no-referrer";
        // 关闭地理位置、麦克风与摄像头等敏感浏览器能力，前端如需使用应在策略中按需放开。
        response.Headers["Permissions-Policy"] = "geolocation=(), microphone=(), camera=()";
        // 将当前浏览上下文隔离到同源，降低跨窗口引用与跨源攻击面。
        response.Headers["Cross-Origin-Opener-Policy"] = "same-origin";
        // 禁止加载跨域策略文件（如旧式 Flash/PDF 策略），避免第三方放宽跨域访问限制。
        response.Headers["X-Permitted-Cross-Domain-Policies"] = "none";
        // CSP 默认只信任同源资源；图片放行 data/blob，样式与脚本保留 inline 以兼容现有前端；
        // connect-src 放行 ws/wss 供 SignalR 使用；同时禁止页面被嵌入并限制 base 标签与表单提交目标。
        response.Headers["Content-Security-Policy"] =
            "default-src 'self'; img-src 'self' data: blob:; style-src 'self' 'unsafe-inline'; " +
            "script-src 'self' 'unsafe-inline'; font-src 'self' data:; connect-src 'self' ws: wss:; " +
            "frame-ancestors 'none'; base-uri 'self'; form-action 'self'";
    }
}
