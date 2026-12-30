// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Dtos/V4WorkflowDtos.cs（核心领域模型、DTO、通用配置与抽象接口）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Core.Dtos;

#region 审批流

/// <summary>
/// ApprovalFlowQuery：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4WorkflowDtos.cs）
/// </summary>
public class ApprovalFlowQuery : PagedQuery
{
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int? Status { get; set; }
}

/// <summary>
/// ApprovalFlowDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4WorkflowDtos.cs）
/// </summary>
public class ApprovalFlowDto
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>
    /// Code 属性：编码
    /// </summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>
    /// Description 属性：描述
    /// </summary>
    public string? Description { get; set; }
    /// <summary>
    /// NodesJson 属性：NodesJson
    /// </summary>
    public string NodesJson { get; set; } = "[]";
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int Status { get; set; }
    /// <summary>
    /// CreateBy 属性：创建按
    /// </summary>
    public string CreateBy { get; set; } = string.Empty;
    /// <summary>
    /// CreateTime 属性：创建时间
    /// </summary>
    public DateTime CreateTime { get; set; }
    /// <summary>
    /// UpdateTime 属性：更新时间
    /// </summary>
    public DateTime? UpdateTime { get; set; }
}

/// <summary>
/// SaveApprovalFlowRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4WorkflowDtos.cs）
/// </summary>
public class SaveApprovalFlowRequest
{
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    [Required(ErrorMessage = "流程名称不能为空")]
    [StringLength(128, ErrorMessage = "流程名称长度不能超过 128")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Code 属性：编码
    /// </summary>
    [Required(ErrorMessage = "流程编码不能为空")]
    [StringLength(64, ErrorMessage = "流程编码长度不能超过 64")]
    [RegularExpression("^[a-zA-Z0-9_-]+$", ErrorMessage = "流程编码只能包含字母、数字、下划线和短横线")]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// Description 属性：描述
    /// </summary>
    [StringLength(500, ErrorMessage = "流程说明长度不能超过 500")]
    public string? Description { get; set; }

    /// <summary>
    /// NodesJson 属性：NodesJson
    /// </summary>
    [Required(ErrorMessage = "流程节点不能为空")]
    public string NodesJson { get; set; } = "[]";

    /// <summary>
    /// Status 属性：状态
    /// </summary>
    [Range(0, 1, ErrorMessage = "状态仅支持 0（停用）或 1（启用）")]
    public int Status { get; set; } = 1;
}

/// <summary>
/// ApprovalInstanceQuery：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4WorkflowDtos.cs）
/// </summary>
public class ApprovalInstanceQuery : PagedQuery
{
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int? Status { get; set; }
}

/// <summary>
/// ApprovalInstanceDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4WorkflowDtos.cs）
/// </summary>
public class ApprovalInstanceDto
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// FlowId 属性：流程编号
    /// </summary>
    public long FlowId { get; set; }
    /// <summary>
    /// FlowName 属性：流程名称
    /// </summary>
    public string FlowName { get; set; } = string.Empty;
    /// <summary>
    /// Title 属性：标题
    /// </summary>
    public string Title { get; set; } = string.Empty;
    /// <summary>
    /// Content 属性：内容
    /// </summary>
    public string? Content { get; set; }
    /// <summary>
    /// VariablesJson 属性：VariablesJson
    /// </summary>
    public string? VariablesJson { get; set; }
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int Status { get; set; }
    /// <summary>
    /// CurrentNode 属性：当前页节点
    /// </summary>
    public int CurrentNode { get; set; }
    /// <summary>
    /// ApplicantId 属性：Applicant 编号
    /// </summary>
    public long ApplicantId { get; set; }
    /// <summary>
    /// ApplicantName 属性：Applicant 名称
    /// </summary>
    public string ApplicantName { get; set; } = string.Empty;
    /// <summary>
    /// CreateTime 属性：创建时间
    /// </summary>
    public DateTime CreateTime { get; set; }
    /// <summary>
    /// UpdateTime 属性：更新时间
    /// </summary>
    public DateTime? UpdateTime { get; set; }
}

