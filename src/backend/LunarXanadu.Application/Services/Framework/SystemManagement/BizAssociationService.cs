// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/SystemManagement/BizAssociationService.cs
// 主要职责：基于 biz_type + biz_id 多态关联字段提供通用业务对象访问校验与聚合查询；
//           不建立集中式单据主表，按注册的 IBizObjectResolver 解析来源业务对象（表单数据、支付订单、审批实例、系统公告等），
//           支持按业务对象汇总其关联审批实例、附件、支付订单与站内消息，并对来源业务数据复用对应访问控制规则。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Framework.SystemManagement;

/// <summary>
/// 业务对象关联服务：维护 biz_type 到 IBizObjectResolver 的映射，统一校验当前用户对来源业务对象的访问权限，
/// 并查询其他模块通过 biz_type/biz_id 挂接的审批、附件、支付记录与站内消息。
/// 新增业务对象类型时只需新增一个 IBizObjectResolver 实现，无需修改本服务的类型判断逻辑。
/// </summary>
public class BizAssociationService
{
    /// <summary>在线表单提交数据业务对象类型标识。</summary>
    public const string FormDataBizType = "form_data";
    /// <summary>支付订单业务对象类型标识。</summary>
    public const string PayOrderBizType = "pay_order";
    /// <summary>审批实例业务对象类型标识。</summary>
    public const string ApprovalInstanceBizType = "approval_instance";
    /// <summary>系统公告业务对象类型标识。</summary>
    public const string NoticeBizType = "notice";

    /// <summary>SqlSugar 数据库客户端：用于按关联字段查询审批、附件、支付订单与消息记录。</summary>
    private readonly ISqlSugarClient _db;
    /// <summary>当前登录用户上下文：用于获取当前用户主键及超级管理员标记。</summary>
    private readonly ICurrentUser _currentUser;
    /// <summary>业务对象类型到解析器的映射，由依赖注入传入的全部 IBizObjectResolver 按 BizType 建立。</summary>
    private readonly Dictionary<string, IBizObjectResolver> _resolvers;

