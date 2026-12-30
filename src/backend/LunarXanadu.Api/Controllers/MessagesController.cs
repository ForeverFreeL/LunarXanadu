// ------------------------------------------------------------
// 站内消息中心 API 控制器（路由前缀：api/system/messages）。
// 负责当前用户个人消息的查询、未读数、已读与删除，发送人选择、站内消息发送，以及二次确认后的本人历史消息重新发送。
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
/// 站内消息中心模块的控制器，提供个人消息管理与消息发送能力。
/// “我的消息”相关接口仅依赖登录态，并通过当前用户 ID 限定只能查询、标记或删除本人接收的消息；
/// 发送相关接口需要消息发送权限：可搜索启用用户作为接收人、向多个用户发送新消息，以及在前端二次确认后重新发送本人历史消息。
/// 发送与重新发送均由服务层完成敏感词校验、消息落库、实时通知推送和发送领域事件发布，并记录操作日志。
/// </summary>
[ApiController]
[Route("api/system/messages")]
[Authorize]
public class MessagesController : ControllerBase
{
    /// <summary>
    /// 站内消息业务服务：按接收用户查询、统计、标记已读和删除消息，查询可用接收人，
    /// 并负责发送与重新发送时的敏感词校验、接收人校验、消息落库、实时通知和领域事件发布。
    /// </summary>
    private readonly MessageService _messageService;

    /// <summary>
    /// 当前请求的登录用户信息：提供用户 ID 用于限定个人消息范围，发送与重新发送时另提供账号与姓名作为发送人身份和审计信息。
    /// </summary>
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：注入站内消息业务服务（消息归属校验、查询与发送/重发处理）和当前用户上下文（解析本人用户 ID、账号与姓名）。
    /// </summary>
    public MessagesController(MessageService messageService, ICurrentUser currentUser)
    {
        _messageService = messageService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 分页查询当前登录用户收到的站内消息（不包含已删除消息）。query 可按已读状态 IsRead、消息类型 Type 过滤，
    /// Keyword 可模糊匹配消息标题或内容；结果按未读优先、创建时间倒序、ID 倒序排列。
    /// 返回分页消息列表（含发送人、来源类型、是否已读与阅读时间等），用户范围由服务层按当前用户 ID 强制限定，仅需登录即可访问。
    /// </summary>
    [HttpGet("my")]
    public async Task<ApiResult<PageResult<MessageDto>>> GetMyPage([FromQuery] MyMessageQuery query)
        => ApiResult<PageResult<MessageDto>>.Ok(await _messageService.GetMyPageAsync(_currentUser.RequireUserId(), query));

    /// <summary>
    /// 统计当前登录用户收到的未读且未删除站内消息数量，用于消息中心未读角标和提醒；
    /// 返回未读消息数，仅需登录，统计范围同样限定为当前用户本人。
    /// </summary>
    [HttpGet("unread-count")]
    public async Task<ApiResult<int>> GetUnreadCount()
        => ApiResult<int>.Ok(await _messageService.GetUnreadCountAsync(_currentUser.RequireUserId()));

    /// <summary>
    /// 将指定 ID 的个人站内消息标记为已读。服务层校验消息未删除且接收者为当前登录用户（否则返回 404 或 403 业务异常），
    /// 首次标记时写入已读标记与阅读时间，对已读消息重复调用保持幂等并返回当前消息。
    /// 成功返回更新后的消息 DTO，响应提示“已标记为已读”；仅需登录。
    /// </summary>
    [HttpPost("{id:long}/read")]
    public async Task<ApiResult<MessageDto>> MarkRead(long id)
        => ApiResult<MessageDto>.Ok(await _messageService.MarkReadAsync(id, _currentUser.RequireUserId()), "已标记为已读");

    /// <summary>
    /// 将当前登录用户收到的所有未删除未读消息批量标记为已读，并统一写入阅读时间；
    /// 返回本次实际更新的消息条数，响应提示“全部标记为已读”；仅需登录，不影响其他用户的消息。
    /// </summary>
    [HttpPost("read-all")]
    public async Task<ApiResult<int>> MarkAllRead()
        => ApiResult<int>.Ok(await _messageService.MarkAllReadAsync(_currentUser.RequireUserId()), "全部标记为已读");

    /// <summary>
    /// 软删除当前登录用户名下指定 ID 的站内消息。服务层校验消息存在且归属于当前用户（他人消息返回 403 业务异常），
    /// 仅写入删除标记与更新时间，不物理清除记录；成功返回删除成功，仅需登录。
    /// </summary>
    [HttpDelete("{id:long}")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _messageService.DeleteMyMessageAsync(id, _currentUser.RequireUserId());
        return ApiResult.Ok(null, "删除成功");
    }

    /// <summary>
    /// 查询发送站内消息时可选的接收用户。仅返回未删除且启用状态的用户，最多 50 条，按用户 ID 升序；
    /// keyword 可按账号或姓名模糊过滤，返回用户 ID、账号和姓名精简列表。
    /// 需要消息发送权限，供消息发送弹窗的接收人搜索与选择使用。
    /// </summary>
    [HttpGet("receivers")]
    [Permission(PermissionCodes.Message.Send)]
    public async Task<ApiResult<List<MessageReceiverDto>>> GetReceivers([FromQuery] string? keyword)
        => ApiResult<List<MessageReceiverDto>>.Ok(await _messageService.GetReceiversAsync(keyword));

    /// <summary>
    /// 向一个或多个用户发送新的站内消息。request 包含接收用户 ID 列表（自动去重，不能为空且最多 200 个）、标题、内容与消息类型（1 通知、2 公告）；
    /// 服务层校验接收用户全部存在且启用、标题和内容非空并经过敏感词校验，为每个接收人生成一条未读消息（来源标记 direct），
    /// 随后推送实时通知并发布 MessageSentEvent 领域事件。返回实际发送的消息条数，需要消息发送权限，并写入“消息中心/发送站内消息”操作日志。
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
    /// 重新发送当前登录用户的历史消息，供前端在用户完成二次确认后调用；接口只接收待重发消息的 ID，不额外接收确认参数。
    /// 服务层先校验该消息存在且未删除（不存在或已删除返回 404 业务异常）、归属于当前登录用户（当前用户作为原接收者，否则返回 403 业务异常），并确认原接收用户仍存在且启用；
    /// 随后按最新敏感词规则复核标题与内容，复制原消息的标题、内容、类型和原接收用户，以当前用户为发送人写入一条新的未读消息
    /// （来源标记 resend，SourceId 指向原消息），并重新推送实时通知、发布 MessageSentEvent 领域事件。
    /// 成功返回新生成的消息 DTO，响应提示“重新发送成功”；需要消息发送权限，并写入“消息中心/重新发送站内消息”操作日志。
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
