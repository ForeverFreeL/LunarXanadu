using System.Globalization;
using Microsoft.AspNetCore.SignalR;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Hubs;

/// <summary>基于 SignalR 的实时通知实现。</summary>
public class SignalRRealtimeNotifier : IRealtimeNotifier
{
    private readonly IHubContext<NotificationHub> _hubContext;

    public SignalRRealtimeNotifier(IHubContext<NotificationHub> hubContext)
    {
        _hubContext = hubContext;
    }

    public Task NotifyNoticePublishedAsync(NoticePublishedEvent payload)
        => _hubContext.Clients.All.SendAsync("NoticePublished", payload);

    public Task NotifyMessageCreatedAsync(long receiverId, MessageCreatedEvent payload)
        => _hubContext.Clients
            .User(receiverId.ToString(CultureInfo.InvariantCulture))
            .SendAsync("MessageCreated", payload);

    public Task ForceLogoutAsync(string sessionId, string? reason = null)
        => _hubContext.Clients
            .Group(NotificationHub.SessionGroup(sessionId))
            .SendAsync("ForceLogout", new { reason = reason ?? "您已被强制下线，请重新登录" });
}
