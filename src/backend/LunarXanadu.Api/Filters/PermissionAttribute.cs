using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Api.Filters;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public class PermissionAttribute : Attribute, IAsyncAuthorizationFilter
{
    public string Code { get; }

    public PermissionAttribute(string code)
    {
        Code = code;
    }

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var user = context.HttpContext.RequestServices.GetRequiredService<ICurrentUser>();
        if (user.UserId is null)
        {
            context.Result = new ObjectResult(ApiResult<object?>.Fail(401, "未登录或登录已过期"))
            {
                StatusCode = StatusCodes.Status401Unauthorized
            };
            return;
        }

        var permissionService = context.HttpContext.RequestServices.GetRequiredService<PermissionService>();
        var entry = await permissionService.GetAuthEntryAsync(user.UserId.Value);
        if (!entry.IsValid)
        {
            context.Result = new ObjectResult(ApiResult<object?>.Fail(401, "账号已被禁用或登录已失效"))
            {
                StatusCode = StatusCodes.Status401Unauthorized
            };
            return;
        }

        if (entry.IsSuperAdmin)
        {
            return;
        }

        if (!entry.Permissions.Contains(Code, StringComparer.OrdinalIgnoreCase))
        {
            context.Result = new ObjectResult(ApiResult<object?>.Fail(403, "无权限访问"))
            {
                StatusCode = StatusCodes.Status403Forbidden
            };
        }
    }
}
