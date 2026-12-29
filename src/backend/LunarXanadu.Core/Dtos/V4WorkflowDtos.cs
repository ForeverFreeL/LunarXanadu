using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Core.Dtos;

#region 审批流

public class ApprovalFlowQuery : PagedQuery
{
    public int? Status { get; set; }
}

public class ApprovalFlowDto
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string NodesJson { get; set; } = "[]";
    public int Status { get; set; }
    public string CreateBy { get; set; } = string.Empty;
    public DateTime CreateTime { get; set; }
    public DateTime? UpdateTime { get; set; }
}

public class SaveApprovalFlowRequest
{
    [Required(ErrorMessage = "流程名称不能为空")]
    [StringLength(128, ErrorMessage = "流程名称长度不能超过 128")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "流程编码不能为空")]
    [StringLength(64, ErrorMessage = "流程编码长度不能超过 64")]
    [RegularExpression("^[a-zA-Z0-9_-]+$", ErrorMessage = "流程编码只能包含字母、数字、下划线和短横线")]
    public string Code { get; set; } = string.Empty;

    [StringLength(500, ErrorMessage = "流程说明长度不能超过 500")]
    public string? Description { get; set; }

    [Required(ErrorMessage = "流程节点不能为空")]
    public string NodesJson { get; set; } = "[]";

    [Range(0, 1, ErrorMessage = "状态仅支持 0（停用）或 1（启用）")]
    public int Status { get; set; } = 1;
}

public class ApprovalInstanceQuery : PagedQuery
{
    public int? Status { get; set; }
}

public class ApprovalInstanceDto
{
    public long Id { get; set; }
    public long FlowId { get; set; }
    public string FlowName { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? Content { get; set; }
    public string? VariablesJson { get; set; }
    public int Status { get; set; }
    public int CurrentNode { get; set; }
    public long ApplicantId { get; set; }
    public string ApplicantName { get; set; } = string.Empty;
    public DateTime CreateTime { get; set; }
    public DateTime? UpdateTime { get; set; }
}

public class ApprovalTaskDto
{
    public long Id { get; set; }
    public long InstanceId { get; set; }
    public int NodeIndex { get; set; }
    public string NodeName { get; set; } = string.Empty;
    public long AssigneeId { get; set; }
    public string AssigneeName { get; set; } = string.Empty;
    public int Status { get; set; }
    public string Mode { get; set; } = "any";
    public string? Comment { get; set; }
    public DateTime? HandleTime { get; set; }
    public DateTime CreateTime { get; set; }
    public string InstanceTitle { get; set; } = string.Empty;
    public string FlowName { get; set; } = string.Empty;
    public string ApplicantName { get; set; } = string.Empty;
    public int InstanceStatus { get; set; }
}

public class ApprovalRecordDto
{
    public long Id { get; set; }
    public long InstanceId { get; set; }
    public int NodeIndex { get; set; }
    public string NodeName { get; set; } = string.Empty;
    public long OperatorId { get; set; }
    public string OperatorName { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public string? Comment { get; set; }
    public DateTime ActionTime { get; set; }
}

public class ApprovalDetailDto
{
    public ApprovalInstanceDto Instance { get; set; } = new();
    public List<ApprovalTaskDto> Tasks { get; set; } = [];
    public List<ApprovalRecordDto> Records { get; set; } = [];
}

public class StartApprovalRequest
{
    [Range(1, long.MaxValue, ErrorMessage = "流程不能为空")]
    public long FlowId { get; set; }

    [Required(ErrorMessage = "申请标题不能为空")]
    [StringLength(200, ErrorMessage = "申请标题长度不能超过 200")]
    public string Title { get; set; } = string.Empty;

    [StringLength(4000, ErrorMessage = "申请内容长度不能超过 4000")]
    public string? Content { get; set; }

    /// <summary>可选审批变量 JSON 对象，用于节点条件判断，如 {"days": 5}。</summary>
    [StringLength(4000, ErrorMessage = "申请变量长度不能超过 4000")]
    public string? VariablesJson { get; set; }
}

public class HandleApprovalRequest
{
    public bool Approved { get; set; }

    [StringLength(1000, ErrorMessage = "审批意见长度不能超过 1000")]
    public string? Comment { get; set; }
}

public class TransferTaskRequest
{
    [Range(1, long.MaxValue, ErrorMessage = "目标用户不能为空")]
    public long UserId { get; set; }

    [StringLength(1000, ErrorMessage = "说明长度不能超过 1000")]
    public string? Comment { get; set; }
}

#endregion

#region 在线表单

public class FormDefQuery : PagedQuery
{
    public int? Status { get; set; }
}

public class FormDefDto
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string SchemaJson { get; set; } = "[]";
    public int Status { get; set; }
    public string CreateBy { get; set; } = string.Empty;
    public DateTime CreateTime { get; set; }
    public DateTime? UpdateTime { get; set; }
}

public class SaveFormDefRequest
{
    [Required(ErrorMessage = "表单名称不能为空")]
    [StringLength(128, ErrorMessage = "表单名称长度不能超过 128")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "表单编码不能为空")]
    [StringLength(64, ErrorMessage = "表单编码长度不能超过 64")]
    [RegularExpression("^[a-zA-Z0-9_-]+$", ErrorMessage = "表单编码只能包含字母、数字、下划线和短横线")]
    public string Code { get; set; } = string.Empty;

    [StringLength(500, ErrorMessage = "表单说明长度不能超过 500")]
    public string? Description { get; set; }

    [Required(ErrorMessage = "表单字段定义不能为空")]
    public string SchemaJson { get; set; } = "[]";

    [Range(0, 1, ErrorMessage = "状态仅支持 0（停用）或 1（启用）")]
    public int Status { get; set; } = 1;
}

public class FormFieldDto
{
    public string Key { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string Type { get; set; } = "text";
    public bool Required { get; set; }
    public List<string>? Options { get; set; }
}

public class FormDataQuery : PagedQuery
{
    public long? FormId { get; set; }
}

public class FormDataDto
{
    public long Id { get; set; }
    public long FormId { get; set; }
    public string FormCode { get; set; } = string.Empty;
    public string? FormName { get; set; }
    public string DataJson { get; set; } = "{}";
    public string SubmitBy { get; set; } = string.Empty;
    public DateTime SubmitTime { get; set; }
    public DateTime CreateTime { get; set; }
}

public class SubmitFormDataRequest
{
    [Required(ErrorMessage = "表单数据不能为空")]
    public JsonElement Data { get; set; }
}

#endregion
