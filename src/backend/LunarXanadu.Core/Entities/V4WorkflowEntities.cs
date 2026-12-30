// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Entities/V4WorkflowEntities.cs（核心领域模型、DTO、通用配置与抽象接口）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using SqlSugar;

namespace LunarXanadu.Core.Entities;

/// <summary>审批流程定义。</summary>
[SugarTable("sys_approval_flow")]
public class SysApprovalFlow : EntityBase
{
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 128, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Code 属性：编码
    /// </summary>
    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// Description 属性：描述
    /// </summary>
    [SugarColumn(ColumnName = "description", Length = 500, IsNullable = true)]
    public string? Description { get; set; }

    /// <summary>节点 JSON 数组：name、mode(any/all)、approvers(userId[])、cc(userId[])。</summary>
    [SugarColumn(ColumnName = "nodes_json", ColumnDataType = "TEXT", IsNullable = false)]
    public string NodesJson { get; set; } = "[]";

    /// <summary>
    /// Status 属性：状态
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;
}

/// <summary>审批申请实例。</summary>
[SugarTable("sys_approval_instance")]
public class SysApprovalInstance : EntityBase
{
    /// <summary>
    /// FlowId 属性：流程编号
    /// </summary>
    [SugarColumn(ColumnName = "flow_id", IsNullable = false)]
    public long FlowId { get; set; }

    /// <summary>
    /// FlowName 属性：流程名称
    /// </summary>
    [SugarColumn(ColumnName = "flow_name", Length = 128, IsNullable = false)]
    public string FlowName { get; set; } = string.Empty;

    /// <summary>
    /// Title 属性：标题
    /// </summary>
    [SugarColumn(ColumnName = "title", Length = 200, IsNullable = false)]
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// Content 属性：内容
    /// </summary>
    [SugarColumn(ColumnName = "content", Length = 4000, IsNullable = true)]
    public string? Content { get; set; }

    /// <summary>申请变量 JSON，用于节点条件判断。</summary>
    [SugarColumn(ColumnName = "variables_json", ColumnDataType = "TEXT", IsNullable = true)]
    public string? VariablesJson { get; set; }

    /// <summary>0 进行中，1 已通过，2 已驳回，3 已撤回。</summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; }

    /// <summary>
    /// CurrentNode 属性：当前页节点
    /// </summary>
    [SugarColumn(ColumnName = "current_node", IsNullable = false)]
    public int CurrentNode { get; set; }

    /// <summary>
    /// ApplicantId 属性：Applicant 编号
    /// </summary>
    [SugarColumn(ColumnName = "applicant_id", IsNullable = false)]
    public long ApplicantId { get; set; }

    /// <summary>
    /// ApplicantName 属性：Applicant 名称
    /// </summary>
    [SugarColumn(ColumnName = "applicant_name", Length = 64, IsNullable = false)]
    public string ApplicantName { get; set; } = string.Empty;
}

/// <summary>审批任务（节点审批人待办）。</summary>
[SugarTable("sys_approval_task")]
public class SysApprovalTask : EntityBase
{
    /// <summary>
    /// InstanceId 属性：实例编号
    /// </summary>
    [SugarColumn(ColumnName = "instance_id", IsNullable = false)]
    public long InstanceId { get; set; }

    /// <summary>
    /// NodeIndex 属性：节点 Index
    /// </summary>
    [SugarColumn(ColumnName = "node_index", IsNullable = false)]
    public int NodeIndex { get; set; }

    /// <summary>
    /// NodeName 属性：节点名称
    /// </summary>
    [SugarColumn(ColumnName = "node_name", Length = 128, IsNullable = false)]
    public string NodeName { get; set; } = string.Empty;

    /// <summary>
    /// AssigneeId 属性：Assignee 编号
    /// </summary>
    [SugarColumn(ColumnName = "assignee_id", IsNullable = false)]
    public long AssigneeId { get; set; }

    /// <summary>
    /// AssigneeName 属性：Assignee 名称
    /// </summary>
    [SugarColumn(ColumnName = "assignee_name", Length = 64, IsNullable = false)]
    public string AssigneeName { get; set; } = string.Empty;

    /// <summary>0 待处理，1 已通过，2 已驳回，3 已关闭。</summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; }

