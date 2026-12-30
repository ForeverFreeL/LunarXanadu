// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/Common/EventHandlers.cs（领域事件处理器）
// 主要职责：实现 IEventHandler 订阅领域事件并执行登录成功后的副作用。当前包含 LoginSucceededEventHandler：
// AuthService 在密码、OAuth、扫码或外部登录成功后发布 LoginSucceededEvent，由 InMemoryEventBus 持久化事件记录并分发给该处理器；
// 处理器目前输出包含用户编号、账号和来源 IP 的结构化日志，后续可在同一订阅入口扩展站内消息、审计等副作用。
// ------------------------------------------------------------
using Microsoft.Extensions.Logging;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Application.Services.Framework.Common;

/// <summary>
/// 登录成功领域事件处理器。订阅 <see cref="LoginSucceededEvent"/>，在每次登录成功后记录一条 Information 级别结构化日志，
/// 包含用户编号、登录账号和来源 IP，用于串联登录审计与运行期排查；当前不写数据库、不发消息，属于只读观测型副作用。
/// 同一事件的多个处理器由 InMemoryEventBus 逐个调用，单个处理器异常会被事件总线捕获并标记事件失败，不会中断其他订阅者。
/// </summary>
public class LoginSucceededEventHandler : IEventHandler<LoginSucceededEvent>
{
    // 专用分类日志器，日志分类名称为 LoginSucceededEventHandler，便于按处理器过滤登录成功事件日志。
    private readonly ILogger<LoginSucceededEventHandler> _logger;

    /// <summary>
    /// 注入登录成功事件处理器所需的日志器 <paramref name="logger"/>；仅保存依赖引用，不在构造阶段产生任何副作用。
    /// </summary>
    public LoginSucceededEventHandler(ILogger<LoginSucceededEventHandler> logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// 处理登录成功事件：把事件中的 <c>UserId</c>、<c>Account</c>、<c>Ip</c> 写入结构化日志，
    /// 供审计与问题追踪使用。方法只记录日志并同步返回已完成任务，不修改任何业务数据；
    /// <paramref name="cancellationToken"/> 当前不参与处理逻辑。
    /// </summary>
    /// <param name="event">登录成功事件，携带用户编号、账号、来源 IP 及登录时间等上下文。</param>
    /// <param name="cancellationToken">事件总线传入的取消令牌，当前实现忽略该参数。</param>
    /// <returns>日志写入后已完成的 <see cref="Task"/>。</returns>
    public Task HandleAsync(LoginSucceededEvent @event, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation(
            "用户登录成功事件 UserId={UserId} Account={Account} Ip={Ip}",
            @event.UserId, @event.Account, @event.Ip);
        return Task.CompletedTask;
    }
}
