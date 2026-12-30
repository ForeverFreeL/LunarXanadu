// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Filters/PermissionAttribute.cs
// 主要职责：以 MVC 授权过滤器形式校验当前登录用户是否拥有指定权限码，未登录、账号失效返回 401，无权限返回 403，超级管理员直接放行。
// ------------------------------------------------------------
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Api.Filters;

/// <summary>
/// 权限码校验特性，可标注在控制器类或动作方法上，并允许通过 AllowMultiple 声明多个权限码。
/// 在 MVC 授权阶段、动作执行前运行：先从 ICurrentUser 确认登录身份，再通过 PermissionService.GetAuthEntryAsync 获取用户认证入口（内部带用户级权限缓存）判断账号是否有效；超级管理员跳过权限码匹配，普通用户必须拥有当前声明的 Code（忽略大小写）。校验失败时写入 ObjectResult 并短路请求，不进入控制器动作；校验通过则静默返回继续管道。
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public class PermissionAttribute : Attribute, IAsyncAuthorizationFilter
{
    /// <summary>
    /// 当前特性要求用户具备的权限码，例如“system:user:create”，授权阶段与用户权限列表按忽略大小写方式比较。
    /// </summary>
    public string Code { get; }

    /// <summary>
    /// 初始化权限校验特性并绑定需要校验的权限码。
    /// code 参数会保存到 Code 属性，不在此处做非空校验；传入空字符串时除超级管理员外的用户通常都会因权限列表不匹配而被拒绝。
    /// </summary>
    public PermissionAttribute(string code)
    {
        Code = code;
    }

    /// <summary>
    /// 在授权阶段执行登录状态、账号有效性与权限码校验，失败时短路请求。
    /// 处理流程：UserId 为空返回 401“未登录或登录已过期”；权限入口 IsValid 为 false 返回 401“账号已被禁用或登录已失效”；IsSuperAdmin 为 true 直接放行；否则检查权限码集合（StringComparer.OrdinalIgnoreCase）是否包含 Code，不包含则返回 403“无权限访问”。本方法仅读取服务并设置 context.Result，不主动抛出业务异常；PermissionService 查询或缓存异常会向上抛出并由全局异常中间件处理。
    /// </summary>
    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var user = context.HttpContext.RequestServices.GetRequiredService<ICurrentUser>();
        if (user.UserId is null)
        {
            // 未解析到登录用户说明缺少有效令牌，直接短路返回 401，避免继续访问受保护动作。
            context.Result = new ObjectResult(ApiResult<object?>.Fail(401, "未登录或登录已过期"))
            {
                StatusCode = StatusCodes.Status401Unauthorized
            };
            return;
        }

        var permissionService = context.HttpContext.RequestServices.GetRequiredService<PermissionService>();
        // PermissionService 按用户缓存认证入口，避免每次请求都重复查询用户、角色与菜单权限表。
        var entry = await permissionService.GetAuthEntryAsync(user.UserId.Value);
        if (!entry.IsValid)
        {
            // 用户被禁用、删除或租户不匹配时认证入口无效，即使令牌尚未过期也按未认证处理。
            context.Result = new ObjectResult(ApiResult<object?>.Fail(401, "账号已被禁用或登录已失效"))
            {
                StatusCode = StatusCodes.Status401Unauthorized
            };
            return;
        }

        if (entry.IsSuperAdmin)
        {
            // 超级管理员不受具体权限码限制，直接放行以保留平台级管理能力。
            return;
        }

        if (!entry.Permissions.Contains(Code, StringComparer.OrdinalIgnoreCase))
        {
            // 权限码统一忽略大小写比较，避免前后端配置大小写不一致导致误拒绝；缺少权限返回 403 并短路动作。
            context.Result = new ObjectResult(ApiResult<object?>.Fail(403, "无权限访问"))
            {
                StatusCode = StatusCodes.Status403Forbidden
            };
        }
    }
}
