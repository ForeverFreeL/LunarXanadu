// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/SystemManagement/NoticeService.cs
// 主要职责：负责系统公告/通知（SysNotice）的分页查询、详情、草稿创建、草稿编辑、软删除、
//           发布与关闭；发布时在事务内为全部启用用户批量生成站内消息，并在提交后推送实时通知与领域事件。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Application.Services.Framework.Auth;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Framework.SystemManagement;

/// <summary>
/// 公告应用服务：管理公告生命周期（0 草稿 → 1 已发布 → 2 已关闭）。
/// 标题与正文在保存前统一经过敏感词校验（SensitiveWordService.EnsureCleanAsync），命中即拒绝写入；
/// 已发布公告不可直接编辑，必须先关闭再修改；发布操作以数据库事务保证“公告置为已发布”
/// 与“为所有未删除且启用用户逐条生成站内消息（Type 为 2 公告推送，SourceType 为 notice）”原子完成，
/// 事务提交后再通过 IRealtimeNotifier 推送在线通知并经 IEventBus 发布 NoticePublishedEvent。
/// 公告实体继承 EntityBase，受全局租户过滤器约束。
/// </summary>
public class NoticeService
{
    /// <summary>SqlSugar 数据库访问客户端，用于公告读写、接收用户查询及发布事务控制。</summary>
    private readonly ISqlSugarClient _db;
    /// <summary>实时通知器，发布成功后向在线客户端广播公告已发布事件（NoticePublishedEvent）。</summary>
    private readonly IRealtimeNotifier _notifier;
    /// <summary>敏感词服务，创建/编辑公告时校验标题与正文是否包含启用中的敏感词。</summary>
    private readonly SensitiveWordService _sensitiveWordService;
    /// <summary>领域事件总线，发布成功后广播 NoticePublishedEvent 供审计、统计等订阅方消费。</summary>
    private readonly IEventBus _eventBus;
    /// <summary>数据权限服务：公告按角色数据范围进行创建人/创建机构维度的行级过滤与单条访问校验。</summary>
    private readonly DataScopeService _dataScopeService;
    /// <summary>当前登录用户上下文：提供用户主键用于数据权限范围计算。</summary>
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 注入数据库客户端、实时通知器、敏感词服务、事件总线、数据权限服务与当前登录用户上下文；
    /// 其中敏感词校验在写库前同步拦截，实时通知与事件发布在发布事务提交后执行，公告列表与单条操作受数据权限约束。
    /// </summary>
    public NoticeService(
        ISqlSugarClient db,
        IRealtimeNotifier notifier,
        SensitiveWordService sensitiveWordService,
        IEventBus eventBus,
        DataScopeService dataScopeService,
        ICurrentUser currentUser)
    {
        _db = db;
        _notifier = notifier;
        _sensitiveWordService = sensitiveWordService;
        _eventBus = eventBus;
        _dataScopeService = dataScopeService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 分页查询未删除公告：关键字模糊匹配标题或正文，可按发布状态与公告类型（1 通知/2 公告）筛选，
    /// 结果按置顶优先（IsPinned 降序）、再按 Id 倒序（新公告在前）排列，返回 DTO 分页结果。
    /// </summary>
    public async Task<PageResult<NoticeDto>> GetPageAsync(NoticeQuery query)
    {
        var keyword = query.Keyword?.Trim();
        var userId = _currentUser.RequireUserId();
        // 读取当前角色在公告接口上的生效数据范围（支持角色接口级覆盖），按创建人/创建机构快照过滤公告列表。
        var scope = await _dataScopeService.GetUserScopeAsync(userId, DataScopeApiCatalog.NoticeList);
        RefAsync<int> total = 0;
        var list = await _db.Queryable<SysNotice>()
            .Where(x => !x.IsDeleted)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x => x.Title.Contains(keyword!) || x.Content.Contains(keyword!))
            .WhereIF(query.Status.HasValue, x => x.Status == query.Status!.Value)
            .WhereIF(query.Type.HasValue, x => x.Type == query.Type!.Value)
            // 通用行级数据权限：按创建人主键与创建时机构快照过滤公告，避免跨机构/越权管理他人公告。
            .ApplyDataScope(scope, userId)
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
    /// 按主键查询单条未删除公告详情；公告不存在或已软删除时抛出 404 业务异常。
    /// </summary>
    public async Task<NoticeDto> GetAsync(long id)
        => ToDto(await FindAsync(id));

    /// <summary>
    /// 新建公告草稿：先校验标题与正文不含启用敏感词（命中直接抛出业务异常），
    /// 然后创建状态固定为 0（草稿）的公告记录，标题与正文 Trim 后保存，记录置顶标记、
    /// 创建人与创建时间并返回新公告 Id；草稿不会生成站内消息，需后续调用 PublishAsync 发布。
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
    /// 编辑公告内容：仅允许编辑非已发布状态（草稿或已关闭）的公告，已发布公告需先关闭
    /// 否则抛出“已发布的公告请先关闭后再编辑”；保存前同样执行敏感词校验；
    /// 更新标题（Trim）、类型、正文（Trim）、置顶标记及更新人/更新时间，不改变公告状态与发布信息。
    /// </summary>
    public async Task UpdateAsync(long id, SaveNoticeRequest request, string account)
    {
        var entity = await FindAsync(id);
        // 已发布公告可能已被用户阅读，直接修改正文会造成已读内容与当前内容不一致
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
    /// 软删除公告：先通过 FindAsync 确认公告存在且未删除（不存在抛 404），
    /// 再以条件更新将 IsDeleted 置为 true 并记录更新人与更新时间；不校验发布状态，
    /// 已发布公告也可软删除。删除不会回收此前发布已生成的站内消息。
    /// </summary>
    public async Task DeleteAsync(long id, string account)
    {
        _ = await FindAsync(id);
        if (!DeleteModeContext.UseSoftDelete)
        {
            await _db.Deleteable<SysNotice>().Where(x => x.Id == id).ExecuteCommandAsync();
            return;
        }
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
    /// 发布公告：校验公告存在且未处于已发布状态（重复发布抛业务异常；草稿或已关闭公告均可发布）。
    /// 发布人名称优先取 publisherName，空白时回退为 publisherAccount；接收人为当前租户下全部未删除
    /// 且启用（Status 等于 1）的用户。随后手动开启数据库事务：更新公告状态为 1、记录发布时间与发布人，
    /// 并按每批 200 条分批插入 SysMessage（Type=2 公告推送、SourceType=notice、SourceId 为公告 Id、
    /// 未读、发送人为发布人），全部成功才提交，任一步失败回滚并原样抛出异常。
    /// 事务提交后再构造 NoticePublishedEvent，依次推送实时通知与发布领域事件（这两个后置动作
    /// 不在数据库事务内，失败不会回滚已提交的公告与站内消息），最后返回更新后的公告 DTO。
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
        // 接收范围：当前租户下所有有效且启用的用户；禁用/已删除用户不推送公告消息
        var receiverIds = await _db.Queryable<SysUser>()
            .Where(x => !x.IsDeleted && x.Status == 1)
            .Select(x => x.Id)
            .ToListAsync();

        // 手动事务：公告状态更新与全量站内消息生成必须同时成功，避免“已发布但部分用户无消息”
        await _db.Ado.BeginTranAsync();
        try
        {
            entity.Status = 1;
            entity.PublishTime = now;
            entity.PublishBy = publisher;
            entity.UpdateBy = publisherAccount;
            entity.UpdateTime = now;
            await _db.Updateable(entity).ExecuteCommandAsync();

            // 按 200 条分批插入，控制单条 SQL 参数数量，适配大量用户场景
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
                    // 公告推送消息同时写入多态业务关联，便于按业务对象（notice）聚合查询关联消息与附件。
                    BizType = BizAssociationService.NoticeBizType,
                    BizId = entity.Id,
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

        // 事务提交后再通知在线客户端并广播领域事件，订阅方可安全读取已落库的公告与消息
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
    /// 关闭公告：仅已发布（Status 等于 1）的公告允许关闭，否则抛出业务异常；
    /// 将状态改为 2（已关闭）并记录更新人与更新时间，关闭后该公告可再次编辑或重新发布；
    /// 关闭不会撤回或删除发布时已生成的用户站内消息，也不会发送额外通知。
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
    /// 加载未软删除的公告实体，供详情/编辑/删除/发布/关闭复用；不存在或已软删除时抛出 404 业务异常。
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

        // 详情、编辑、删除、发布与关闭统一复用数据权限校验，越权返回 403。
        var userId = _currentUser.RequireUserId();
        var scope = await _dataScopeService.GetUserScopeAsync(userId, DataScopeApiCatalog.NoticeList);
        if (!scope.CanAccess(entity, userId))
        {
            throw new BusinessException("无权操作该公告", 403);
        }

        return entity;
    }

    /// <summary>
    /// 将公告实体映射为 NoticeDto，输出标题、类型、正文、状态、置顶、发布信息及审计时间字段。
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
