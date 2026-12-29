using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

[ApiController]
[Route("api/system/messages")]
[Authorize]
public class MessagesController : ControllerBase
{
    private readonly MessageService _messageService;
    private readonly ICurrentUser _currentUser;

    public MessagesController(MessageService messageService, ICurrentUser currentUser)
    {
        _messageService = messageService;
        _currentUser = currentUser;
    }

    [HttpGet("my")]
    public async Task<ApiResult<PageResult<MessageDto>>> GetMyPage([FromQuery] MyMessageQuery query)
        => ApiResult<PageResult<MessageDto>>.Ok(await _messageService.GetMyPageAsync(_currentUser.RequireUserId(), query));

    [HttpGet("unread-count")]
    public async Task<ApiResult<int>> GetUnreadCount()
        => ApiResult<int>.Ok(await _messageService.GetUnreadCountAsync(_currentUser.RequireUserId()));

    [HttpPost("{id:long}/read")]
    public async Task<ApiResult<MessageDto>> MarkRead(long id)
        => ApiResult<MessageDto>.Ok(await _messageService.MarkReadAsync(id, _currentUser.RequireUserId()), "已标记为已读");

    [HttpPost("read-all")]
    public async Task<ApiResult<int>> MarkAllRead()
        => ApiResult<int>.Ok(await _messageService.MarkAllReadAsync(_currentUser.RequireUserId()), "全部标记为已读");

    [HttpDelete("{id:long}")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _messageService.DeleteMyMessageAsync(id, _currentUser.RequireUserId());
        return ApiResult.Ok(null, "删除成功");
    }

    [HttpGet("receivers")]
    [Permission(PermissionCodes.Message.Send)]
    public async Task<ApiResult<List<MessageReceiverDto>>> GetReceivers([FromQuery] string? keyword)
        => ApiResult<List<MessageReceiverDto>>.Ok(await _messageService.GetReceiversAsync(keyword));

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
}
