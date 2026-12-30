// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Hubs/SignalRRealtimeNotifier.cs（Web API 控制器、中间件、过滤器与后台服务）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.Globalization;
using Microsoft.AspNetCore.SignalR;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Hubs;

/// <summary>基于 SignalR 的实时通知实现。</summary>
public class SignalRRealtimeNotifier : IRealtimeNotifier
{
    private readonly IHubContext<NotificationHub> _hubContext;

    /// <summary>
    /// 构造函数：初始化 SignalRRealtimeNotifier 实例及其依赖
    /// </summary>
    public SignalRRealtimeNotifier(IHubContext<NotificationHub> hubContext)
    {
        _hubContext = hubContext;
    }

    /// <summary>
    /// 通知公告 Published（SignalRRealtimeNotifier.NotifyNoticePublishedAsync）
    /// </summary>
    public Task NotifyNoticePublishedAsync(NoticePublishedEvent payload)
        => _hubContext.Clients.All.SendAsync("NoticePublished", payload);

    /// <summary>
    /// 通知消息 Created（SignalRRealtimeNotifier.NotifyMessageCreatedAsync）
    /// </summary>
    public Task NotifyMessageCreatedAsync(long receiverId, MessageCreatedEvent payload)
        => _hubContext.Clients
            .User(receiverId.ToString(CultureInfo.InvariantCulture))
            .SendAsync("MessageCreated", payload);

    /// <summary>
    /// Force 退出登录（SignalRRealtimeNotifier.ForceLogoutAsync）
    /// </summary>
    public Task ForceLogoutAsync(string sessionId, string? reason = null)
        => _hubContext.Clients
            .Group(NotificationHub.SessionGroup(sessionId))
            .SendAsync("ForceLogout", new { reason = reason ?? "您已被强制下线，请重新登录" });
}
