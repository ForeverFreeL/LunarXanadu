// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/EventHandlers.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using Microsoft.Extensions.Logging;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Application.Services;

/// <summary>登录成功事件处理器：输出结构化日志，后续可扩展站内消息、审计等订阅者。</summary>
public class LoginSucceededEventHandler : IEventHandler<LoginSucceededEvent>
{
    private readonly ILogger<LoginSucceededEventHandler> _logger;

    /// <summary>
    /// 构造函数：初始化 LoginSucceededEventHandler 实例及其依赖
    /// </summary>
    public LoginSucceededEventHandler(ILogger<LoginSucceededEventHandler> logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// 处理（LoginSucceededEventHandler.HandleAsync）
    /// </summary>
    public Task HandleAsync(LoginSucceededEvent @event, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation(
            "用户登录成功事件 UserId={UserId} Account={Account} Ip={Ip}",
            @event.UserId, @event.Account, @event.Ip);
        return Task.CompletedTask;
    }
}
