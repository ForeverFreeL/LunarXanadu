// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/SystemManagement/FormDataBizObjectResolver.cs
// 主要职责：实现在线表单提交数据（form_data）的业务对象解析器：加载未删除表单数据及所属表单名称，
//           按表单数据接口数据范围校验当前用户访问权限，并汇总关联审批实例的审批状态作为业务状态；
//           供通用业务关联服务聚合查询其关联审批、附件、支付订单与消息。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;
using LunarXanadu.Application.Services.Framework.Auth;

namespace LunarXanadu.Application.Services.Framework.SystemManagement;

/// <summary>
/// 在线表单提交数据业务对象解析器：负责 form_data 类型来源对象的加载与访问控制。
/// 表单数据继承 BusinessEntityBase，访问控制复用角色数据范围（与表单数据列表口径一致，
/// 支持 system:form:data 接口级覆盖）；状态取自其自动关联的审批实例，未关联审批时状态为 -1（已提交）。
/// </summary>
public class FormDataBizObjectResolver : IBizObjectResolver
{
    /// <summary>SqlSugar 数据库客户端：读取表单数据、表单定义与关联审批实例。</summary>
    private readonly ISqlSugarClient _db;
    /// <summary>数据权限服务：按当前用户启用角色计算创建人/创建机构可见范围。</summary>
    private readonly DataScopeService _dataScopeService;
    /// <summary>审批参与关系服务：数据范围不覆盖时，放行关联审批实例的申请人与审批任务处理人读取来源单据。</summary>
    private readonly ApprovalParticipationService _approvalParticipationService;

    /// <summary>
    /// 注入数据库客户端、数据权限服务与审批参与关系服务，用于加载表单数据并执行数据权限或审批参与权限校验。
    /// </summary>
    public FormDataBizObjectResolver(
        ISqlSugarClient db,
        DataScopeService dataScopeService,
        ApprovalParticipationService approvalParticipationService)
    {
        _db = db;
        _dataScopeService = dataScopeService;
        _approvalParticipationService = approvalParticipationService;
    }

    /// <summary>该解析器负责的业务对象类型标识：在线表单提交数据。</summary>
    public string BizType => BizAssociationService.FormDataBizType;

    /// <summary>
    /// 加载指定表单提交数据并校验当前用户数据权限：记录不存在或已删除返回 null；
    /// 角色数据范围不包含该记录创建人或创建机构快照时抛出 403 业务异常；
    /// 通过后读取表单定义名称与关联审批实例状态，组装业务对象摘要。
    /// </summary>
    /// <param name="bizId">表单提交数据主键。</param>
    /// <param name="userId">当前登录用户主键。</param>
    /// <returns>可访问时返回表单数据摘要，不存在时返回 null。</returns>
    public async Task<BizAssociationDto?> ResolveAccessibleAsync(long bizId, long userId)
    {
        var entity = await _db.Queryable<SysFormData>()
            .Where(x => x.Id == bizId && !x.IsDeleted)
            .FirstAsync();
        if (entity is null)
        {
            return null;
        }

        // 与表单数据列表使用同一接口数据范围编码，保证角色接口覆盖后列表与关联查询权限口径一致；
        // 非数据范围内用户若是该表单数据关联审批实例的申请人或审批人，仍允许读取来源单据用于审批处理与追溯。
        var scope = await _dataScopeService.GetUserScopeAsync(userId, DataScopeApiCatalog.FormDataList);
        if (!scope.CanAccess(entity, userId)
            && !await _approvalParticipationService.HasParticipationAsync(BizType, bizId, userId))
        {
            throw new BusinessException("无权访问该业务数据", 403);
        }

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
            BizType = BizType,
            BizId = bizId,
            Title = string.IsNullOrWhiteSpace(form?.Name) ? $"表单数据 #{bizId}" : $"{form.Name} #{bizId}",
            Status = approvalStatus,
            StatusText = approval is null ? "已提交" : BizAssociationService.ApprovalStatusText(approval.Status),
            CreateBy = entity.CreateBy,
            CreatorId = entity.CreatorId,
            CreatorOrgId = entity.CreatorOrgId,
            CreateTime = entity.CreateTime,
            DataJson = entity.DataJson
        };
    }
}
