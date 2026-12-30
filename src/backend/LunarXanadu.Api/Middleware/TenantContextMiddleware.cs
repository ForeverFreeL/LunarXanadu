using LunarXanadu.Core.Common;

namespace LunarXanadu.Api.Middleware;

public class TenantContextMiddleware
{
    private readonly RequestDelegate _next;

    public TenantContextMiddleware(RequestDelegate next)
    {
        _next = next;
    }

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

    private static bool IsTenantAwareAnonymousPath(PathString path)
        => path.StartsWithSegments("/api/auth/login")
           || path.StartsWithSegments("/api/auth/refresh")
           || path.StartsWithSegments("/api/auth/captcha")
           || path.StartsWithSegments("/api/auth/wechat/login");
}
