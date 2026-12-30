// ------------------------------------------------------------
// 文件说明：当前登录用户扩展方法（Core 抽象层）。
// 主要职责：为控制器与业务服务提供“必须已登录”的用户编号获取能力；当请求缺少有效登录身份时
//           统一抛出 401 业务异常，避免各调用点重复判空与自定义未登录提示。
// ------------------------------------------------------------
using LunarXanadu.Core.Common;

namespace LunarXanadu.Core.Abstractions;

/// <summary>
/// <see cref="ICurrentUser"/> 的扩展方法集合。
/// 用于把可空的当前用户编号转换为业务可直接使用的非空用户主键，
/// 并在未登录、令牌过期或缺少用户标识时以 401 业务异常中止后续业务操作。
/// </summary>
public static class CurrentUserExtensions
{
    /// <summary>
    /// 获取当前已登录用户的编号，要求调用方必须处于有效登录态。
    /// 若 <see cref="ICurrentUser.UserId"/> 有值则直接返回；否则说明未登录或登录已过期，
    /// 抛出错误码为 401 的 <see cref="BusinessException"/>，由全局异常处理后返回未认证响应。
    /// </summary>
    /// <param name="user">当前请求的用户上下文，由依赖注入提供。</param>
    /// <returns>当前登录用户的主键编号。</returns>
    /// <exception cref="BusinessException">用户未登录、登录已过期或令牌缺少用户编号时抛出，Code 为 401。</exception>
    public static long RequireUserId(this ICurrentUser user)
        => user.UserId ?? throw new BusinessException("未登录或登录已过期", 401);
}
