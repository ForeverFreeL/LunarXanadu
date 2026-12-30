// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Common/HttpContextExtensions.cs（Web API 控制器、中间件、过滤器与后台服务）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.Net;

namespace LunarXanadu.Api.Common;

/// <summary>
/// HttpContextExtensions：配置项/扩展定义（src/backend/LunarXanadu.Api/Common/HttpContextExtensions.cs）
/// </summary>
public static class HttpContextExtensions
{
    /// <summary>
    /// 获取客户端 ip（HttpContextExtensions.GetClientIp）
    /// </summary>
    public static string GetClientIp(this HttpContext context)
    {
        var forwarded = context.Request.Headers["X-Forwarded-For"].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(forwarded))
        {
            var first = forwarded.Split(',', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim();
            if (!string.IsNullOrWhiteSpace(first))
            {
                return first;
            }
        }

        var ip = context.Connection.RemoteIpAddress;
        if (ip is null)
        {
            return "unknown";
        }

        if (ip.IsIPv4MappedToIPv6)
        {
            ip = ip.MapToIPv4();
        }

        return ip.Equals(IPAddress.IPv6Loopback) ? "127.0.0.1" : ip.ToString();
    }
}
