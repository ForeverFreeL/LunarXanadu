// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Hubs/SignalRRealtimeNotifier.cs
// 主要职责：实现 IRealtimeNotifier，基于 IHubContext<NotificationHub> 向已连接客户端广播公告、按用户定向推送站内消息、按登录会话发送强制下线指令。
// ------------------------------------------------------------
using System.Globalization;
using Microsoft.AspNetCore.SignalR;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Hubs;

/// <summary>
/// 基于 SignalR 的实时通知实现，在 Program 中注册为单例并注入应用服务层，用于解耦业务逻辑与传输层连接。
/// 通过 IHubContext&lt;NotificationHub&gt; 在 Hub 实例之外发送消息：公告使用全体广播，站内消息按 SubUserIdProvider 解析出的用户标识定向发送，强制下线按 session:{sessionId} 分组发送。本类只负责推送给当前在线连接，不负责离线持久化、重试或补偿；推送任务异常会直接返回给调用方处理。
/// </summary>
public class SignalRRealtimeNotifier : IRealtimeNotifier
{
    /// <summary>
    /// SignalR Hub 上下文，由依赖注入提供，用于在任意后台任务或请求线程中向 NotificationHub 的连接发送事件，替代对具体 Hub 实例的依赖。
    /// </summary>
    private readonly IHubContext<NotificationHub> _hubContext;

    /// <summary>
    /// 注入 NotificationHub 的 Hub 上下文并保存为单例依赖。
    /// hubContext 由 ASP.NET Core SignalR 管理，线程安全，可被多个并发请求共享；构造阶段仅赋值，不建立连接也不发送消息。
    /// </summary>
    public SignalRRealtimeNotifier(IHubContext<NotificationHub> hubContext)
    {
        _hubContext = hubContext;
    }

    /// <summary>
    /// 向所有已连接且通过 Hub 鉴权的客户端广播公告发布事件，客户端监听事件名为 NoticePublished。
    /// payload 为公告发布事件数据，会原样序列化下发；公告属于全局信息，因此使用 Clients.All 广播。返回的 Task 在 SignalR 完成发送调度后结束，不缓存离线客户端，发送失败会向调用方抛出。
    /// </summary>
    public Task NotifyNoticePublishedAsync(NoticePublishedEvent payload)
        // 公告对所有在线用户可见，直接广播给 NotificationHub 的全部已鉴权连接。
        => _hubContext.Clients.All.SendAsync("NoticePublished", payload);

    /// <summary>
    /// 向指定接收用户当前在线的连接推送新站内消息事件，客户端监听事件名为 MessageCreated。
    /// receiverId 是接收用户编号，通过 InvariantCulture 转为字符串以匹配 JWT 的 sub 声明；SignalR 依据 SubUserIdProvider 建立的映射定位该用户的所有连接。用户离线时不会由 SignalR 缓存消息，发送任务本身仍会正常完成；推送异常会向调用方抛出。
    /// </summary>
    public Task NotifyMessageCreatedAsync(long receiverId, MessageCreatedEvent payload)
        => _hubContext.Clients
            // User 标识必须与 SubUserIdProvider 从 sub 声明读取的字符串完全一致，使用固定区域性避免数字格式随服务器区域变化。
            .User(receiverId.ToString(CultureInfo.InvariantCulture))
            .SendAsync("MessageCreated", payload);

    /// <summary>
    /// 向指定登录会话所在的 SignalR 分组推送强制下线事件，客户端监听事件名为 ForceLogout。
    /// sessionId 对应 JWT 的 sid 声明，只有连接时成功加入 session:{sessionId} 分组的连接会收到事件，从而实现单会话精确下线而不是封禁整个用户。reason 为空时使用默认提示语；载荷为包含 reason 属性的匿名对象，返回的 Task 表示发送调度完成，不负责等待客户端确认断开。
    /// </summary>
    public Task ForceLogoutAsync(string sessionId, string? reason = null)
        => _hubContext.Clients
            // 使用与 NotificationHub.OnConnectedAsync 相同的分组命名规则，确保只通知目标登录会话。
            .Group(NotificationHub.SessionGroup(sessionId))
            .SendAsync("ForceLogout", new { reason = reason ?? "您已被强制下线，请重新登录" });
}
