// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/SystemManagement/BizAssociationService.cs
// 主要职责：基于 biz_type + biz_id 多态关联字段提供通用业务对象访问校验与聚合查询，
//           不建立集中式单据主表；支持按业务对象汇总其关联审批实例、附件与支付订单，
//           并对来源业务数据复用数据权限范围进行访问控制。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;
using LunarXanadu.Application.Services.Framework.Auth;

namespace LunarXanadu.Application.Services.Framework.SystemManagement;

/// <summary>
/// 业务对象关联服务：统一解析受支持的业务对象类型（form_data、pay_order、approval_instance），
/// 校验当前用户对来源业务对象的访问权限，并查询其他模块通过 biz_type/biz_id 挂接的审批、附件与支付记录。
/// </summary>
public class BizAssociationService
{
    /// <summary>在线表单提交数据业务对象类型标识。</summary>
    public const string FormDataBizType = "form_data";
    /// <summary>支付订单业务对象类型标识。</summary>
    public const string PayOrderBizType = "pay_order";
    /// <summary>审批实例业务对象类型标识。</summary>
    public const string ApprovalInstanceBizType = "approval_instance";

    /// <summary>SqlSugar 数据库客户端，用于读取来源业务对象及按关联字段查询审批、附件与支付记录。</summary>
    private readonly ISqlSugarClient _db;
    /// <summary>当前登录用户上下文，用于校验当前用户访问业务对象权限与确定创建人。</summary>
    private readonly ICurrentUser _currentUser;
    /// <summary>数据权限服务，用于对表单数据、支付订单计算并校验角色行级数据范围。</summary>
    private readonly DataScopeService _dataScopeService;

    /// <summary>
    /// 注入数据库客户端、当前用户上下文与数据权限服务；所有依赖均由约定扫描自动注册。
    /// </summary>
    public BizAssociationService(ISqlSugarClient db, ICurrentUser currentUser, DataScopeService dataScopeService)
    {
        _db = db;
        _currentUser = currentUser;
        _dataScopeService = dataScopeService;
    }

    /// <summary>
    /// 校验并规范化可选的业务关联字段：同时为空返回 null 表示不关联；
    /// 只填写类型或主键、类型不在支持范围、主键小于等于 0 时抛出业务异常。
    /// </summary>
    /// <param name="bizType">业务对象类型。</param>
    /// <param name="bizId">业务对象主键。</param>
    /// <returns>规范化后的 (类型, 主键)；均未提供时返回 (null, null)。</returns>
    public static (string? BizType, long? BizId) NormalizeOptionalLink(string? bizType, long? bizId)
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

        if (type is not (FormDataBizType or PayOrderBizType or ApprovalInstanceBizType))
        {
            throw new BusinessException($"不支持的业务对象类型：{bizType}");
        }

        if (type.Length > 64)
        {
            throw new BusinessException("业务对象类型长度不能超过 64");
        }

