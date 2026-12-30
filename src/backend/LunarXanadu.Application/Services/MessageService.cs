// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/MessageService.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

/// <summary>
/// MessageService：应用服务/处理器（src/backend/LunarXanadu.Application/Services/MessageService.cs）
/// </summary>
public class MessageService
{
    private readonly ISqlSugarClient _db;
    private readonly IRealtimeNotifier _notifier;
    private readonly SensitiveWordService _sensitiveWordService;
    private readonly IEventBus _eventBus;

    /// <summary>
    /// 构造函数：初始化 MessageService 实例及其依赖
    /// </summary>
    public MessageService(
        ISqlSugarClient db,
        IRealtimeNotifier notifier,
        SensitiveWordService sensitiveWordService,
        IEventBus eventBus)
    {
        _db = db;
        _notifier = notifier;
        _sensitiveWordService = sensitiveWordService;
        _eventBus = eventBus;
    }

    /// <summary>
    /// 获取 My 分页（MessageService.GetMyPageAsync）
    /// </summary>
    public async Task<PageResult<MessageDto>> GetMyPageAsync(long userId, MyMessageQuery query)
    {
        var keyword = query.Keyword?.Trim();
        RefAsync<int> total = 0;
        var list = await _db.Queryable<SysMessage>()
            .Where(x => !x.IsDeleted && x.ReceiverId == userId)
            .WhereIF(query.IsRead.HasValue, x => x.IsRead == query.IsRead!.Value)
            .WhereIF(query.Type.HasValue, x => x.Type == query.Type!.Value)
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
    /// 获取 Unread 数量（MessageService.GetUnreadCountAsync）
    /// </summary>
    public async Task<int> GetUnreadCountAsync(long userId)
        => await _db.Queryable<SysMessage>()
            .Where(x => !x.IsDeleted && x.ReceiverId == userId && !x.IsRead)
            .CountAsync();

    /// <summary>
    /// Mark 读取（MessageService.MarkReadAsync）
    /// </summary>
    public async Task<MessageDto> MarkReadAsync(long id, long userId)
    {
        var entity = await FindOwnMessageAsync(id, userId);
        if (!entity.IsRead)
        {
            var now = DateTime.Now;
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
    /// Mark 全部读取（MessageService.MarkAllReadAsync）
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
    /// 删除 My 消息（MessageService.DeleteMyMessageAsync）
    /// </summary>
    public async Task DeleteMyMessageAsync(long id, long userId)
    {
        _ = await FindOwnMessageAsync(id, userId);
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
    /// 获取 Receivers（MessageService.GetReceiversAsync）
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
    /// 发送（MessageService.SendAsync）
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
            CreateBy = senderAccount,
            CreateTime = now
        }).ToList();

        await _db.Insertable(messages).ExecuteCommandAsync();

        foreach (var message in messages)
        {
            await _notifier.NotifyMessageCreatedAsync(message.ReceiverId, new MessageCreatedEvent
            {
                Title = message.Title,
                Content = message.Content,
                Type = message.Type,
                SenderName = message.SenderName,
                CreateTime = message.CreateTime
            });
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
    /// 查找 Own 消息（MessageService.FindOwnMessageAsync）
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
    /// 转换为 DTO（MessageService.ToDto）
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
        CreateTime = x.CreateTime
    };
}