/// <summary>
/// ApprovalTaskDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4WorkflowDtos.cs）
/// </summary>
public class ApprovalTaskDto
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// InstanceId 属性：实例编号
    /// </summary>
    public long InstanceId { get; set; }
    /// <summary>
    /// NodeIndex 属性：节点 Index
    /// </summary>
    public int NodeIndex { get; set; }
    /// <summary>
    /// NodeName 属性：节点名称
    /// </summary>
    public string NodeName { get; set; } = string.Empty;
    /// <summary>
    /// AssigneeId 属性：Assignee 编号
    /// </summary>
    public long AssigneeId { get; set; }
    /// <summary>
    /// AssigneeName 属性：Assignee 名称
    /// </summary>
    public string AssigneeName { get; set; } = string.Empty;
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int Status { get; set; }
    /// <summary>
    /// Mode 属性：模式
    /// </summary>
    public string Mode { get; set; } = "any";
    /// <summary>
    /// Comment 属性：Comment
    /// </summary>
    public string? Comment { get; set; }
    /// <summary>
    /// HandleTime 属性：处理时间
    /// </summary>
    public DateTime? HandleTime { get; set; }
    /// <summary>
    /// CreateTime 属性：创建时间
    /// </summary>
    public DateTime CreateTime { get; set; }
    /// <summary>
    /// InstanceTitle 属性：实例标题
    /// </summary>
    public string InstanceTitle { get; set; } = string.Empty;
    /// <summary>
    /// FlowName 属性：流程名称
    /// </summary>
    public string FlowName { get; set; } = string.Empty;
    /// <summary>
    /// ApplicantName 属性：Applicant 名称
    /// </summary>
    public string ApplicantName { get; set; } = string.Empty;
    /// <summary>
    /// InstanceStatus 属性：实例状态
    /// </summary>
    public int InstanceStatus { get; set; }
}

/// <summary>
/// ApprovalRecordDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4WorkflowDtos.cs）
/// </summary>
public class ApprovalRecordDto
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// InstanceId 属性：实例编号
    /// </summary>
    public long InstanceId { get; set; }
    /// <summary>
    /// NodeIndex 属性：节点 Index
    /// </summary>
    public int NodeIndex { get; set; }
    /// <summary>
    /// NodeName 属性：节点名称
    /// </summary>
    public string NodeName { get; set; } = string.Empty;
    /// <summary>
    /// OperatorId 属性：Operator 编号
    /// </summary>
    public long OperatorId { get; set; }
    /// <summary>
    /// OperatorName 属性：Operator 名称
    /// </summary>
    public string OperatorName { get; set; } = string.Empty;
    /// <summary>
    /// Action 属性：动作
    /// </summary>
    public string Action { get; set; } = string.Empty;
    /// <summary>
    /// Comment 属性：Comment
    /// </summary>
    public string? Comment { get; set; }
    /// <summary>
    /// ActionTime 属性：动作时间
    /// </summary>
    public DateTime ActionTime { get; set; }
}

/// <summary>
/// ApprovalDetailDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4WorkflowDtos.cs）
/// </summary>
public class ApprovalDetailDto
{
    /// <summary>
    /// Instance 属性：实例
    /// </summary>
    public ApprovalInstanceDto Instance { get; set; } = new();
    /// <summary>
    /// Tasks 属性：任务
    /// </summary>
    public List<ApprovalTaskDto> Tasks { get; set; } = [];
    /// <summary>
    /// Records 属性：记录
    /// </summary>
    public List<ApprovalRecordDto> Records { get; set; } = [];
}

/// <summary>
/// StartApprovalRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4WorkflowDtos.cs）
/// </summary>
public class StartApprovalRequest
{
    /// <summary>
    /// FlowId 属性：流程编号
    /// </summary>
    [Range(1, long.MaxValue, ErrorMessage = "流程不能为空")]
    public long FlowId { get; set; }

    /// <summary>
    /// Title 属性：标题
    /// </summary>
    [Required(ErrorMessage = "申请标题不能为空")]
    [StringLength(200, ErrorMessage = "申请标题长度不能超过 200")]
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// Content 属性：内容
    /// </summary>
    [StringLength(4000, ErrorMessage = "申请内容长度不能超过 4000")]
    public string? Content { get; set; }

    /// <summary>可选审批变量 JSON 对象，用于节点条件判断，如 {"days": 5}。</summary>
    [StringLength(4000, ErrorMessage = "申请变量长度不能超过 4000")]
    public string? VariablesJson { get; set; }
}

/// <summary>
/// HandleApprovalRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4WorkflowDtos.cs）
/// </summary>
public class HandleApprovalRequest
{
    /// <summary>
    /// Approved 属性：Approved
    /// </summary>
    public bool Approved { get; set; }

    /// <summary>
    /// Comment 属性：Comment
    /// </summary>
    [StringLength(1000, ErrorMessage = "审批意见长度不能超过 1000")]
    public string? Comment { get; set; }
}

/// <summary>
/// TransferTaskRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4WorkflowDtos.cs）
/// </summary>
public class TransferTaskRequest
{
    /// <summary>
    /// UserId 属性：用户编号
    /// </summary>
    [Range(1, long.MaxValue, ErrorMessage = "目标用户不能为空")]
    public long UserId { get; set; }

