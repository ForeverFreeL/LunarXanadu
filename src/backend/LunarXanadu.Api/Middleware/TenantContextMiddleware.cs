// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Middleware/TenantContextMiddleware.cs
// 主要职责：根据登录身份与受控请求头解析当前请求的租户编号，写入 TenantContext 供 ORM 全局过滤、分片与数据权限使用，并在请求结束时于 finally 中清理上下文。
// ------------------------------------------------------------
using LunarXanadu.Core.Common;

namespace LunarXanadu.Api.Middleware;

/// <summary>
/// 多租户上下文中间件，在请求管道中位于 UseAuthentication 之后、授权与业务处理之前。
/// 依据身份解析当前请求的租户编号并写入 AsyncLocal 的 TenantContext：已认证超级管理员可通过 X-Tenant-Id 切换租户，普通已认证用户只信任令牌中的 tid 声明；未认证请求只有登录、刷新令牌、验证码、微信登录等白名单认证接口允许通过 X-Tenant-Id 指定租户，其余默认租户 1。无论后续请求正常完成、被下游短路还是抛出异常，都必须在 finally 中调用 TenantContext.Reset，防止跨请求污染租户隔离边界。
/// </summary>
public class TenantContextMiddleware
{
    /// <summary>
    /// 请求管道中的下一个中间件委托，调用期间当前异步上下文的 TenantContext 保持已解析的租户编号。
    /// </summary>
    private readonly RequestDelegate _next;

    /// <summary>
    /// 初始化多租户上下文中间件并保存后续管道委托。
    /// next 由 ASP.NET Core 构建管道时注入；构造阶段不解析租户。
    /// </summary>
    public TenantContextMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    /// <summary>
    /// 解析当前请求的租户编号、设置 TenantContext、执行下游管道并在 finally 中重置上下文。
    /// 解析逻辑：默认租户 1；身份已认证时，若 super 声明为 true 且 X-Tenant-Id 可解析为正整数则以该值切换租户，否则尝试取 tid 声明且仅接受正数；身份未认证时，只有路径命中 IsTenantAwareAnonymousPath 且 X-Tenant-Id 为正整数才采用请求头值。设置上下文后调用 _next，不吞异常；finally 中的 Reset 在正常返回、短路和异常路径下都会执行。
    /// </summary>
    public async Task InvokeAsync(HttpContext context)
    {
        // 默认租户 1 作为兜底，保证未认证或缺少有效声明时查询仍落在平台默认租户。
        var tenantId = 1L;
        if (context.User.Identity?.IsAuthenticated == true)
        {
            // 必须先经过 UseAuthentication 填充 User，才能读取超级管理员标记与租户声明。
            var isSuper = string.Equals(context.User.FindFirst("super")?.Value, "true", StringComparison.OrdinalIgnoreCase);
            if (isSuper && long.TryParse(context.Request.Headers["X-Tenant-Id"].FirstOrDefault(), out var headerTenant) && headerTenant > 0)
            {
                // 只有显式 super=true 的超级管理员允许通过请求头跨租户切换；普通用户携带该头会被忽略，防止越权访问其它租户。
                tenantId = headerTenant;
            }
            else if (long.TryParse(context.User.FindFirst("tid")?.Value, out var claimTenant) && claimTenant > 0)
            {
                // 普通用户只信任访问令牌内的 tid 声明，并拒绝非正数租户编号。
                tenantId = claimTenant;
            }
        }
        else if (IsTenantAwareAnonymousPath(context.Request.Path)
                 && long.TryParse(context.Request.Headers["X-Tenant-Id"].FirstOrDefault(), out var anonymousTenant)
                 && anonymousTenant > 0)
        {
            // 登录、刷新令牌、验证码等接口发生在取得 JWT 之前，白名单接口才允许用租户头选择认证所属租户。
            tenantId = anonymousTenant;
        }

        TenantContext.Set(tenantId);
        try
        {
            await _next(context);
        }
        finally
        {
            // 无论请求正常返回、被后续中间件短路还是抛出异常，都必须清理 AsyncLocal 租户上下文，避免残留值污染后续处理。
            TenantContext.Reset();
        }
    }

    /// <summary>
    /// 判断请求路径是否为允许匿名携带 X-Tenant-Id 的认证白名单接口。
    /// 仅登录、刷新令牌、图形验证码、微信登录四个认证入口返回 true；StartsWithSegments 按路径段边界匹配，因此能覆盖其子路径但不会误匹配同前缀的其它路径。路径限定可防止任意匿名接口借请求头切换租户。
    /// </summary>
    private static bool IsTenantAwareAnonymousPath(PathString path)
        => path.StartsWithSegments("/api/auth/login")
           || path.StartsWithSegments("/api/auth/refresh")
           || path.StartsWithSegments("/api/auth/captcha")
           || path.StartsWithSegments("/api/auth/wechat/login");
}
