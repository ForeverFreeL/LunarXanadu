// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Filters/PermissionAttribute.cs（Web API 控制器、中间件、过滤器与后台服务）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Api.Filters;

/// <summary>
/// PermissionAttribute：类型定义（src/backend/LunarXanadu.Api/Filters/PermissionAttribute.cs）
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public class PermissionAttribute : Attribute, IAsyncAuthorizationFilter
{
    /// <summary>
    /// Code 属性：编码
    /// </summary>
    public string Code { get; }

    /// <summary>
    /// 构造函数：初始化 PermissionAttribute 实例及其依赖
    /// </summary>
    public PermissionAttribute(string code)
    {
        Code = code;
    }

    /// <summary>
    /// 事件授权（PermissionAttribute.OnAuthorizationAsync）
    /// </summary>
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
