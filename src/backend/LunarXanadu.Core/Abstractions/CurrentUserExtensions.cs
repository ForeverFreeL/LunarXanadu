// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Abstractions/CurrentUserExtensions.cs（核心领域模型、DTO、通用配置与抽象接口）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using LunarXanadu.Core.Common;

namespace LunarXanadu.Core.Abstractions;

/// <summary>
/// CurrentUserExtensions：配置项/扩展定义（src/backend/LunarXanadu.Core/Abstractions/CurrentUserExtensions.cs）
/// </summary>
public static class CurrentUserExtensions
{
    /// <summary>
    /// Require 用户编号（CurrentUserExtensions.RequireUserId）
    /// </summary>
    public static long RequireUserId(this ICurrentUser user)
        => user.UserId ?? throw new BusinessException("未登录或登录已过期", 401);
}
