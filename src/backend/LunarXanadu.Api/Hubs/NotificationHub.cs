// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Hubs/NotificationHub.cs
// 主要职责：定义 /hubs/notifications 的 SignalR 实时通知 Hub，负责连接鉴权后的会话分组维护，承载站内消息、公告与强制下线推送。
// ------------------------------------------------------------
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace LunarXanadu.Api.Hubs;

/// <summary>
/// 站内消息、公告与强制下线实时通知 Hub，映射在 /hubs/notifications，并通过 Authorize 要求连接携带有效登录令牌。
/// 本 Hub 不暴露供客户端调用的业务方法，只负责服务端向客户端推送；连接建立时从 JWT 的 sid 声明读取登录会话编号，把当前 ConnectionId 加入 session:{sessionId} 分组，使强制下线可以精确投递到某一次登录会话。客户端连接断开时 SignalR 会自动移除其分组归属。
/// </summary>
[Authorize]
public class NotificationHub : Hub
{
    /// <summary>
    /// 生成登录会话对应的 SignalR 分组名，格式为 session:{sessionId}。
    /// sessionId 来自 JWT 的 sid 声明，同一会话下的连接共享该分组；SignalRRealtimeNotifier.ForceLogoutAsync 使用相同规则定位分组，因此两处必须保持一致。
    /// </summary>
    public static string SessionGroup(string sessionId) => $"session:{sessionId}";

    /// <summary>
    /// 处理已鉴权客户端的连接建立事件：读取用户身份中的 sid 会话声明，并加入对应会话分组。
    /// 参数为 Hub 基类连接生命周期回调，无额外入参；sid 存在时调用 Groups.AddToGroupAsync 建立分组映射，缺失或为空白时跳过分组但仍允许连接建立；最后调用 base.OnConnectedAsync 完成基类生命周期通知。分组操作抛出异常时不调用基类方法，异常交由 SignalR 连接管道处理。
    /// </summary>
    public override async Task OnConnectedAsync()
    {
        // JWT 的 sid 标识一次具体登录会话，按会话分组可在强制下线时只断开该次登录而不是该用户全部设备。
        var sessionId = Context.User?.FindFirst("sid")?.Value;
        if (!string.IsNullOrWhiteSpace(sessionId))
        {
            // 加入会话分组后，服务端即可通过 Group 定向推送 ForceLogout；连接断开时由 SignalR 自动移出分组。
            await Groups.AddToGroupAsync(Context.ConnectionId, SessionGroup(sessionId));
        }

        // 缺少 sid 的旧令牌或特殊连接不加入任何会话分组，连接仍可接收广播，但无法被按会话精确强制下线。
        await base.OnConnectedAsync();
    }
}
