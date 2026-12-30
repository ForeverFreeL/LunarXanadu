// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Infrastructure/Security/HttpContextCurrentUser.cs（基础设施：数据库、缓存、迁移、安全实现）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using LunarXanadu.Core.Abstractions;

namespace LunarXanadu.Infrastructure.Security;

/// <summary>
/// HttpContextCurrentUser：实体/领域模型（src/backend/LunarXanadu.Infrastructure/Security/HttpContextCurrentUser.cs）
/// </summary>
public class HttpContextCurrentUser : ICurrentUser
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    /// <summary>
    /// 构造函数：初始化 HttpContextCurrentUser 实例及其依赖
    /// </summary>
    public HttpContextCurrentUser(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    private ClaimsPrincipal? Principal => _httpContextAccessor.HttpContext?.User;

    public long? UserId
    {
        get
        {
            var value = Principal?.FindFirst("sub")?.Value;
            return long.TryParse(value, out var id) ? id : null;
        }
    }

    /// <summary>
    /// Account 属性：账号
    /// </summary>
    public string Account => Principal?.FindFirst("account")?.Value ?? string.Empty;

    /// <summary>
    /// Name 属性：名称
    /// </summary>
    public string Name => Principal?.FindFirst("name")?.Value ?? string.Empty;

    /// <summary>
    /// IsSuperAdmin 属性：Is Super 管理员
    /// </summary>
    public bool IsSuperAdmin => string.Equals(Principal?.FindFirst("super")?.Value, "true", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// SessionId 属性：Session 编号
    /// </summary>
    public string? SessionId => Principal?.FindFirst("sid")?.Value;
}
