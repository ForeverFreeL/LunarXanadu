using SqlSugar;

namespace LunarXanadu.Core.Entities;

/// <summary>审批流程定义。</summary>
[SugarTable("sys_approval_flow")]
public class SysApprovalFlow : EntityBase
{
    [SugarColumn(ColumnName = "name", Length = 128, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "description", Length = 500, IsNullable = true)]
    public string? Description { get; set; }

    /// <summary>节点 JSON 数组：name、mode(any/all)、approvers(userId[])、cc(userId[])。</summary>
    [SugarColumn(ColumnName = "nodes_json", ColumnDataType = "TEXT", IsNullable = false)]
    public string NodesJson { get; set; } = "[]";

    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;
}

/// <summary>审批申请实例。</summary>
[SugarTable("sys_approval_instance")]
public class SysApprovalInstance : EntityBase
{
    [SugarColumn(ColumnName = "flow_id", IsNullable = false)]
    public long FlowId { get; set; }

    [SugarColumn(ColumnName = "flow_name", Length = 128, IsNullable = false)]
    public string FlowName { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "title", Length = 200, IsNullable = false)]
    public string Title { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "content", Length = 4000, IsNullable = true)]
    public string? Content { get; set; }

    /// <summary>申请变量 JSON，用于节点条件判断。</summary>
    [SugarColumn(ColumnName = "variables_json", ColumnDataType = "TEXT", IsNullable = true)]
    public string? VariablesJson { get; set; }

    /// <summary>0 进行中，1 已通过，2 已驳回，3 已撤回。</summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; }

    [SugarColumn(ColumnName = "current_node", IsNullable = false)]
    public int CurrentNode { get; set; }

    [SugarColumn(ColumnName = "applicant_id", IsNullable = false)]
    public long ApplicantId { get; set; }

    [SugarColumn(ColumnName = "applicant_name", Length = 64, IsNullable = false)]
    public string ApplicantName { get; set; } = string.Empty;
}

/// <summary>审批任务（节点审批人待办）。</summary>
[SugarTable("sys_approval_task")]
public class SysApprovalTask : EntityBase
{
    [SugarColumn(ColumnName = "instance_id", IsNullable = false)]
    public long InstanceId { get; set; }

    [SugarColumn(ColumnName = "node_index", IsNullable = false)]
    public int NodeIndex { get; set; }

    [SugarColumn(ColumnName = "node_name", Length = 128, IsNullable = false)]
    public string NodeName { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "assignee_id", IsNullable = false)]
    public long AssigneeId { get; set; }

    [SugarColumn(ColumnName = "assignee_name", Length = 64, IsNullable = false)]
    public string AssigneeName { get; set; } = string.Empty;

    /// <summary>0 待处理，1 已通过，2 已驳回，3 已关闭。</summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; }

    [SugarColumn(ColumnName = "mode", Length = 16, IsNullable = false)]
    public string Mode { get; set; } = "any";

    [SugarColumn(ColumnName = "comment", Length = 1000, IsNullable = true)]
    public string? Comment { get; set; }

    [SugarColumn(ColumnName = "handle_time", IsNullable = true)]
    public DateTime? HandleTime { get; set; }
}

/// <summary>审批流转记录。</summary>
[SugarTable("sys_approval_record")]
public class SysApprovalRecord : EntityBase
{
    [SugarColumn(ColumnName = "instance_id", IsNullable = false)]
    public long InstanceId { get; set; }

    [SugarColumn(ColumnName = "node_index", IsNullable = false)]
    public int NodeIndex { get; set; }

    [SugarColumn(ColumnName = "node_name", Length = 128, IsNullable = false)]
    public string NodeName { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "operator_id", IsNullable = false)]
    public long OperatorId { get; set; }

    [SugarColumn(ColumnName = "operator_name", Length = 64, IsNullable = false)]
    public string OperatorName { get; set; } = string.Empty;

    /// <summary>submit / approve / reject / withdraw / cc。</summary>
    [SugarColumn(ColumnName = "action", Length = 32, IsNullable = false)]
    public string Action { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "comment", Length = 1000, IsNullable = true)]
    public string? Comment { get; set; }

    [SugarColumn(ColumnName = "action_time", IsNullable = false)]
    public DateTime ActionTime { get; set; } = DateTime.Now;
}

/// <summary>在线表单定义。</summary>
[SugarTable("sys_form_def")]
public class SysFormDef : EntityBase
{
    [SugarColumn(ColumnName = "name", Length = 128, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "description", Length = 500, IsNullable = true)]
    public string? Description { get; set; }

    /// <summary>字段定义 JSON 数组：key、label、type、required、options。</summary>
    [SugarColumn(ColumnName = "schema_json", ColumnDataType = "TEXT", IsNullable = false)]
    public string SchemaJson { get; set; } = "[]";

    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;
}

/// <summary>在线表单提交数据。</summary>
[SugarTable("sys_form_data")]
public class SysFormData : EntityBase
{
    [SugarColumn(ColumnName = "form_id", IsNullable = false)]
    public long FormId { get; set; }

    [SugarColumn(ColumnName = "form_code", Length = 64, IsNullable = false)]
    public string FormCode { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "data_json", ColumnDataType = "TEXT", IsNullable = false)]
    public string DataJson { get; set; } = "{}";

    [SugarColumn(ColumnName = "submit_by", Length = 64, IsNullable = false)]
    public string SubmitBy { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "submit_time", IsNullable = false)]
    public DateTime SubmitTime { get; set; } = DateTime.Now;
}
