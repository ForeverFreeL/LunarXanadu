// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/SystemManagement/PayOrderBizObjectResolver.cs
// 主要职责：实现支付订单（pay_order）的业务对象解析器：加载未删除支付订单，
//           按支付订单接口数据范围校验当前用户访问权限，并组装标题、支付状态与创建人快照摘要；
//           供通用业务关联服务聚合查询支付订单关联的审批、附件、消息等数据。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;
using LunarXanadu.Application.Services.Framework.Auth;

namespace LunarXanadu.Application.Services.Framework.SystemManagement;

/// <summary>
/// 支付订单业务对象解析器：负责 pay_order 类型来源对象的加载与访问控制。
/// 支付订单继承 BusinessEntityBase，访问控制复用角色数据范围（支持 pay:order:list 接口级覆盖），
/// 状态映射为待支付/已支付/已退款/已关闭中文文本。
/// </summary>
public class PayOrderBizObjectResolver : IBizObjectResolver
{
    /// <summary>SqlSugar 数据库客户端：读取支付订单记录。</summary>
    private readonly ISqlSugarClient _db;
    /// <summary>数据权限服务：按当前用户启用角色计算创建人/创建机构可见范围。</summary>
    private readonly DataScopeService _dataScopeService;
    /// <summary>审批参与关系服务：数据范围不覆盖时，放行关联审批实例的申请人与审批任务处理人读取来源订单。</summary>
    private readonly ApprovalParticipationService _approvalParticipationService;

    /// <summary>
    /// 注入数据库客户端、数据权限服务与审批参与关系服务，用于加载支付订单并执行数据权限或审批参与权限校验。
    /// </summary>
    public PayOrderBizObjectResolver(
        ISqlSugarClient db,
        DataScopeService dataScopeService,
        ApprovalParticipationService approvalParticipationService)
    {
        _db = db;
        _dataScopeService = dataScopeService;
        _approvalParticipationService = approvalParticipationService;
    }

    /// <summary>该解析器负责的业务对象类型标识：支付订单。</summary>
    public string BizType => BizAssociationService.PayOrderBizType;

    /// <summary>
    /// 加载指定支付订单并校验当前用户数据权限：记录不存在或已删除返回 null；
    /// 角色数据范围不包含该订单创建人或创建机构快照时抛出 403 业务异常；
    /// 通过后返回订单标题、金额状态与创建人快照摘要。
    /// </summary>
    /// <param name="bizId">支付订单主键。</param>
    /// <param name="userId">当前登录用户主键。</param>
    /// <returns>可访问时返回支付订单摘要，不存在时返回 null。</returns>
    public async Task<BizAssociationDto?> ResolveAccessibleAsync(long bizId, long userId)
    {
        var entity = await _db.Queryable<SysPayOrder>()
            .Where(x => x.Id == bizId && !x.IsDeleted)
            .FirstAsync();
        if (entity is null)
        {
            return null;
        }

        // 与支付订单列表/详情使用同一接口数据范围编码，确保角色接口级覆盖后权限判断一致；
        // 非数据范围内用户若是该支付订单关联审批实例的申请人或审批人，仍允许读取来源订单用于审批处理与追溯。
        var scope = await _dataScopeService.GetUserScopeAsync(userId, DataScopeApiCatalog.PayOrderList);
        if (!scope.CanAccess(entity, userId)
            && !await _approvalParticipationService.HasParticipationAsync(BizType, bizId, userId))
        {
            throw new BusinessException("无权访问该业务数据", 403);
        }

        return new BizAssociationDto
        {
            BizType = BizType,
            BizId = bizId,
            Title = entity.Subject,
            Status = entity.Status,
            StatusText = BizAssociationService.PayOrderStatusText(entity.Status),
            CreateBy = entity.CreateBy,
            CreatorId = entity.CreatorId,
            CreatorOrgId = entity.CreatorOrgId,
            CreateTime = entity.CreateTime
        };
    }
}
