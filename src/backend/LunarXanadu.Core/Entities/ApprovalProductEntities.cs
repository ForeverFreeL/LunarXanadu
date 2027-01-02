// ------------------------------------------------------------
// 文件说明：核心实体——审批流产品化增强数据表模型（ApprovalProductEntities.cs）
// 主要职责：定义审批流程发布版本快照 SysApprovalFlowVersion、流程分类 SysApprovalCategory、
//           审批评论 SysApprovalComment 三张表实体，支撑流程版本发布回滚、分类可见范围与评论附件能力。
// ------------------------------------------------------------
using SqlSugar;

namespace LunarXanadu.Core.Entities;

/// <summary>
/// 审批流程发布版本快照（sys_approval_flow_version）。
/// 每次发布或回滚都会生成一条不可变快照，保存流程名称、编码、说明、兼容节点 JSON、图拓扑 JSON 与申请变量定义；
/// 运行中的审批实例按发起时固定的版本号读取对应快照，流程后续发布不影响历史实例流转。
/// </summary>
[SugarTable("sys_approval_flow_version")]
[SugarIndex("ix_sys_approval_flow_version_flow", nameof(FlowId), OrderByType.Asc, nameof(VersionNo), OrderByType.Desc)]
public class SysApprovalFlowVersion : EntityBase
{
    /// <summary>所属审批流程定义主键（SysApprovalFlow.Id）。</summary>
    [SugarColumn(ColumnName = "flow_id", IsNullable = false)]
    public long FlowId { get; set; }

    /// <summary>发布版本号，同一流程内从 1 开始递增且唯一。</summary>
    [SugarColumn(ColumnName = "version_no", IsNullable = false)]
    public int VersionNo { get; set; }

