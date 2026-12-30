// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Middleware/TenantContextMiddleware.cs（Web API 控制器、中间件、过滤器与后台服务）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using LunarXanadu.Core.Common;

namespace LunarXanadu.Api.Middleware;

/// <summary>
/// TenantContextMiddleware：应用服务/处理器（src/backend/LunarXanadu.Api/Middleware/TenantContextMiddleware.cs）
/// </summary>
public class TenantContextMiddleware
{
    private readonly RequestDelegate _next;

    /// <summary>
    /// 构造函数：初始化 TenantContextMiddleware 实例及其依赖
    /// </summary>
    public TenantContextMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    /// <summary>
    /// 调用（TenantContextMiddleware.InvokeAsync）
    /// </summary>
    public async Task InvokeAsync(HttpContext context)
    {
        var tenantId = 1L;
        if (context.User.Identity?.IsAuthenticated == true)
        {
            var isSuper = string.Equals(context.User.FindFirst("super")?.Value, "true", StringComparison.OrdinalIgnoreCase);
            if (isSuper && long.TryParse(context.Request.Headers["X-Tenant-Id"].FirstOrDefault(), out var headerTenant) && headerTenant > 0)
            {
                tenantId = headerTenant;
            }
            else if (long.TryParse(context.User.FindFirst("tid")?.Value, out var claimTenant) && claimTenant > 0)
            {
                tenantId = claimTenant;
            }
        }
        else if (IsTenantAwareAnonymousPath(context.Request.Path)
                 && long.TryParse(context.Request.Headers["X-Tenant-Id"].FirstOrDefault(), out var anonymousTenant)
                 && anonymousTenant > 0)
        {
            tenantId = anonymousTenant;
        }

        TenantContext.Set(tenantId);
        try
        {
            await _next(context);
        }
        finally
        {
            TenantContext.Reset();
        }
    }

    /// <summary>
    /// Is 租户 Aware Anonymous 路径（TenantContextMiddleware.IsTenantAwareAnonymousPath）
    /// </summary>
    private static bool IsTenantAwareAnonymousPath(PathString path)
        => path.StartsWithSegments("/api/auth/login")
           || path.StartsWithSegments("/api/auth/refresh")
           || path.StartsWithSegments("/api/auth/captcha")
           || path.StartsWithSegments("/api/auth/wechat/login");
}
