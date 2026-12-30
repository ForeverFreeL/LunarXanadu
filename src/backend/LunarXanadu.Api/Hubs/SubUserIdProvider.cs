// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Hubs/SubUserIdProvider.cs
// 主要职责：实现 SignalR 的用户标识解析，从 JWT 的 sub 声明提取用户编号，使服务端能够按用户定向推送。
// ------------------------------------------------------------
using Microsoft.AspNetCore.SignalR;

namespace LunarXanadu.Api.Hubs;

/// <summary>
/// SignalR 用户标识提供器，在 Program 中注册为单例 IUserIdProvider。
/// SignalR 建立连接时会调用 GetUserId 解析当前连接所属用户，后续 Clients.User(userId) 即按该返回值匹配连接；本项目统一使用 JWT 的 sub 声明作为用户键，与 SignalRRealtimeNotifier 中接收用户编号的字符串格式保持一致。返回 null 表示该连接无法被按用户定向寻址，但仍可接收广播或分组消息。
/// </summary>
public class SubUserIdProvider : IUserIdProvider
{
    /// <summary>
    /// 从当前 Hub 连接的用户身份声明中读取 sub 值作为 SignalR 用户标识。
    /// connection 为正在建立或已建立的 Hub 连接上下文；方法只读取 connection.User 的 sub 声明，不做类型转换或格式化，未认证、声明缺失或值为空时返回 null。无副作用，不修改连接状态。
    /// </summary>
    public string? GetUserId(HubConnectionContext connection)
        // 直接取 JWT sub 原始字符串，与推送端 receiverId.ToString(CultureInfo.InvariantCulture) 的结果保持一一对应。
        => connection.User?.FindFirst("sub")?.Value;
}
