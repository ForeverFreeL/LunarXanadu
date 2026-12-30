// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Common/HttpContextExtensions.cs
// 主要职责：提供 HttpContext 的通用读取扩展，统一解析客户端 IP，供操作日志、登录审计与安全风控等场景复用。
// ------------------------------------------------------------
using System.Net;

namespace LunarXanadu.Api.Common;

/// <summary>
/// HttpContext 常用信息的读取扩展。
/// 当前提供客户端 IP 解析：优先从反向代理追加的 X-Forwarded-For 中取发起方地址，缺失时回退到连接层 RemoteIpAddress，并统一 IPv4 映射地址与环回地址格式，避免同一客户端在不同部署拓扑下被记录成多种形式。
/// </summary>
public static class HttpContextExtensions
{
    /// <summary>
    /// 读取当前请求的客户端 IP 字符串，仅读取请求与连接信息，不修改上下文状态。
    /// 解析顺序：先取 X-Forwarded-For 首个非空地址（多级代理以逗号追加，首项代表原始客户端）；若请求头为空再使用 Connection.RemoteIpAddress；地址缺失时返回 "unknown"。返回值会去除首尾空白，将 IPv4-mapped IPv6 还原为 IPv4，并将 IPv6 环回地址统一显示为 "127.0.0.1"，用于日志与审计展示。
    /// 注意：X-Forwarded-For 可被客户端伪造，只有部署在可信反向代理后并覆盖或清洗该头时才具备真实来源保证。
    /// </summary>
    public static string GetClientIp(this HttpContext context)
    {
        var forwarded = context.Request.Headers["X-Forwarded-For"].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(forwarded))
        {
            // 多级代理会在 X-Forwarded-For 中以逗号追加地址，第一个非空项才是原始客户端。
            var first = forwarded.Split(',', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim();
            if (!string.IsNullOrWhiteSpace(first))
            {
                return first;
            }
        }

        // 无代理头或头内容为空时，回退到 TCP 连接层的对端地址。
        var ip = context.Connection.RemoteIpAddress;
        if (ip is null)
        {
            return "unknown";
        }

        // 双栈或容器环境可能把 IPv4 客户端表示为 ::ffff:a.b.c.d，映射回 IPv4 便于统一记录与统计。
        if (ip.IsIPv4MappedToIPv6)
        {
            ip = ip.MapToIPv4();
        }

        // IPv6 环回与 IPv4 环回在业务日志中统一成 127.0.0.1，避免同一本机来源出现两种格式。
        return ip.Equals(IPAddress.IPv6Loopback) ? "127.0.0.1" : ip.ToString();
    }
}
