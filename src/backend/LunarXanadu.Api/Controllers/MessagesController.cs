// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/MessagesController.cs（Web API 控制器、中间件、过滤器与后台服务）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

/// <summary>
/// MessagesController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/MessagesController.cs）
/// </summary>
[ApiController]
[Route("api/system/messages")]
[Authorize]
public class MessagesController : ControllerBase
{
    private readonly MessageService _messageService;
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：初始化 MessagesController 实例及其依赖
    /// </summary>
    public MessagesController(MessageService messageService, ICurrentUser currentUser)
    {
        _messageService = messageService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 获取 My 分页（MessagesController.GetMyPage）
    /// </summary>
    [HttpGet("my")]
    public async Task<ApiResult<PageResult<MessageDto>>> GetMyPage([FromQuery] MyMessageQuery query)
        => ApiResult<PageResult<MessageDto>>.Ok(await _messageService.GetMyPageAsync(_currentUser.RequireUserId(), query));

    /// <summary>
    /// 获取 Unread 数量（MessagesController.GetUnreadCount）
    /// </summary>
    [HttpGet("unread-count")]
    public async Task<ApiResult<int>> GetUnreadCount()
        => ApiResult<int>.Ok(await _messageService.GetUnreadCountAsync(_currentUser.RequireUserId()));

    /// <summary>
    /// Mark 读取（MessagesController.MarkRead）
    /// </summary>
    [HttpPost("{id:long}/read")]
    public async Task<ApiResult<MessageDto>> MarkRead(long id)
        => ApiResult<MessageDto>.Ok(await _messageService.MarkReadAsync(id, _currentUser.RequireUserId()), "已标记为已读");

    /// <summary>
    /// Mark 全部读取（MessagesController.MarkAllRead）
    /// </summary>
    [HttpPost("read-all")]
    public async Task<ApiResult<int>> MarkAllRead()
        => ApiResult<int>.Ok(await _messageService.MarkAllReadAsync(_currentUser.RequireUserId()), "全部标记为已读");

    /// <summary>
    /// 删除（MessagesController.Delete）
    /// </summary>
    [HttpDelete("{id:long}")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _messageService.DeleteMyMessageAsync(id, _currentUser.RequireUserId());
        return ApiResult.Ok(null, "删除成功");
    }

    /// <summary>
    /// 获取 Receivers（MessagesController.GetReceivers）
    /// </summary>
    [HttpGet("receivers")]
    [Permission(PermissionCodes.Message.Send)]
    public async Task<ApiResult<List<MessageReceiverDto>>> GetReceivers([FromQuery] string? keyword)
        => ApiResult<List<MessageReceiverDto>>.Ok(await _messageService.GetReceiversAsync(keyword));

    /// <summary>
    /// 发送（MessagesController.Send）
    /// </summary>
    [HttpPost("send")]
    [Permission(PermissionCodes.Message.Send)]
    [OperationLog("消息中心", "发送站内消息")]
    public async Task<ApiResult<int>> Send([FromBody] SendMessageRequest request)
    {
        var count = await _messageService.SendAsync(
            request,
            _currentUser.RequireUserId(),
            _currentUser.Account,
            _currentUser.Name);
        return ApiResult<int>.Ok(count, "发送成功");
    }

    /// <summary>
    /// 重新发送历史消息（MessagesController.Resend）：按消息 ID 复制原消息并重新发送给原接收用户，生成一条新的未读消息。
    /// 需要发送消息权限，且仅可操作当前登录用户名下的历史消息。
    /// </summary>
    [HttpPost("{id:long}/resend")]
    [Permission(PermissionCodes.Message.Send)]
    [OperationLog("消息中心", "重新发送站内消息")]
    public async Task<ApiResult<MessageDto>> Resend(long id)
        => ApiResult<MessageDto>.Ok(
            await _messageService.ResendAsync(
                id,
                _currentUser.RequireUserId(),
                _currentUser.Account,
                _currentUser.Name),
            "重新发送成功");
}
