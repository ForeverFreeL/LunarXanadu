// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/SystemManagement/MessageService.cs
// 主要职责：负责站内消息（SysMessage）的“我的消息”分页、未读数统计、单条/全部标记已读、
//           软删除、可选接收人搜索、向多用户发送私信以及历史消息重新发送，
//           并负责敏感词拦截、实时通知推送与消息发送领域事件发布。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Framework.SystemManagement;

/// <summary>
/// 站内消息应用服务：每条 SysMessage 按接收用户独立存储，已读状态与软删除均以单条消息为粒度。
/// 发送消息时校验接收用户均存在且启用、标题/正文非空且不含启用敏感词，按接收人各生成一条
/// 未读消息（私信 SourceType 为 direct，公告推送由 NoticeService 生成且 SourceType 为 notice），
/// 落库后逐条推送实时通知并发布 MessageSentEvent；重发历史消息会复制原内容生成 SourceType 为
/// resend、SourceId 指向原消息的新未读消息。消息实体继承 EntityBase，受全局租户过滤器约束；
/// 个人操作（已读、删除、重发）统一先经 FindOwnMessageAsync 校验接收人归属，防止越权访问他人消息。
/// </summary>
public class MessageService
{
    /// <summary>SqlSugar 数据库访问客户端，用于站内消息、用户有效性查询及批量写入。</summary>
    private readonly ISqlSugarClient _db;
    /// <summary>实时通知器，在消息落库后向接收用户推送 MessageCreatedEvent 在线提醒。</summary>
    private readonly IRealtimeNotifier _notifier;
    /// <summary>敏感词服务，发送和重发前校验标题与正文，命中启用敏感词时直接拒绝。</summary>
    private readonly SensitiveWordService _sensitiveWordService;
    /// <summary>领域事件总线，消息发送/重发成功后广播 MessageSentEvent 供审计或统计订阅。</summary>
    private readonly IEventBus _eventBus;
    /// <summary>业务对象关联服务，规范化消息可选 biz_type/biz_id 关联并校验当前用户对来源业务对象的访问权限。</summary>
    private readonly BizAssociationService _bizAssociationService;

    /// <summary>
    /// 注入数据库客户端、实时通知器、敏感词服务、事件总线与业务对象关联服务；
    /// 敏感词校验与业务关联权限校验在写入前执行，实时通知与领域事件在消息落库后执行。
    /// </summary>
    public MessageService(
        ISqlSugarClient db,
        IRealtimeNotifier notifier,
        SensitiveWordService sensitiveWordService,
        IEventBus eventBus,
        BizAssociationService bizAssociationService)
    {
        _db = db;
        _notifier = notifier;
        _sensitiveWordService = sensitiveWordService;
        _eventBus = eventBus;
        _bizAssociationService = bizAssociationService;
    }