    /// <summary>
    /// Comment 属性：Comment
    /// </summary>
    [StringLength(1000, ErrorMessage = "说明长度不能超过 1000")]
    public string? Comment { get; set; }
}

#endregion

#region 在线表单

/// <summary>
/// FormDefQuery：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4WorkflowDtos.cs）
/// </summary>
public class FormDefQuery : PagedQuery
{
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int? Status { get; set; }
}

/// <summary>
/// FormDefDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4WorkflowDtos.cs）
/// </summary>
public class FormDefDto
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>
    /// Code 属性：编码
    /// </summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>
    /// Description 属性：描述
    /// </summary>
    public string? Description { get; set; }
    /// <summary>
    /// SchemaJson 属性：结构 json
    /// </summary>
    public string SchemaJson { get; set; } = "[]";
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int Status { get; set; }
    /// <summary>
    /// CreateBy 属性：创建按
    /// </summary>
    public string CreateBy { get; set; } = string.Empty;
    /// <summary>
    /// CreateTime 属性：创建时间
    /// </summary>
    public DateTime CreateTime { get; set; }
    /// <summary>
    /// UpdateTime 属性：更新时间
    /// </summary>
    public DateTime? UpdateTime { get; set; }
}

/// <summary>
/// SaveFormDefRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4WorkflowDtos.cs）
/// </summary>
public class SaveFormDefRequest
{
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    [Required(ErrorMessage = "表单名称不能为空")]
    [StringLength(128, ErrorMessage = "表单名称长度不能超过 128")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Code 属性：编码
    /// </summary>
    [Required(ErrorMessage = "表单编码不能为空")]
    [StringLength(64, ErrorMessage = "表单编码长度不能超过 64")]
    [RegularExpression("^[a-zA-Z0-9_-]+$", ErrorMessage = "表单编码只能包含字母、数字、下划线和短横线")]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// Description 属性：描述
    /// </summary>
    [StringLength(500, ErrorMessage = "表单说明长度不能超过 500")]
    public string? Description { get; set; }

    /// <summary>
    /// SchemaJson 属性：结构 json
    /// </summary>
    [Required(ErrorMessage = "表单字段定义不能为空")]
    public string SchemaJson { get; set; } = "[]";

    /// <summary>
    /// Status 属性：状态
    /// </summary>
    [Range(0, 1, ErrorMessage = "状态仅支持 0（停用）或 1（启用）")]
    public int Status { get; set; } = 1;
}

/// <summary>
/// FormFieldDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4WorkflowDtos.cs）
/// </summary>
public class FormFieldDto
{
    /// <summary>
    /// Key 属性：密钥
    /// </summary>
    public string Key { get; set; } = string.Empty;
    /// <summary>
    /// Label 属性：标签
    /// </summary>
    public string Label { get; set; } = string.Empty;
    /// <summary>
    /// Type 属性：类型
    /// </summary>
    public string Type { get; set; } = "text";
    /// <summary>
    /// Required 属性：必填
    /// </summary>
    public bool Required { get; set; }
    /// <summary>
    /// Options 属性：选项列表
    /// </summary>
    public List<string>? Options { get; set; }
}

/// <summary>
/// FormDataQuery：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4WorkflowDtos.cs）
/// </summary>
public class FormDataQuery : PagedQuery
{
    /// <summary>
    /// FormId 属性：表单数据编号
    /// </summary>
    public long? FormId { get; set; }
}

/// <summary>
/// FormDataDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4WorkflowDtos.cs）
/// </summary>
public class FormDataDto
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// FormId 属性：表单数据编号
    /// </summary>
    public long FormId { get; set; }
    /// <summary>
    /// FormCode 属性：表单数据编码
    /// </summary>
    public string FormCode { get; set; } = string.Empty;
    /// <summary>
    /// FormName 属性：表单数据名称
    /// </summary>
    public string? FormName { get; set; }
    /// <summary>
    /// DataJson 属性：数据 json
    /// </summary>
    public string DataJson { get; set; } = "{}";
    /// <summary>
    /// SubmitBy 属性：Submit 按
    /// </summary>
    public string SubmitBy { get; set; } = string.Empty;
    /// <summary>
    /// SubmitTime 属性：Submit 时间
    /// </summary>
    public DateTime SubmitTime { get; set; }
    /// <summary>
    /// CreateTime 属性：创建时间
    /// </summary>
    public DateTime CreateTime { get; set; }
}

/// <summary>
/// SubmitFormDataRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4WorkflowDtos.cs）
/// </summary>
public class SubmitFormDataRequest
{
    /// <summary>
    /// Data 属性：数据
    /// </summary>
    [Required(ErrorMessage = "表单数据不能为空")]
    public JsonElement Data { get; set; }
}

#endregion