    /// <summary>
    /// Mode 属性：模式
    /// </summary>
    [SugarColumn(ColumnName = "mode", Length = 16, IsNullable = false)]
    public string Mode { get; set; } = "any";

    /// <summary>
    /// Comment 属性：Comment
    /// </summary>
    [SugarColumn(ColumnName = "comment", Length = 1000, IsNullable = true)]
    public string? Comment { get; set; }

    /// <summary>
    /// HandleTime 属性：处理时间
    /// </summary>
    [SugarColumn(ColumnName = "handle_time", IsNullable = true)]
    public DateTime? HandleTime { get; set; }
}

/// <summary>审批流转记录。</summary>
[SugarTable("sys_approval_record")]
public class SysApprovalRecord : EntityBase
{
    /// <summary>
    /// InstanceId 属性：实例编号
    /// </summary>
    [SugarColumn(ColumnName = "instance_id", IsNullable = false)]
    public long InstanceId { get; set; }

    /// <summary>
    /// NodeIndex 属性：节点 Index
    /// </summary>
    [SugarColumn(ColumnName = "node_index", IsNullable = false)]
    public int NodeIndex { get; set; }

    /// <summary>
    /// NodeName 属性：节点名称
    /// </summary>
    [SugarColumn(ColumnName = "node_name", Length = 128, IsNullable = false)]
    public string NodeName { get; set; } = string.Empty;

    /// <summary>
    /// OperatorId 属性：Operator 编号
    /// </summary>
    [SugarColumn(ColumnName = "operator_id", IsNullable = false)]
    public long OperatorId { get; set; }

    /// <summary>
    /// OperatorName 属性：Operator 名称
    /// </summary>
    [SugarColumn(ColumnName = "operator_name", Length = 64, IsNullable = false)]
    public string OperatorName { get; set; } = string.Empty;

    /// <summary>submit / approve / reject / withdraw / cc。</summary>
    [SugarColumn(ColumnName = "action", Length = 32, IsNullable = false)]
    public string Action { get; set; } = string.Empty;

    /// <summary>
    /// Comment 属性：Comment
    /// </summary>
    [SugarColumn(ColumnName = "comment", Length = 1000, IsNullable = true)]
    public string? Comment { get; set; }

    /// <summary>
    /// ActionTime 属性：动作时间
    /// </summary>
    [SugarColumn(ColumnName = "action_time", IsNullable = false)]
    public DateTime ActionTime { get; set; } = DateTime.Now;
}

/// <summary>在线表单定义。</summary>
[SugarTable("sys_form_def")]
public class SysFormDef : EntityBase
{
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 128, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Code 属性：编码
    /// </summary>
    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// Description 属性：描述
    /// </summary>
    [SugarColumn(ColumnName = "description", Length = 500, IsNullable = true)]
    public string? Description { get; set; }

    /// <summary>字段定义 JSON 数组：key、label、type、required、options。</summary>
    [SugarColumn(ColumnName = "schema_json", ColumnDataType = "TEXT", IsNullable = false)]
    public string SchemaJson { get; set; } = "[]";

    /// <summary>
    /// Status 属性：状态
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;
}

/// <summary>在线表单提交数据。</summary>
[SugarTable("sys_form_data")]
public class SysFormData : EntityBase
{
    /// <summary>
    /// FormId 属性：表单数据编号
    /// </summary>
    [SugarColumn(ColumnName = "form_id", IsNullable = false)]
    public long FormId { get; set; }

    /// <summary>
    /// FormCode 属性：表单数据编码
    /// </summary>
    [SugarColumn(ColumnName = "form_code", Length = 64, IsNullable = false)]
    public string FormCode { get; set; } = string.Empty;

    /// <summary>
    /// DataJson 属性：数据 json
    /// </summary>
    [SugarColumn(ColumnName = "data_json", ColumnDataType = "TEXT", IsNullable = false)]
    public string DataJson { get; set; } = "{}";

    /// <summary>
    /// SubmitBy 属性：Submit 按
    /// </summary>
    [SugarColumn(ColumnName = "submit_by", Length = 64, IsNullable = false)]
    public string SubmitBy { get; set; } = string.Empty;

    /// <summary>
    /// SubmitTime 属性：Submit 时间
    /// </summary>
    [SugarColumn(ColumnName = "submit_time", IsNullable = false)]
    public DateTime SubmitTime { get; set; } = DateTime.Now;
}
