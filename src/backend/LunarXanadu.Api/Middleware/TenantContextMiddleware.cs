// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Middleware/TenantContextMiddleware.cs
// 主要职责：根据登录身份与受控请求头解析当前请求的租户编号，写入 TenantContext 供 ORM 全局过滤、分片与数据权限使用，并在请求结束时于 finally 中清理上下文。
// ------------------------------------------------------------
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using LunarXanadu.Application.Services.Framework.Auth;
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
    /// 解析逻辑：默认租户 1；身份已认证时，若 super 声明为 true 且 X-Tenant-Id 可解析为正整数则以该值切换租户，否则尝试取 tid 声明且仅接受正数；身份未认证时，路径命中 IsTenantAwareAnonymousPath 时优先使用正整数 X-Tenant-Id 请求头，未携带时对 POST /api/auth/login 读取请求体账号与密码并通过 LoginTenantResolver 跨租户匹配唯一租户，其余默认租户 1。设置上下文后调用 _next，不吞异常；finally 中的 Reset 在正常返回、短路和异常路径下都会执行。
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
        else if (IsTenantAwareAnonymousPath(context.Request.Path))
        {
            // 匿名认证接口仍兼容显式 X-Tenant-Id 请求头（如测试或旧客户端调用）；请求头合法时优先使用。
            if (long.TryParse(context.Request.Headers["X-Tenant-Id"].FirstOrDefault(), out var anonymousTenant) && anonymousTenant > 0)
            {
                tenantId = anonymousTenant;
            }
            else if (context.Request.Path.StartsWithSegments("/api/auth/login")
                     && HttpMethods.IsPost(context.Request.Method))
            {
                // 账号密码登录不再要求前端选择租户：读取请求体中的账号与密码，跨租户检索候选并匹配唯一租户，
                // 在控制器与作用域 SqlSugarClient 创建之前写入 TenantContext，确保后续服务连接到账号所属租户数据库。
                var resolvedTenantId = await TryResolveLoginTenantAsync(context);
                if (resolvedTenantId.HasValue && resolvedTenantId.Value > 0)
                {
                    tenantId = resolvedTenantId.Value;
                }
            }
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
           || path.StartsWithSegments("/api/auth/branding")
           || path.StartsWithSegments("/api/auth/wechat/login");

    /// <summary>
    /// 读取登录请求体解析账号与密码并调用 LoginTenantResolver 定位账号所属租户：
    /// 开启请求体缓冲后读取完整 JSON，解析 account/password 字符串字段，解析完成或异常时都把 Body 位置复位为 0，
    /// 避免影响后续模型绑定；请求体不是合法 JSON 或字段缺失时返回 null，由后续登录流程按默认租户通用失败处理。
    /// 解析器依赖租户目录与密码哈希器（均为不触发请求作用域数据库客户端的依赖），可在服务构造前安全解析。
    /// </summary>
    private static async Task<long?> TryResolveLoginTenantAsync(HttpContext context)
    {
        context.Request.EnableBuffering();
        if (context.Request.Body.CanSeek)
        {
            context.Request.Body.Position = 0;
        }

        string bodyText;
        using (var reader = new StreamReader(context.Request.Body, leaveOpen: true))
        {
            bodyText = await reader.ReadToEndAsync();
        }
        if (context.Request.Body.CanSeek)
        {
            context.Request.Body.Position = 0;
        }

        if (string.IsNullOrWhiteSpace(bodyText)) return null;
        try
        {
            using var document = JsonDocument.Parse(bodyText);
            if (document.RootElement.ValueKind != JsonValueKind.Object) return null;
            var root = document.RootElement;
            var account = TryGetStringProperty(root, "account");
            var password = TryGetStringProperty(root, "password");
            if (string.IsNullOrWhiteSpace(account) || string.IsNullOrEmpty(password)) return null;
            var resolver = context.RequestServices.GetRequiredService<LoginTenantResolver>();
            return await resolver.ResolveTenantIdAsync(account, password);
        }
        catch (JsonException)
        {
            // 非法 JSON 交给模型绑定返回统一校验错误，这里不阻断请求。
            return null;
        }
    }

    /// <summary>
    /// 以大小写不敏感方式读取 JSON 对象的字符串属性值（兼容前端可能使用 Account/Password 大小写），
    /// 属性不存在、为 null 或非字符串类型时返回 null。
    /// </summary>
    private static string? TryGetStringProperty(JsonElement root, string propertyName)
    {
        foreach (var property in root.EnumerateObject())
        {
            if (!string.Equals(property.Name, propertyName, StringComparison.OrdinalIgnoreCase)) continue;
            return property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString() : null;
        }
        return null;
    }
}
