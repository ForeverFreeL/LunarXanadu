// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Hubs/NotificationHub.cs（Web API 控制器、中间件、过滤器与后台服务）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace LunarXanadu.Api.Hubs;

/// <summary>站内消息、公告与强制下线实时通知 Hub。</summary>
[Authorize]
public class NotificationHub : Hub
{
    /// <summary>
    /// 处理 SessionGroup 相关业务逻辑（NotificationHub.SessionGroup）
    /// </summary>
    public static string SessionGroup(string sessionId) => $"session:{sessionId}";

    /// <summary>
    /// 事件 Connected（NotificationHub.OnConnectedAsync）
    /// </summary>
    public override async Task OnConnectedAsync()
    {
        var sessionId = Context.User?.FindFirst("sid")?.Value;
        if (!string.IsNullOrWhiteSpace(sessionId))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, SessionGroup(sessionId));
        }

        await base.OnConnectedAsync();
    }
}