        return (type, bizId.Value);
    }

    /// <summary>
    /// 校验当前登录用户是否有权访问指定业务对象（不返回业务数据），供附件上传、支付下单、审批关联等入口复用。
    /// </summary>
    public async Task EnsureAccessAsync(string? bizType, long? bizId)
    {
        var (type, id) = NormalizeOptionalLink(bizType, bizId);
        if (type is null || !id.HasValue)
        {
            return;
        }

        _ = await LoadAccessibleTargetAsync(type, id.Value);
    }

    /// <summary>
    /// 查询指定业务对象及其全部多态关联数据：先校验访问权限，再汇总关联审批实例、附件与支付订单。
    /// </summary>
    public async Task<BizAssociationDto> GetAsync(string bizType, long bizId)
    {
        var (type, id) = NormalizeOptionalLink(bizType, bizId);
        if (type is null || !id.HasValue)
        {
            throw new BusinessException("业务对象类型和业务对象主键不能为空");
        }

        var summary = await LoadAccessibleTargetAsync(type, id.Value);
        var approvals = await _db.Queryable<SysApprovalInstance>()
            .Where(x => !x.IsDeleted && x.BizType == type && x.BizId == id.Value)
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToListAsync();
        var files = await _db.Queryable<SysFile>()
            .Where(x => !x.IsDeleted && x.BizType == type && x.BizId == id.Value)
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToListAsync();
        var orders = await _db.Queryable<SysPayOrder>()
            .Where(x => !x.IsDeleted && x.BizType == type && x.BizId == id.Value)
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToListAsync();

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
        return summary;
    }

    /// <summary>
    /// 按业务对象类型加载来源记录并执行访问控制：表单数据与支付订单按创建人数据权限校验，
    /// 审批实例按申请人与任务处理人参与关系校验；不存在时返回 404，越权时返回 403。
    /// </summary>
    private async Task<BizAssociationDto> LoadAccessibleTargetAsync(string type, long id)
    {
        var userId = _currentUser.RequireUserId();
        switch (type)
        {
            case FormDataBizType:
            {
                var entity = await _db.Queryable<SysFormData>()
                    .Where(x => x.Id == id && !x.IsDeleted)
                    .FirstAsync() ?? throw new BusinessException("表单提交数据不存在", 404);
                await EnsureScopedAccessAsync(entity, userId);
                var form = await _db.Queryable<SysFormDef>()
                    .Where(x => x.Id == entity.FormId)
                    .Select(x => new { x.Name })
                    .FirstAsync();
                SysApprovalInstance? approval = null;
                if (entity.ApprovalInstanceId.HasValue)
                {
                    approval = await _db.Queryable<SysApprovalInstance>()
                        .Where(x => x.Id == entity.ApprovalInstanceId.Value && !x.IsDeleted)
                        .FirstAsync();
                }

                var approvalStatus = approval?.Status ?? -1;
                return new BizAssociationDto
                {
                    BizType = type,
                    BizId = id,
                    Title = string.IsNullOrWhiteSpace(form?.Name) ? $"表单数据 #{id}" : $"{form.Name} #{id}",
                    Status = approvalStatus,
                    StatusText = approval is null ? "已提交" : ApprovalStatusText(approval.Status),
                    CreateBy = entity.CreateBy,
                    CreatorId = entity.CreatorId,
                    CreatorOrgId = entity.CreatorOrgId,
                    CreateTime = entity.CreateTime,
                    DataJson = entity.DataJson
                };
            }
            case PayOrderBizType:
            {
                var entity = await _db.Queryable<SysPayOrder>()
                    .Where(x => x.Id == id && !x.IsDeleted)
                    .FirstAsync() ?? throw new BusinessException("支付订单不存在", 404);
                await EnsureScopedAccessAsync(entity, userId);
                return new BizAssociationDto
                {
                    BizType = type,
                    BizId = id,
                    Title = entity.Subject,
                    Status = entity.Status,
                    StatusText = PayOrderStatusText(entity.Status),
                    CreateBy = entity.CreateBy,
                    CreatorId = entity.CreatorId,
                    CreatorOrgId = entity.CreatorOrgId,
                    CreateTime = entity.CreateTime
                };
            }
            case ApprovalInstanceBizType:
            {
                var entity = await _db.Queryable<SysApprovalInstance>()
                    .Where(x => x.Id == id && !x.IsDeleted)
                    .FirstAsync() ?? throw new BusinessException("审批实例不存在", 404);
                if (!_currentUser.IsSuperAdmin && entity.ApplicantId != userId)
                {
                    var hasTask = await _db.Queryable<SysApprovalTask>()
                        .AnyAsync(x => x.InstanceId == id && x.AssigneeId == userId && !x.IsDeleted);
                    if (!hasTask)
                    {
                        throw new BusinessException("无权访问该审批实例", 403);
                    }
                }

                return new BizAssociationDto
                {
                    BizType = type,
                    BizId = id,
                    Title = entity.Title,
                    Status = entity.Status,
                    StatusText = ApprovalStatusText(entity.Status),
                    CreateBy = entity.CreateBy,
                    CreatorId = entity.CreatorId,
                    CreatorOrgId = entity.CreatorOrgId,
                    CreateTime = entity.CreateTime
                };
            }
            default:
                throw new BusinessException($"不支持的业务对象类型：{type}");
        }
    }

    /// <summary>按当前用户角色数据范围校验业务实体访问权限，越权时抛出 403 业务异常。</summary>
    private async Task EnsureScopedAccessAsync(BusinessEntityBase entity, long userId)
    {
        var scope = await _dataScopeService.GetUserScopeAsync(userId);
        if (!scope.CanAccess(entity, userId))
        {
            throw new BusinessException("无权访问该业务数据", 403);
        }
    }

    /// <summary>审批实例状态码转换为中文状态文本。</summary>
    private static string ApprovalStatusText(int status) => status switch
    {
        0 => "审批中",
        1 => "已通过",
        2 => "已驳回",
        3 => "已撤回",
        _ => "未知"
    };

    /// <summary>支付订单状态码转换为中文状态文本。</summary>
    private static string PayOrderStatusText(int status) => status switch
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
        CreateBy = x.CreateBy,
        CreateTime = x.CreateTime,
        BizType = x.BizType,
        BizId = x.BizId
    };
}
