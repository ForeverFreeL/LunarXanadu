using Microsoft.Extensions.Logging;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Application.Services;

/// <summary>登录成功事件处理器：输出结构化日志，后续可扩展站内消息、审计等订阅者。</summary>
public class LoginSucceededEventHandler : IEventHandler<LoginSucceededEvent>
{
    private readonly ILogger<LoginSucceededEventHandler> _logger;

    public LoginSucceededEventHandler(ILogger<LoginSucceededEventHandler> logger)
    {
        _logger = logger;
    }

    public Task HandleAsync(LoginSucceededEvent @event, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation(
            "用户登录成功事件 UserId={UserId} Account={Account} Ip={Ip}",
            @event.UserId, @event.Account, @event.Ip);
        return Task.CompletedTask;
    }
}