    /// <summary>发布时的流程显示名称快照。</summary>
    [SugarColumn(ColumnName = "name", Length = 128, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>发布时的流程业务编码快照。</summary>
    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    /// <summary>发布时的流程说明快照。</summary>
    [SugarColumn(ColumnName = "description", Length = 500, IsNullable = true)]
    public string? Description { get; set; }

    /// <summary>发布时的兼容审批节点 JSON 快照（TEXT）。</summary>
    [SugarColumn(ColumnName = "nodes_json", ColumnDataType = "TEXT", IsNullable = false)]
    public string NodesJson { get; set; } = "[]";

    /// <summary>发布时的图形化流程拓扑 JSON 快照（TEXT，线性流程为空）。</summary>
    [SugarColumn(ColumnName = "graph_json", ColumnDataType = "TEXT", IsNullable = true)]
    public string? GraphJson { get; set; }

    /// <summary>发布时的申请变量定义 JSON 快照（TEXT）。</summary>
    [SugarColumn(ColumnName = "variable_defs_json", ColumnDataType = "TEXT", IsNullable = true)]
    public string? VariableDefsJson { get; set; }

    /// <summary>发布或回滚说明，最多 500 字符，可为空。</summary>
    [SugarColumn(ColumnName = "change_note", Length = 500, IsNullable = true)]
    public string? ChangeNote { get; set; }

    /// <summary>执行发布或回滚操作的用户账号。</summary>
    [SugarColumn(ColumnName = "publish_by", Length = 64, IsNullable = false)]
    public string PublishBy { get; set; } = "system";

    /// <summary>发布或回滚生成该版本的时间。</summary>
    [SugarColumn(ColumnName = "publish_time", IsNullable = false)]
    public DateTime PublishTime { get; set; } = DateTime.Now;

    /// <summary>是否为当前生效版本：1 是、0 历史版本；同一流程同一时刻仅一条记录为 1。</summary>
    [SugarColumn(ColumnName = "is_current", IsNullable = false)]
    public int IsCurrent { get; set; }
}

/// <summary>
/// 审批流程分类（sys_approval_category）。
/// 用于按财务、人事、通用等维度归类流程，并通过 role_codes_json 控制该分类下启用流程对普通用户的可见范围；
/// 角色编码为空表示全部用户可见。
/// </summary>
[SugarTable("sys_approval_category")]
[SugarIndex("ix_sys_approval_category_code", nameof(Code), OrderByType.Asc)]
public class SysApprovalCategory : EntityBase
{
    /// <summary>分类显示名称，最长 64 字符。</summary>
    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>分类业务编码，在未删除分类中唯一，最长 64 字符。</summary>
    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    /// <summary>分类排序号，数值越小越靠前，默认 0。</summary>
    [SugarColumn(ColumnName = "sort_no", IsNullable = false)]
    public int SortNo { get; set; }

    /// <summary>分类启用状态：1 启用、0 停用；停用分类下流程仅管理员在启用列表可见。</summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    /// <summary>分类可见角色编码 JSON 数组（TEXT），为空数组或 null 表示所有用户可见。</summary>
    [SugarColumn(ColumnName = "role_codes_json", ColumnDataType = "TEXT", IsNullable = true)]
    public string? RoleCodesJson { get; set; }

    /// <summary>分类说明，最多 500 字符，可为空。</summary>
    [SugarColumn(ColumnName = "remark", Length = 500, IsNullable = true)]
    public string? Remark { get; set; }
}

/// <summary>
/// 审批评论（sys_approval_comment）。
/// 审批参与人在审批详情中发表的沟通评论，与系统流转记录分离；可附挂多个已上传文件主键，
/// 查询时校验实例访问权限并补充附件名称与大小信息。
/// </summary>
[SugarTable("sys_approval_comment")]
[SugarIndex("ix_sys_approval_comment_instance", nameof(InstanceId), OrderByType.Asc, nameof(CreateTime), OrderByType.Asc)]
public class SysApprovalComment : EntityBase
{
    /// <summary>所属审批实例主键（SysApprovalInstance.Id）。</summary>
    [SugarColumn(ColumnName = "instance_id", IsNullable = false)]
    public long InstanceId { get; set; }

    /// <summary>发表评论时实例所处节点索引快照。</summary>
    [SugarColumn(ColumnName = "node_index", IsNullable = false)]
    public int NodeIndex { get; set; }

    /// <summary>发表评论时当前节点名称快照，可为空。</summary>
    [SugarColumn(ColumnName = "node_name", Length = 128, IsNullable = true)]
    public string? NodeName { get; set; }

    /// <summary>评论人用户主键。</summary>
    [SugarColumn(ColumnName = "user_id", IsNullable = false)]
    public long UserId { get; set; }

    /// <summary>评论人显示姓名快照，优先姓名，缺失时回退账号。</summary>
    [SugarColumn(ColumnName = "user_name", Length = 64, IsNullable = false)]
    public string UserName { get; set; } = string.Empty;

    /// <summary>评论正文，最长 2000 字符。</summary>
    [SugarColumn(ColumnName = "content", Length = 2000, IsNullable = false)]
    public string Content { get; set; } = string.Empty;

    /// <summary>附件文件主键 JSON 数组（TEXT），例如 [12,15]；为空表示无附件。</summary>
    [SugarColumn(ColumnName = "attachment_ids_json", ColumnDataType = "TEXT", IsNullable = true)]
    public string? AttachmentIdsJson { get; set; }
}

/// <summary>
/// 审批抄送记录（sys_approval_cc）。
/// 节点通过或进入时向抄送人发送消息的同时落库，记录所属实例、节点与抄送用户快照，
/// 用于“抄送我的”独立列表查询与抄送参与人查看审批详情权限判断。
/// </summary>
[SugarTable("sys_approval_cc")]
[SugarIndex("ix_sys_approval_cc_user", nameof(CcUserId), OrderByType.Asc, nameof(CreateTime), OrderByType.Asc)]
[SugarIndex("ix_sys_approval_cc_instance", nameof(InstanceId), OrderByType.Asc, nameof(CcUserId), OrderByType.Asc)]
public class SysApprovalCc : EntityBase
{
    /// <summary>所属审批实例主键（SysApprovalInstance.Id）。</summary>
    [SugarColumn(ColumnName = "instance_id", IsNullable = false)]
    public long InstanceId { get; set; }

    /// <summary>抄送来源节点下标，历史线性流程为节点索引。</summary>
    [SugarColumn(ColumnName = "node_index", IsNullable = false)]
    public int NodeIndex { get; set; }

    /// <summary>抄送来源节点名称快照。</summary>
    [SugarColumn(ColumnName = "node_name", Length = 128, IsNullable = false)]
    public string NodeName { get; set; } = string.Empty;

    /// <summary>抄送接收人用户主键。</summary>
    [SugarColumn(ColumnName = "cc_user_id", IsNullable = false)]
    public long CcUserId { get; set; }

    /// <summary>抄送接收人显示姓名快照。</summary>
    [SugarColumn(ColumnName = "cc_user_name", Length = 64, IsNullable = false)]
    public string CcUserName { get; set; } = string.Empty;
}

/// <summary>
/// 审批委托代理（sys_approval_delegation）。
/// 委托人可在有效时间段内将分配给自己的审批任务转由代理人处理；任务生成时记录委托来源，
/// 代理人在有效期内可直接处理、转交或加签，委托到期后新任务恢复由委托人本人处理。
/// </summary>
[SugarTable("sys_approval_delegation")]
[SugarIndex("ix_sys_approval_delegation_delegator", nameof(DelegatorId), OrderByType.Asc, nameof(Status), OrderByType.Asc, nameof(StartTime), OrderByType.Asc, nameof(EndTime), OrderByType.Asc)]
[SugarIndex("ix_sys_approval_delegation_delegatee", nameof(DelegateeId), OrderByType.Asc, nameof(Status), OrderByType.Asc)]
public class SysApprovalDelegation : EntityBase
{
    /// <summary>委托人用户主键（原审批人）。</summary>
    [SugarColumn(ColumnName = "delegator_id", IsNullable = false)]
    public long DelegatorId { get; set; }

    /// <summary>委托人显示姓名快照。</summary>
    [SugarColumn(ColumnName = "delegator_name", Length = 64, IsNullable = false)]
    public string DelegatorName { get; set; } = string.Empty;

    /// <summary>代理人（受托审批人）用户主键。</summary>
    [SugarColumn(ColumnName = "delegatee_id", IsNullable = false)]
    public long DelegateeId { get; set; }

    /// <summary>代理人显示姓名快照。</summary>
    [SugarColumn(ColumnName = "delegatee_name", Length = 64, IsNullable = false)]
    public string DelegateeName { get; set; } = string.Empty;

    /// <summary>委托生效开始时间。</summary>
    [SugarColumn(ColumnName = "start_time", IsNullable = false)]
    public DateTime StartTime { get; set; }

    /// <summary>委托生效结束时间。</summary>
    [SugarColumn(ColumnName = "end_time", IsNullable = false)]
    public DateTime EndTime { get; set; }

    /// <summary>委托原因或说明，最多 500 字符。</summary>
    [SugarColumn(ColumnName = "reason", Length = 500, IsNullable = true)]
    public string? Reason { get; set; }

    /// <summary>委托启用状态：1 启用、0 停用；停用或删除后不影响已生成任务，仅影响后续新任务分配。</summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;
}
