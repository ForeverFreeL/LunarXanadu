using MyAdmin.Core.Common;

namespace MyAdmin.Core.Abstractions;

public static class CurrentUserExtensions
{
    public static long RequireUserId(this ICurrentUser user)
        => user.UserId ?? throw new BusinessException("未登录或登录已过期", 401);
}