    /// <summary>
    /// 注入数据库客户端、当前用户上下文与全部业务对象解析器；
    /// 构建类型到解析器的忽略大小写映射，解析器由约定扫描自动收集，构造时校验 BizType 不重复。
    /// </summary>
    public BizAssociationService(
        ISqlSugarClient db,
        ICurrentUser currentUser,
        IEnumerable<IBizObjectResolver> resolvers)
    {
        _db = db;
        _currentUser = currentUser;
        _resolvers = new Dictionary<string, IBizObjectResolver>(StringComparer.OrdinalIgnoreCase);
        foreach (var resolver in resolvers)
        {
            var bizType = resolver.BizType?.Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(bizType))
            {
                throw new InvalidOperationException("业务对象解析器未声明有效的 BizType");
            }

            if (!_resolvers.TryAdd(bizType, resolver))
            {
                throw new InvalidOperationException($"业务对象类型 {bizType} 存在重复的解析器注册");
            }
        }
    }

    /// <summary>
    /// 校验并规范化可选的业务关联字段：同时为空返回 (null, null) 表示不关联；
    /// 只填写类型或主键、主键小于等于 0、类型长度超过 64 或类型没有注册对应的业务对象解析器时抛出业务异常。
    /// 本方法为实例方法，受支持的类型以当前注入的 IBizObjectResolver 注册集合为准。
    /// </summary>
    /// <param name="bizType">业务对象类型。</param>
    /// <param name="bizId">业务对象主键。</param>
    /// <returns>规范化后的 (类型, 主键)；均未提供时返回 (null, null)。</returns>
    public (string? BizType, long? BizId) NormalizeOptionalLink(string? bizType, long? bizId)
    {
        var type = bizType?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(type) && !bizId.HasValue)
        {
            return (null, null);
        }

        if (string.IsNullOrEmpty(type) || !bizId.HasValue || bizId.Value <= 0)
        {
            throw new BusinessException("业务对象类型和业务对象主键必须同时提供且主键大于 0");
        }

        if (type.Length > 64)
        {
            throw new BusinessException("业务对象类型长度不能超过 64");
        }

        if (!_resolvers.ContainsKey(type))
        {
            throw new BusinessException($"不支持的业务对象类型：{bizType}");
        }

        return (type, bizId.Value);
    }

    /// <summary>
    /// 校验当前登录用户是否有权访问指定业务对象（不返回业务数据），供附件上传、支付下单、消息发送、审批关联等入口复用。
    /// 可选关联均为空时直接通过；否则规范化后交给对应解析器校验，不存在返回 404、越权返回 403。
    /// </summary>
    public async Task EnsureAccessAsync(string? bizType, long? bizId)
    {
        var (type, id) = NormalizeOptionalLink(bizType, bizId);
        if (type is null || !id.HasValue)
        {
            return;
        }

        _ = await ResolveAccessibleAsync(type, id.Value);
    }

    /// <summary>
    /// 查询指定业务对象及其全部多态关联数据：先通过对应解析器校验访问权限并取得对象摘要，
    /// 再汇总关联审批实例、附件、支付订单与站内消息；站内消息对非超级管理员仅返回其作为接收人或发送人的记录。
    /// </summary>
    public async Task<BizAssociationDto> GetAsync(string bizType, long bizId)
    {
        var (type, id) = NormalizeOptionalLink(bizType, bizId);
        if (type is null || !id.HasValue)
        {
            throw new BusinessException("业务对象类型和业务对象主键不能为空");
        }

        var summary = await ResolveAccessibleAsync(type, id.Value);
        // 各类关联数据统一按主键倒序取最近 100 条，避免关联数据量很大时响应体无限膨胀。
        var approvals = await _db.Queryable<SysApprovalInstance>()
            .Where(x => !x.IsDeleted && x.BizType == type && x.BizId == id.Value)
            .OrderBy(x => x.Id, OrderByType.Desc)
            .Take(100)
            .ToListAsync();
        var files = await _db.Queryable<SysFile>()
            .Where(x => !x.IsDeleted && x.BizType == type && x.BizId == id.Value)
            .OrderBy(x => x.Id, OrderByType.Desc)
            .Take(100)
            .ToListAsync();
        var orders = await _db.Queryable<SysPayOrder>()
            .Where(x => !x.IsDeleted && x.BizType == type && x.BizId == id.Value)
            .OrderBy(x => x.Id, OrderByType.Desc)
            .Take(100)
            .ToListAsync();
        var prints = await _db.Queryable<SysPrintRecord>()
            .Where(x => !x.IsDeleted && x.BizType == type && x.BizId == id.Value)
            .OrderBy(x => x.Id, OrderByType.Desc)
            .Take(100)
            .ToListAsync();

        // 站内消息隐私控制：超级管理员可查看与业务对象关联的全部消息，其他用户只能看到发给自己的或自己发送的消息。
        var currentUserId = _currentUser.RequireUserId();
        var messageQuery = _db.Queryable<SysMessage>()
            .Where(x => !x.IsDeleted && x.BizType == type && x.BizId == id.Value);
        if (!_currentUser.IsSuperAdmin)
        {
            messageQuery = messageQuery.Where(x => x.ReceiverId == currentUserId || x.SenderId == currentUserId);
        }

        var messages = await messageQuery
            .OrderBy(x => x.Id, OrderByType.Desc)
            .Take(100)
            .ToListAsync();
        var receiverMap = new Dictionary<long, string>();
        var receiverIds = messages.Select(x => x.ReceiverId).Distinct().ToList();
        if (receiverIds.Count > 0)
        {
            var receivers = await _db.Queryable<SysUser>()
                .Where(x => receiverIds.Contains(x.Id))
                .Select(x => new { x.Id, x.Account, x.Name })
                .ToListAsync();
            receiverMap = receivers.ToDictionary(
                x => x.Id,
                x => string.IsNullOrWhiteSpace(x.Name) ? x.Account : x.Name);
        }

        summary.Approvals = approvals.Select(x => new BizApprovalRefDto
        {
            Id = x.Id,
            FlowName = x.FlowName,
            Title = x.Title,
            Status = x.Status,
            ApplicantName = x.ApplicantName,
            CreateTime = x.CreateTime
        }).ToList();
        summary.Files = files.Select(ToFileDto).ToList();
        summary.PayOrders = orders.Select(x => new BizPayOrderRefDto
        {
            Id = x.Id,
            OutTradeNo = x.OutTradeNo,
            Subject = x.Subject,
            Amount = x.Amount,
            Status = x.Status,
            Channel = x.Channel,
            CreateTime = x.CreateTime
        }).ToList();
        summary.Messages = messages.Select(x => new BizMessageRefDto
        {
            Id = x.Id,
            Title = x.Title,
            Content = x.Content,
            Type = x.Type,
            ReceiverId = x.ReceiverId,
            ReceiverName = receiverMap.TryGetValue(x.ReceiverId, out var name) ? name : string.Empty,
            IsRead = x.IsRead,
            SourceType = x.SourceType,
            CreateTime = x.CreateTime
        }).ToList();
        summary.Prints = prints.Select(x => new BizPrintRefDto
        {
            Id = x.Id,
            TemplateId = x.TemplateId,
            TemplateCode = x.TemplateCode,
            TemplateName = x.TemplateName,
            Format = x.Format,
            CreateBy = x.CreateBy,
            CreatorId = x.CreatorId,
            CreatorOrgId = x.CreatorOrgId,
            CreateTime = x.CreateTime
        }).ToList();
        return summary;
    }

    /// <summary>
    /// 按业务对象类型查找解析器并加载可访问的来源对象：类型无对应解析器时返回 400 业务异常，
    /// 解析结果为 null 时返回 404 业务异常，越权时由解析器抛出 403 业务异常。
    /// </summary>
    private async Task<BizAssociationDto> ResolveAccessibleAsync(string type, long id)
    {
        if (!_resolvers.TryGetValue(type, out var resolver))
        {
            throw new BusinessException($"不支持的业务对象类型：{type}");
        }

        var userId = _currentUser.RequireUserId();
        return await resolver.ResolveAccessibleAsync(id, userId)
            ?? throw new BusinessException("业务对象不存在", 404);
    }

    /// <summary>审批实例状态码转换为中文状态文本。</summary>
    internal static string ApprovalStatusText(int status) => status switch
    {
        0 => "审批中",
        1 => "已通过",
        2 => "已驳回",
        3 => "已撤回",
        _ => "未知"
    };

    /// <summary>支付订单状态码转换为中文状态文本。</summary>
    internal static string PayOrderStatusText(int status) => status switch
    {
        0 => "待支付",
        1 => "已支付",
        2 => "已退款",
        3 => "已关闭",
        _ => "未知"
    };

    /// <summary>将文件实体映射为文件 DTO，供业务关联聚合响应返回。</summary>
    private static FileDto ToFileDto(SysFile x) => new()
    {
        Id = x.Id,
        OriginalName = x.OriginalName,
        Extension = x.Extension,
        Size = x.Size,
        ContentType = x.ContentType,
        Url = x.Url,
        Provider = x.Provider,
        BizType = x.BizType,
        BizId = x.BizId,
        CreateBy = x.CreateBy,
        CreateTime = x.CreateTime
    };
}
