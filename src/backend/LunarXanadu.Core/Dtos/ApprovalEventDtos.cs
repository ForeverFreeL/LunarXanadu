// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Dtos/ApprovalEventDtos.cs
// 主要职责：定义审批状态变更领域事件模型，在审批自动通过、人工通过/驳回、申请人撤回后由审批服务发布；
//           订阅方（IEventHandler<ApprovalStatusChangedEvent>）可据此推进关联业务单据状态或发送外部通知，
//           使审批模块与表单、支付及其他业务模块解耦联动。
// ------------------------------------------------------------
namespace LunarXanadu.Core.Dtos;

/// <summary>
/// 审批状态变更事件：审批实例状态发生变化并提交后发布（自动通过/人工通过/驳回/撤回）。
/// 事件携带实例主键、流程快照、状态与多态业务关联字段，供业务模块按 bizType/bizId 定位来源业务单据；
/// 事件发布失败只记录告警不阻断审批主流程，订阅方处理器需自行保证幂等（同一状态可能因重试重复投递）。
/// </summary>
public class ApprovalStatusChangedEvent
{
    /// <summary>审批实例主键（SysApprovalInstance.Id）。</summary>
    public long InstanceId { get; set; }

    /// <summary>审批流程定义主键（SysApprovalFlow.Id）。</summary>
    public long FlowId { get; set; }

    /// <summary>审批流程名称快照。</summary>
    public string FlowName { get; set; } = string.Empty;

    /// <summary>审批申请标题。</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>变更后的审批状态：1 已通过、2 已驳回、3 已撤回。</summary>
    public int Status { get; set; }

    /// <summary>关联业务对象类型（例如 form_data），独立审批为 null。</summary>
    public string? BizType { get; set; }

    /// <summary>关联业务对象主键，独立审批为 null。</summary>
    public long? BizId { get; set; }

    /// <summary>申请人用户主键（SysUser.Id）。</summary>
    public long ApplicantId { get; set; }

    /// <summary>触发本次状态变更的操作人用户主键；自动通过时为申请人本人。</summary>
    public long OperatorId { get; set; }

    /// <summary>触发本次状态变更的操作人显示名称。</summary>
    public string OperatorName { get; set; } = string.Empty;

    /// <summary>状态变更发生时间。</summary>
    public DateTime OccurredAt { get; set; }
}