    /// <summary>
    /// 分页查询指定用户收到的未删除站内消息：仅按 ReceiverId 过滤当前用户数据，
    /// 支持按已读状态、消息类型（1 系统通知/2 公告推送）筛选及关键字模糊匹配标题或正文；
    /// 排序规则为未读优先（IsRead 升序）、创建时间倒序、Id 倒序，返回 DTO 分页结果。
    /// </summary>
    public async Task<PageResult<MessageDto>> GetMyPageAsync(long userId, MyMessageQuery query)
    {
        var keyword = query.Keyword?.Trim();
        // 业务对象类型统一去空白转小写，与消息保存时规范化口径一致，支持按业务对象筛选我的消息。
        var bizType = query.BizType?.Trim().ToLowerInvariant();
        RefAsync<int> total = 0;
        var list = await _db.Queryable<SysMessage>()
            .Where(x => !x.IsDeleted && x.ReceiverId == userId)
            .WhereIF(query.IsRead.HasValue, x => x.IsRead == query.IsRead!.Value)
            .WhereIF(query.Type.HasValue, x => x.Type == query.Type!.Value)
            .WhereIF(!string.IsNullOrWhiteSpace(bizType), x => x.BizType == bizType)
            .WhereIF(query.BizId.HasValue, x => x.BizId == query.BizId!.Value)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x => x.Title.Contains(keyword!) || x.Content.Contains(keyword!))
            .OrderBy(x => x.IsRead, OrderByType.Asc)
            .OrderBy(x => x.CreateTime, OrderByType.Desc)
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);

        return new PageResult<MessageDto>
        {
            Items = list.Select(ToDto).ToList(),
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

    /// <summary>
    /// 统计指定用户当前未读消息数量：仅计数未软删除、接收人为该用户且 IsRead 为 false 的消息，
    /// 供消息中心角标/待办提醒使用；不区分消息类型与来源。
    /// </summary>
    public async Task<int> GetUnreadCountAsync(long userId)
        => await _db.Queryable<SysMessage>()
            .Where(x => !x.IsDeleted && x.ReceiverId == userId && !x.IsRead)
            .CountAsync();

    /// <summary>
    /// 将单条消息标记为已读并返回最新 DTO：先校验消息存在且归属于当前用户 userId
    /// （不存在抛 404、非本人消息抛 403）；若原本未读，则执行带 !IsRead 条件的更新写入
    /// IsRead 与 ReadTime（条件更新保证并发重复点击幂等，不会覆盖首次阅读时间），
    /// 并同步回填内存实体；已读消息直接返回当前 DTO，不重复写库。
    /// </summary>
    public async Task<MessageDto> MarkReadAsync(long id, long userId)
    {
        var entity = await FindOwnMessageAsync(id, userId);
        if (!entity.IsRead)
        {
            var now = DateTime.Now;
            // 以 !IsRead 作为更新条件，避免并发重复调用覆盖首次阅读时间
            await _db.Updateable<SysMessage>()
                .SetColumns(x => new SysMessage
                {
                    IsRead = true,
                    ReadTime = now
                })
                .Where(x => x.Id == id && !x.IsRead)
                .ExecuteCommandAsync();
            entity.IsRead = true;
            entity.ReadTime = now;
        }

        return ToDto(entity);
    }

    /// <summary>
    /// 一键将指定用户全部未读消息标记为已读：以单条条件更新批量写入 IsRead 与统一的 ReadTime，
    /// 范围限定为 ReceiverId 为该用户、未软删除且原状态未读的消息，并返回本次实际更新的消息条数；
    /// 不会触碰其他用户消息或已读消息的阅读时间。
    /// </summary>
    public async Task<int> MarkAllReadAsync(long userId)
    {
        var now = DateTime.Now;
        return await _db.Updateable<SysMessage>()
            .SetColumns(x => new SysMessage
            {
                IsRead = true,
                ReadTime = now
            })
            .Where(x => x.ReceiverId == userId && !x.IsDeleted && !x.IsRead)
            .ExecuteCommandAsync();
    }

    /// <summary>
    /// 软删除当前用户名下的单条消息：先校验消息存在且归属当前用户（不存在抛 404、越权抛 403），
    /// 再以条件更新将 IsDeleted 置为 true 并写入 UpdateTime；不物理删除记录，也不修改已读状态。
    /// </summary>
    public async Task DeleteMyMessageAsync(long id, long userId)
    {
        _ = await FindOwnMessageAsync(id, userId);
        if (!DeleteModeContext.UseSoftDelete)
        {
            await _db.Deleteable<SysMessage>().Where(x => x.Id == id).ExecuteCommandAsync();
            return;
        }
        await _db.Updateable<SysMessage>()
            .SetColumns(x => new SysMessage
            {
                IsDeleted = true,
                UpdateTime = DateTime.Now
            })
            .Where(x => x.Id == id && !x.IsDeleted)
            .ExecuteCommandAsync();
    }

    /// <summary>
    /// 搜索可选消息接收人：只返回当前租户下未删除且启用（Status 等于 1）的用户，
    /// 传入关键字时对账号或姓名做模糊匹配（先 Trim，全空白忽略），按 Id 升序最多返回 50 条，
    /// 仅输出 Id、账号、姓名三个字段，供消息发送界面的接收人选择器使用。
    /// </summary>
    public async Task<List<MessageReceiverDto>> GetReceiversAsync(string? keyword)
    {
        var key = keyword?.Trim();
        return await _db.Queryable<SysUser>()
            .Where(x => !x.IsDeleted && x.Status == 1)
            .WhereIF(!string.IsNullOrWhiteSpace(key), x =>
                x.Account.Contains(key!) || x.Name.Contains(key!))
            .OrderBy(x => x.Id)
            .Take(50)
            .Select(x => new MessageReceiverDto
            {
                Id = x.Id,
                Account = x.Account,
                Name = x.Name
            })
            .ToListAsync();
    }

    /// <summary>
    /// 发送站内私信：对接收人 Id 过滤非正数并去重，要求至少一个接收人；逐个校验接收用户在
    /// 当前租户下存在、未删除且启用，任一无效即抛出业务异常；标题与正文 Trim 后均不得为空，
    /// 并通过敏感词服务校验内容合规。校验通过后按接收人各生成一条未读消息
    /// （SourceType 为 direct、记录发送人与发送人名称、回退规则为 senderName 空白时使用 senderAccount），
    /// 批量插入后逐条推送实时通知（仅对已落库消息），最后发布 MessageSentEvent（含标题、接收人数、
    /// 发送人 Id 与发送时间），返回本次生成的接收人消息条数。注意：消息插入、通知推送与事件发布
    /// 不在数据库事务内，通知/事件环节异常会向上抛出但已写入的消息不会回滚。
    /// </summary>
    public async Task<int> SendAsync(SendMessageRequest request, long senderId, string senderAccount, string senderName)
    {
        var receiverIds = (request.ReceiverIds ?? [])
            .Where(x => x > 0)
            .Distinct()
            .ToList();
        if (receiverIds.Count == 0)
        {
            throw new BusinessException("接收用户不能为空");
        }

        // 接收人必须全部为当前租户下启用且未删除用户，避免消息发给无效账号导致无人可读
        var validIds = await _db.Queryable<SysUser>()
            .Where(x => receiverIds.Contains(x.Id) && !x.IsDeleted && x.Status == 1)
            .Select(x => x.Id)
            .ToListAsync();
        if (validIds.Count != receiverIds.Count)
        {
            throw new BusinessException("部分接收用户不存在或已被禁用");
        }

        var title = request.Title.Trim();
        var content = request.Content.Trim();
        if (title.Length == 0 || content.Length == 0)
        {
            throw new BusinessException("消息标题和内容不能为空");
        }

        await _sensitiveWordService.EnsureCleanAsync(title, content);

        // 可选业务对象关联：bizType 与 bizId 须同时提供，并校验当前发送用户对来源业务对象具有访问权限，
        // 避免通过消息发送接口把消息挂接到无权访问的业务单据上。
        var (bizType, bizId) = _bizAssociationService.NormalizeOptionalLink(request.BizType, request.BizId);
        if (bizType is not null && bizId.HasValue)
        {
            await _bizAssociationService.EnsureAccessAsync(bizType, bizId);
        }

        var now = DateTime.Now;
        var sender = string.IsNullOrWhiteSpace(senderName) ? senderAccount : senderName.Trim();
        var messages = receiverIds.Select(receiverId => new SysMessage
        {
            Title = title,
            Content = content,
            Type = request.Type,
            SenderId = senderId,
            SenderName = sender,
            ReceiverId = receiverId,
            IsRead = false,
            SourceType = "direct",
            BizType = bizType,
            BizId = bizId,
            CreateBy = senderAccount,
            CreateTime = now
        }).ToList();

        await _db.Insertable(messages).ExecuteCommandAsync();

        // 每条消息对应独立接收人，需逐一推送在线通知
        foreach (var message in messages)
        {
            await NotifyMessageCreatedAsync(message);
        }

        await _eventBus.PublishAsync(new MessageSentEvent
        {
            Title = title,
            ReceiverCount = messages.Count,
            SenderId = senderId,
            SentTime = now
        });

        return messages.Count;
    }

    /// <summary>
    /// 重新发送历史消息：校验消息归属当前用户（仅允许操作本人名下的消息，防止越权重发），
    /// 并确认原接收用户仍存在且处于启用状态（避免生成无人可读的消息），同时按当前启用敏感词库
    /// 重新校验原标题与正文；通过后复制原消息的标题、内容、类型与接收人生成一条新的未读消息，
    /// 记录 SourceType 为 resend、SourceId 指向原消息 Id，发送人取当前操作者（名称空白时回退账号），
    /// 插入后重新推送实时通知并发布 MessageSentEvent（ReceiverCount 为 1），返回新消息 DTO。
    /// </summary>
    public async Task<MessageDto> ResendAsync(long id, long userId, string currentAccount, string currentName)
    {
        // 仅允许操作当前登录用户名下的历史消息，避免越权重发他人消息
        var original = await FindOwnMessageAsync(id, userId);

        // 重新发送前确认原接收用户未被删除或禁用，避免产生无法消费的消息
        var receiverValid = await _db.Queryable<SysUser>()
            .AnyAsync(x => x.Id == original.ReceiverId && !x.IsDeleted && x.Status == 1);
        if (!receiverValid)
        {
            throw new BusinessException("原接收用户不存在或已被禁用，无法重新发送");
        }

        // 重新校验敏感词，防止原消息内容命中后来新增的敏感词规则
        await _sensitiveWordService.EnsureCleanAsync(original.Title, original.Content);

        var now = DateTime.Now;
        var senderName = string.IsNullOrWhiteSpace(currentName) ? currentAccount : currentName.Trim();
        var copy = new SysMessage
        {
            Title = original.Title,
            Content = original.Content,
            Type = original.Type,
            SenderId = userId,
            SenderName = senderName,
            ReceiverId = original.ReceiverId,
            IsRead = false,
            ReadTime = null,
            SourceType = "resend",
            SourceId = original.Id,
            // 重新发送历史消息时继承原消息的业务对象关联，保持关联查询链路连续。
            BizType = original.BizType,
            BizId = original.BizId,
            CreateBy = currentAccount,
            CreateTime = now
        };
        copy.Id = await _db.Insertable(copy).ExecuteReturnBigIdentityAsync();

        // 会产生新的未读消息，需要同步推送实时通知并记录发送领域事件
        await NotifyMessageCreatedAsync(copy);
        await _eventBus.PublishAsync(new MessageSentEvent
        {
            Title = copy.Title,
            ReceiverCount = 1,
            SenderId = userId,
            SentTime = now
        });

        return ToDto(copy);
    }

    /// <summary>
    /// 推送单条消息创建通知：以消息接收人 Id 为目标，将标题、内容、类型、发送人名称与创建时间
    /// 封装为 MessageCreatedEvent 交给 IRealtimeNotifier，统一发送与重发两条链路的实时事件字段，
    /// 避免两处通知逻辑不一致；本方法仅负责投递实时事件，不修改数据库状态。
    /// </summary>
    private Task NotifyMessageCreatedAsync(SysMessage message)
        => _notifier.NotifyMessageCreatedAsync(message.ReceiverId, new MessageCreatedEvent
        {
            Title = message.Title,
            Content = message.Content,
            Type = message.Type,
            SenderName = message.SenderName,
            CreateTime = message.CreateTime
        });

    /// <summary>
    /// 加载并校验“当前用户名下”的未删除消息：消息不存在或已软删除时抛出 404 业务异常；
    /// 消息存在但接收人不是当前用户 userId 时抛出 403 业务异常“无权操作他人消息”，
    /// 防止已读、删除、重发等个人操作越权访问他人消息。
    /// </summary>
    private async Task<SysMessage> FindOwnMessageAsync(long id, long userId)
    {
        var entity = await _db.Queryable<SysMessage>()
            .Where(x => x.Id == id && !x.IsDeleted)
            .FirstAsync();
        if (entity is null)
        {
            throw new BusinessException("消息不存在或已删除", 404);
        }

        if (entity.ReceiverId != userId)
        {
            throw new BusinessException("无权操作他人消息", 403);
        }

        return entity;
    }

    /// <summary>
    /// 将站内消息实体映射为 MessageDto，输出标题、正文、类型、收发双方、已读状态与阅读时间、
    /// 来源类型/来源 Id 及创建时间等接口字段。
    /// </summary>
    private static MessageDto ToDto(SysMessage x) => new()
    {
        Id = x.Id,
        Title = x.Title,
        Content = x.Content,
        Type = x.Type,
        SenderId = x.SenderId,
        SenderName = x.SenderName,
        ReceiverId = x.ReceiverId,
        IsRead = x.IsRead,
        ReadTime = x.ReadTime,
        SourceType = x.SourceType,
        SourceId = x.SourceId,
        BizType = x.BizType,
        BizId = x.BizId,
        CreateTime = x.CreateTime
    };
}
