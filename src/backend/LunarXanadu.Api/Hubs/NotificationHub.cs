using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace LunarXanadu.Api.Hubs;

/// <summary>站内消息、公告与强制下线实时通知 Hub。</summary>
[Authorize]
public class NotificationHub : Hub
{
    public static string SessionGroup(string sessionId) => $"session:{sessionId}";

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
