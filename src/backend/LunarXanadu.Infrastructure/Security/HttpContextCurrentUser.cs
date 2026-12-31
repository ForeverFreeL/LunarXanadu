// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Infrastructure/Security/HttpContextCurrentUser.cs
// 主要职责：实现 ICurrentUser，从当前 HTTP 请求的 ClaimsPrincipal 中解析 JWT 携带的用户身份信息
//           （用户 ID、账号、姓名、超级管理员标记、登录会话 ID），供业务层与审计日志读取当前登录用户；无请求上下文时安全降级为空值。
// ------------------------------------------------------------
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using LunarXanadu.Core.Abstractions;

namespace LunarXanadu.Infrastructure.Security;

/// <summary>
/// 基于 HttpContext 的当前用户访问器：通过 IHttpContextAccessor 获取当前请求的 ClaimsPrincipal，
/// 并按 JwtTokenService 生成的声明名称（sub/account/name/super/sid）解析身份。
/// 在后台任务、消息队列等无 HTTP 请求上下文的场景中，Principal 为 null，各属性返回 null、false 或空字符串而不抛异常。
/// </summary>
public class HttpContextCurrentUser : ICurrentUser
{
    // HTTP 上下文访问器：用于在任意业务服务中读取当前请求的 User 声明集，由 ASP.NET Core 依赖注入提供。
    private readonly IHttpContextAccessor _httpContextAccessor;

    /// <summary>
    /// 注入 IHttpContextAccessor 构造当前用户访问器。仅保存访问器引用，不缓存用户信息，
    /// 因此每次属性访问都会反映当前请求的最新认证状态。
    /// </summary>
    public HttpContextCurrentUser(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    /// <summary>
    /// 当前 HTTP 请求的认证主体；请求尚未进入管道、未认证或处于非请求线程时返回 null，
    /// 所有身份属性均以该主体为基础做空值安全解析。
    /// </summary>
    private ClaimsPrincipal? Principal => _httpContextAccessor.HttpContext?.User;

    /// <summary>
    /// 当前登录用户主键 ID：读取 JWT 标准 sub 声明并解析为 long；
    /// 未登录、缺少 sub 声明或声明值不是合法长整数时返回 null。
    /// </summary>
    public long? UserId
    {
        get
        {
            // JWT 标准 sub 声明保存用户 ID，使用 TryParse 防御非法或伪造的声明值导致异常。
            var value = Principal?.FindFirst("sub")?.Value;
            return long.TryParse(value, out var id) ? id : null;
        }
    }

    /// <summary>
    /// 当前登录用户账号（JWT 的 account 声明）；未登录或缺少声明时返回空字符串。
    /// </summary>
    public string Account => Principal?.FindFirst("account")?.Value ?? string.Empty;

    /// <summary>
    /// 当前登录用户显示姓名（JWT 的 name 声明）；未登录或缺少声明时返回空字符串。
    /// </summary>
    public string Name => Principal?.FindFirst("name")?.Value ?? string.Empty;

    /// <summary>
    /// 当前用户是否为内置超级管理员：判断 JWT 的 super 声明值是否为字符串 "true"（忽略大小写）；
    /// 未登录或缺少声明时返回 false。
    /// </summary>
    public bool IsSuperAdmin => string.Equals(Principal?.FindFirst("super")?.Value, "true", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 当前登录会话 ID（JWT 的 sid 声明），用于在线用户管理、强制下线以及刷新令牌与会话的关联校验；
    /// 未登录或缺少声明时返回 null。
    /// </summary>
    public string? SessionId => Principal?.FindFirst("sid")?.Value;

    /// <summary>
    /// 当前登录用户所属机构主键：解析 JWT 的 org 声明为 long，未登录、缺失声明或非正整数时返回 null。
    /// </summary>
    public long? OrgId
    {
        get
        {
            var value = Principal?.FindFirst("org")?.Value;
            return long.TryParse(value, out var id) && id > 0 ? id : null;
        }
    }
}
