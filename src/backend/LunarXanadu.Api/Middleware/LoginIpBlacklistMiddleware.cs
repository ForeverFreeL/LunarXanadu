// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Middleware/LoginIpBlacklistMiddleware.cs
// 主要职责：在各个登录/令牌续期入口前校验客户端 IP 是否位于登录 IP 黑名单，
//           命中时记录失败登录日志并抛出 403 业务异常，阻断黑名单 IP 登录与刷新令牌。
// ------------------------------------------------------------
using LunarXanadu.Api.Common;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Api.Middleware;

/// <summary>
/// 登录 IP 黑名单拦截中间件：位于租户上下文中间件之后、授权之前，按当前租户数据库查询黑名单。
/// 仅拦截登录与刷新相关入口，避免影响已登录且不在黑名单中的正常业务请求；
/// 黑名单 IP 命中后记录登录失败日志并抛出 BusinessException(403)，由全局异常中间件统一输出标准 JSON。
/// </summary>
public class LoginIpBlacklistMiddleware
{
    /// <summary>
    /// 请求管道中的下一个中间件委托，未命中黑名单时继续向下执行。
    /// </summary>
    private readonly RequestDelegate _next;

    /// <summary>
    /// 构造中间件并保存下游委托，依赖项均在请求作用域内按需解析。
    /// </summary>
    public LoginIpBlacklistMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    /// <summary>
    /// 执行黑名单拦截：仅处理受保护的登录/刷新入口；命中黑名单时写入登录失败日志并抛出 403 业务异常。
    /// </summary>
    public async Task InvokeAsync(HttpContext context)
    {
        if (!IsProtectedLoginRequest(context.Request))
        {
            await _next(context);
            return;
        }

        var ip = context.GetClientIp();
        var blacklistService = context.RequestServices.GetRequiredService<LoginIpBlacklistService>();
        if (await blacklistService.IsBlacklistedAsync(ip))
        {
            var userAgent = context.Request.Headers.UserAgent.ToString();
            // 记录被拦截的登录尝试，便于安全审计与排查攻击来源；写入失败时 LogService 内部已降级不抛出。
            var logService = context.RequestServices.GetService<LogService>();
            if (logService is not null)
            {
                await logService.WriteLoginAsync(null, null, ip, userAgent, false, "IP 已被禁止登录", context.TraceIdentifier);
            }

            throw new BusinessException("该 IP 已被禁止登录", 403);
        }

        await _next(context);
    }

    /// <summary>
    /// 判断当前请求是否为需要执行 IP 黑名单校验的登录或刷新令牌入口：
    /// 账号密码登录、LDAP 登录、微信登录、刷新令牌、OAuth 回调与扫码登录状态轮询。
    /// </summary>
    private static bool IsProtectedLoginRequest(HttpRequest request)
    {
        var path = request.Path;
        if (HttpMethods.IsPost(request.Method))
        {
            if (path.StartsWithSegments("/api/auth/login")
                || path.StartsWithSegments("/api/auth/ldap/login")
                || path.StartsWithSegments("/api/auth/wechat/login")
                || path.StartsWithSegments("/api/auth/refresh"))
            {
                return true;
            }
        }

        // OAuth 回调在 GET 请求中换取系统令牌，属于登录入口。
        if (HttpMethods.IsGet(request.Method)
            && path.StartsWithSegments("/api/auth/oauth")
            && path.Value?.EndsWith("/callback", StringComparison.OrdinalIgnoreCase) == true)
        {
            return true;
        }

        // 扫码登录状态查询在确认后返回访问令牌与刷新令牌，同样属于登录入口。
        return HttpMethods.IsGet(request.Method)
               && path.StartsWithSegments("/api/auth/qr")
               && path.Value?.EndsWith("/status", StringComparison.OrdinalIgnoreCase) == true;
    }
}
