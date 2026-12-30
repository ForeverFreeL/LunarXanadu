// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/NoticeService.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

/// <summary>
/// NoticeService：应用服务/处理器（src/backend/LunarXanadu.Application/Services/NoticeService.cs）
/// </summary>
public class NoticeService
{
    private readonly ISqlSugarClient _db;
    private readonly IRealtimeNotifier _notifier;
    private readonly SensitiveWordService _sensitiveWordService;
    private readonly IEventBus _eventBus;

    /// <summary>
    /// 构造函数：初始化 NoticeService 实例及其依赖
    /// </summary>
    public NoticeService(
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
    /// 分页查询（NoticeService.GetPageAsync）
    /// </summary>
    public async Task<PageResult<NoticeDto>> GetPageAsync(NoticeQuery query)
    {
        var keyword = query.Keyword?.Trim();
        RefAsync<int> total = 0;
        var list = await _db.Queryable<SysNotice>()
            .Where(x => !x.IsDeleted)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x => x.Title.Contains(keyword!) || x.Content.Contains(keyword!))
            .WhereIF(query.Status.HasValue, x => x.Status == query.Status!.Value)
            .WhereIF(query.Type.HasValue, x => x.Type == query.Type!.Value)
            .OrderBy(x => x.IsPinned, OrderByType.Desc)
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);

        return new PageResult<NoticeDto>
        {
            Items = list.Select(ToDto).ToList(),
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

    /// <summary>
    /// 获取（NoticeService.GetAsync）
    /// </summary>
    public async Task<NoticeDto> GetAsync(long id)
        => ToDto(await FindAsync(id));

    /// <summary>
    /// 创建（NoticeService.CreateAsync）
    /// </summary>
    public async Task<long> CreateAsync(SaveNoticeRequest request, string account)
    {
        await _sensitiveWordService.EnsureCleanAsync(request.Title, request.Content);
        var entity = new SysNotice
        {
            Title = request.Title.Trim(),
            Type = request.Type,
            Content = request.Content.Trim(),
            Status = 0,
            IsPinned = request.IsPinned,
            CreateBy = account,
            CreateTime = DateTime.Now
        };
        return await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
    }

    /// <summary>
    /// 更新（NoticeService.UpdateAsync）
    /// </summary>
    public async Task UpdateAsync(long id, SaveNoticeRequest request, string account)
    {
        var entity = await FindAsync(id);
        if (entity.Status == 1)
        {
            throw new BusinessException("已发布的公告请先关闭后再编辑");
        }

        await _sensitiveWordService.EnsureCleanAsync(request.Title, request.Content);
        entity.Title = request.Title.Trim();
        entity.Type = request.Type;
        entity.Content = request.Content.Trim();
        entity.IsPinned = request.IsPinned;
        entity.UpdateBy = account;
        entity.UpdateTime = DateTime.Now;
        await _db.Updateable(entity).ExecuteCommandAsync();
    }

    /// <summary>
    /// 删除（NoticeService.DeleteAsync）
    /// </summary>
    public async Task DeleteAsync(long id, string account)
    {
        _ = await FindAsync(id);
        await _db.Updateable<SysNotice>()
            .SetColumns(x => new SysNotice
            {
                IsDeleted = true,
                UpdateBy = account,
                UpdateTime = DateTime.Now
            })
            .Where(x => x.Id == id && !x.IsDeleted)
            .ExecuteCommandAsync();
    }

    /// <summary>
    /// 发布（NoticeService.PublishAsync）
    /// </summary>
    public async Task<NoticeDto> PublishAsync(long id, long publisherId, string publisherAccount, string publisherName)
    {
        var entity = await FindAsync(id);
        if (entity.Status == 1)
        {
            throw new BusinessException("该公告已发布，请勿重复操作");
        }

        var now = DateTime.Now;
        var publisher = string.IsNullOrWhiteSpace(publisherName) ? publisherAccount : publisherName.Trim();
        var receiverIds = await _db.Queryable<SysUser>()
            .Where(x => !x.IsDeleted && x.Status == 1)
            .Select(x => x.Id)
            .ToListAsync();

        await _db.Ado.BeginTranAsync();
        try
        {
            entity.Status = 1;
            entity.PublishTime = now;
            entity.PublishBy = publisher;
            entity.UpdateBy = publisherAccount;
            entity.UpdateTime = now;
            await _db.Updateable(entity).ExecuteCommandAsync();

            foreach (var chunk in receiverIds.Chunk(200))
            {
                var messages = chunk.Select(receiverId => new SysMessage
                {
                    Title = entity.Title,
                    Content = entity.Content,
                    Type = 2,
                    SenderId = publisherId,
                    SenderName = publisher,
                    ReceiverId = receiverId,
                    IsRead = false,
                    SourceType = "notice",
                    SourceId = entity.Id,
                    CreateBy = publisherAccount,
                    CreateTime = now
                }).ToList();
                if (messages.Count > 0)
                {
                    await _db.Insertable(messages).ExecuteCommandAsync();
                }
            }

            await _db.Ado.CommitTranAsync();
        }
        catch
        {
            await _db.Ado.RollbackTranAsync();
            throw;
        }

        var publishedEvent = new NoticePublishedEvent
        {
            NoticeId = entity.Id,
            Title = entity.Title,
            Type = entity.Type,
            Content = entity.Content,
            IsPinned = entity.IsPinned,
            PublishTime = now
        };
        await _notifier.NotifyNoticePublishedAsync(publishedEvent);
        await _eventBus.PublishAsync(publishedEvent);

        return ToDto(entity);
    }

    /// <summary>
    /// 关闭（NoticeService.CloseAsync）
    /// </summary>
    public async Task<NoticeDto> CloseAsync(long id, string account)
    {
        var entity = await FindAsync(id);
        if (entity.Status != 1)
        {
            throw new BusinessException("仅已发布的公告可以关闭");
        }

        entity.Status = 2;
        entity.UpdateBy = account;
        entity.UpdateTime = DateTime.Now;
        await _db.Updateable(entity).ExecuteCommandAsync();
        return ToDto(entity);
    }

    /// <summary>
    /// 查找（NoticeService.FindAsync）
    /// </summary>
    private async Task<SysNotice> FindAsync(long id)
    {
        var entity = await _db.Queryable<SysNotice>()
            .Where(x => x.Id == id && !x.IsDeleted)
            .FirstAsync();
        if (entity is null)
        {
            throw new BusinessException("公告不存在或已删除", 404);
        }

        return entity;
    }

    /// <summary>
    /// 转换为 DTO（NoticeService.ToDto）
    /// </summary>
    private static NoticeDto ToDto(SysNotice x) => new()
    {
        Id = x.Id,
        Title = x.Title,
        Type = x.Type,
        Content = x.Content,
        Status = x.Status,
        IsPinned = x.IsPinned,
        PublishTime = x.PublishTime,
        PublishBy = x.PublishBy,
        CreateBy = x.CreateBy,
        CreateTime = x.CreateTime,
        UpdateTime = x.UpdateTime
    };
}
