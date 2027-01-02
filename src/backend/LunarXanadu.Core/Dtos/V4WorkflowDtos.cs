// ------------------------------------------------------------
// 协同办公 · 审批流与在线表单 DTO（V4WorkflowDtos.cs）
// 审批流分组（Approval* / SaveApprovalFlowRequest / StartApprovalRequest / HandleApprovalRequest /
// TransferTaskRequest）对应 api/approval 下的流程定义、实例、待办、处理、撤回、转交与加签接口；
// 在线表单分组（Form* / SubmitFormDataRequest）对应 api/system/forms 下的表单定义与数据提交/查询/导出接口；
// 分别由 ApprovalService 与 FormService 使用。
// ------------------------------------------------------------
using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Core.Dtos;

#region 审批流

/// <summary>
/// 审批流程定义分页查询条件（GET api/approval/flows）。继承 PagedQuery 的分页与 Keyword 能力（关键字模糊匹配流程名称、编码或说明），并可按流程状态筛选，结果按编号倒序。
/// </summary>
public class ApprovalFlowQuery : PagedQuery
{
    /// <summary>
    /// 按流程启用状态精确筛选：0 停用、1 启用；为空时不过滤。
    /// </summary>
    public int? Status { get; set; }

    /// <summary>
    /// 按流程分类主键精确筛选，为空时不过滤。
    /// </summary>
    public long? CategoryId { get; set; }

    /// <summary>
    /// 按发布状态筛选：0 草稿、1 已发布、2 有更新未发布；为空时不过滤。
    /// </summary>
    public int? PublishState { get; set; }
}

/// <summary>
/// 审批流程定义响应模型，用于流程定义分页、启用流程清单（GET api/approval/flows/enabled）、流程详情与保存回显。流程以 NodesJson 描述顺序审批节点，节点可配置多人签核方式、审批人、抄送人与条件表达式；流程编码在未删除流程中唯一。
/// </summary>
public class ApprovalFlowDto
{
    /// <summary>
    /// 审批流程主键编号（SysApprovalFlow.Id）。
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// 流程名称，最长 128 个字符；发起申请与待办消息中会展示该名称。
    /// </summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>
    /// 流程业务编码，最长 64 个字符，仅允许字母、数字、下划线和短横线，在未删除流程中唯一，用于流程标识。
    /// </summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>
    /// 流程文字说明，可选，最长 500 个字符。
    /// </summary>
    public string? Description { get; set; }
    /// <summary>
    /// 审批节点配置 JSON 数组，元素字段包括：name（节点名称）、mode（签核方式 any/all/ratio）、approveRatio（比例签核通过比例，0 到 1，默认 0.6）、approvers（审批人用户 Id 列表）、cc（抄送人用户 Id 列表）、condition（可选执行条件，含 field、operator、value，operator 支持 eq/ne/gt/gte/lt/lte/contains/in）；节点数量 1-20 个，且每个节点至少一名审批人。保存时会规范化并校验。
    /// </summary>
    public string NodesJson { get; set; } = "[]";
    /// <summary>
    /// 图形化流程拓扑 JSON（nodes 含 start/approval/condition/parallel/end 节点与画布坐标，edges 含连线条件）；为空表示历史线性流程。
    /// </summary>
    public string GraphJson { get; set; } = "{}";
    /// <summary>
    /// 生效的申请变量定义 JSON 数组：优先返回流程保存的定义；历史无定义流程根据节点条件字段自动推导只读兼容定义。
    /// </summary>
    public string VariableDefsJson { get; set; } = "[]";
    /// <summary>
    /// 流程定义状态：0 停用（不可发起新申请）、1 启用。
    /// </summary>
    public int Status { get; set; }
    /// <summary>流程所属分类主键，可为空表示未分类。</summary>
    public long? CategoryId { get; set; }
    /// <summary>流程表单类型：blank 空白流程、custom 自定义表单、business 业务表单。</summary>
    public string FormType { get; set; } = "blank";
    /// <summary>流程分类名称（列表与发起中心补充展示，未分类为空）。</summary>
    public string? CategoryName { get; set; }
    /// <summary>流程绑定的在线表单主键（仅 formType=custom 时有效）。</summary>
    public long? FormId { get; set; }
    /// <summary>流程绑定的在线表单名称（补充展示）。</summary>
    public string? FormName { get; set; }
    /// <summary>当前已发布版本号，0 表示草稿尚未发布。</summary>
    public int VersionNo { get; set; }
    /// <summary>是否存在未发布修改：0 否、1 是。</summary>
    public int HasUnpublishedChanges { get; set; }
    /// <summary>发布状态：0 草稿、1 已发布、2 有更新未发布。</summary>
    public int PublishState { get; set; }
    /// <summary>
    /// 创建该流程的操作人账号，由服务端写入。
    /// </summary>
    public string CreateBy { get; set; } = string.Empty;
    /// <summary>
    /// 流程定义创建时间，由服务端写入。
    /// </summary>
    public DateTime CreateTime { get; set; }
    /// <summary>
    /// 流程定义最近一次修改时间，未修改时为 null。
    /// </summary>
    public DateTime? UpdateTime { get; set; }
}

/// <summary>
/// 新增或编辑审批流程定义请求体（POST /api/approval/flows 或 PUT /api/approval/flows/{id}）。服务端校验流程编码在未删除流程中唯一，并对 NodesJson 进行 JSON 解析、节点结构、签核方式、条件字段/运算符、用户有效性（存在且启用）等校验，保存时序列化为规范化 JSON。
/// </summary>
public class SaveApprovalFlowRequest
{
    /// <summary>
    /// 流程名称，必填，最长 128 个字符，保存时去除首尾空白。
    /// </summary>
    [Required(ErrorMessage = "流程名称不能为空")]
    [StringLength(128, ErrorMessage = "流程名称长度不能超过 128")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 流程编码，必填，最长 64 个字符，需匹配 ^[a-zA-Z0-9_-]+$（仅字母、数字、下划线和短横线），保存时去除首尾空白，未删除流程内唯一，重复时报错。
    /// </summary>
    [Required(ErrorMessage = "流程编码不能为空")]
    [StringLength(64, ErrorMessage = "流程编码长度不能超过 64")]
    [RegularExpression("^[a-zA-Z0-9_-]+$", ErrorMessage = "流程编码只能包含字母、数字、下划线和短横线")]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 流程说明，可选，最长 500 个字符，保存时去除首尾空白。
    /// </summary>
    [StringLength(500, ErrorMessage = "流程说明长度不能超过 500")]
    public string? Description { get; set; }

    /// <summary>
    /// 审批节点配置 JSON 数组字符串，必填；必须为非空数组且节点数不超过 20，每个节点 name 必填且不超过 128 个字符，mode 仅支持 any（任一审批人通过即可）、all（全部审批人通过）或 ratio（通过人数达到 approveRatio 比例，默认 0.6），approvers 至少 1 人且所有 approvers/cc 用户均需存在、未删除且启用；condition 可选，operator 支持 eq/ne/gt/gte/lt/lte/contains/in，in 的值必须为数组。
    /// </summary>
    [Required(ErrorMessage = "流程节点不能为空")]
    public string NodesJson { get; set; } = "[]";

    /// <summary>
    /// 图形化流程拓扑 JSON 字符串（可选）：传入后保存并启用图流程（支持条件网关、并行网关、审批模式/审批人类型/驳回规则/提醒/抄送/回调）；为空时保持历史线性节点流程或保留既有图配置。
    /// </summary>
    public string? GraphJson { get; set; }

    /// <summary>
    /// 申请变量定义 JSON 数组字符串（可选）：定义手动发起审批时固定展示的变量清单（key、label、type、required、defaultValue、options）；图流程条件字段只能引用已定义变量，为空时保留既有定义。
    /// </summary>
    public string? VariableDefsJson { get; set; }

    /// <summary>
    /// 流程状态：0 停用、1 启用；停用流程不可发起申请。
    /// </summary>
    [Range(0, 1, ErrorMessage = "状态仅支持 0（停用）或 1（启用）")]
    public int Status { get; set; } = 1;

    /// <summary>流程所属分类主键，可为空表示未分类；填写时需为当前租户下已存在且未删除的分类。</summary>
    public long? CategoryId { get; set; }

    /// <summary>流程表单类型：blank 空白流程、custom 自定义表单、business 业务表单；不传默认 blank。</summary>
    [StringLength(32, ErrorMessage = "流程表单类型长度不能超过 32")]
    public string? FormType { get; set; }

    /// <summary>流程绑定的在线表单主键（仅自定义表单类型生效）：填写时需为当前租户下未删除的在线表单。</summary>
    public long? FormId { get; set; }

    /// <summary>
    /// 是否保存为草稿：true 时仅保存工作副本不生成发布版本；false 且状态为启用时自动发布首个版本，兼容原有新建即启用流程的调用方。
    /// </summary>
    public bool SaveAsDraft { get; set; }
}

/// <summary>
/// 审批申请实例分页查询条件，用于“我的申请”（GET api/approval/instances/mine）和“我的待办任务”（GET api/approval/tasks/mine）。继承 PagedQuery 的 Keyword（“我的申请”匹配标题或流程名称，“我的待办”匹配所属实例标题或流程名称）与分页参数，并可按实例状态筛选。
/// </summary>
public class ApprovalInstanceQuery : PagedQuery
{
    /// <summary>
    /// 按审批实例状态精确筛选：0 审批中、1 已通过、2 已驳回、3 已撤回；为空时不过滤。
    /// </summary>
    public int? Status { get; set; }
}

/// <summary>
/// 审批申请实例响应模型，用于发起申请返回、我的申请分页和审批详情中的实例基础信息。记录流程快照名称、申请标题/内容、条件变量、当前节点索引、申请人及审批状态；申请人可撤回、审批人可查看详情。
/// </summary>
public class ApprovalInstanceDto
{
    /// <summary>
    /// 审批实例主键编号（SysApprovalInstance.Id）。
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// 所属审批流程定义主键（SysApprovalFlow.Id）。
    /// </summary>
    public long FlowId { get; set; }
    /// <summary>
    /// 流程名称快照，发起申请时从流程定义复制保存，避免流程改名影响历史申请展示。
    /// </summary>
    public string FlowName { get; set; } = string.Empty;
    /// <summary>
    /// 申请标题，最长 200 个字符，用于列表、待办和消息通知标题。
    /// </summary>
    public string Title { get; set; } = string.Empty;
    /// <summary>
    /// 申请说明/正文，最长 4000 个字符，可为空；也会作为发起节点审批记录的初始意见。
    /// </summary>
    public string? Content { get; set; }
    /// <summary>
    /// 申请变量 JSON 对象字符串（如 {"days": 5}），可为空；用于计算节点 condition 条件是否满足、决定节点是否执行或跳过，键名匹配忽略大小写。
    /// </summary>
    public string? VariablesJson { get; set; }
    /// <summary>
    /// 审批实例状态：0 审批中、1 已通过、2 已驳回、3 已撤回、4 已暂停、5 已取消；仅审批中实例可处理任务、转交、加签或撤回。
    /// </summary>
    public int Status { get; set; }
    /// <summary>发起时固定的流程发布版本号，用于追溯实例执行所依据的流程快照。</summary>
    public int? FlowVersionNo { get; set; }
    /// <summary>
    /// 当前生效节点在流程节点数组中的 0 基索引，用于标识当前所处节点；无满足条件节点而自动通过时保持初始索引 0。
    /// </summary>
    public int CurrentNode { get; set; }
    /// <summary>
    /// 发起申请的用户主键（SysUser.Id）；只有申请人本人可撤回申请，非超级管理员查看详情时需为申请人或任务参与人。
    /// </summary>
    public long ApplicantId { get; set; }
    /// <summary>
    /// 申请人显示名称快照，优先取用户姓名，为空时回退账号。
    /// </summary>
    public string ApplicantName { get; set; } = string.Empty;
    /// <summary>
    /// 申请实例创建时间，由服务端写入。
    /// </summary>
    public DateTime CreateTime { get; set; }
    /// <summary>
    /// 申请实例最近一次状态/节点流转更新时间，未更新时为 null。
    /// </summary>
    public DateTime? UpdateTime { get; set; }
    /// <summary>关联业务对象类型（例如 form_data），独立审批申请时为 null。</summary>
    public string? BizType { get; set; }
    /// <summary>关联业务对象主键，独立审批申请时为 null。</summary>
    public long? BizId { get; set; }
    /// <summary>申请优先级：0 普通、1 紧急、2 特急。</summary>
    public int Priority { get; set; }
    /// <summary>流程分类名称（列表/详情补充展示，未分类为空）。</summary>
    public string? CategoryName { get; set; }
    /// <summary>发起人所属机构名称（发起部门，补充展示）。</summary>
    public string? ApplicantOrgName { get; set; }
    /// <summary>当前步骤：当前待办任务节点名称（多个以顿号连接）；无待办或已结束时为空。</summary>
    public string? CurrentStep { get; set; }
}

/// <summary>
/// 审批任务响应模型，表示某审批节点分配给一位审批人的待办事项；用于“我的待办”分页（GET api/approval/tasks/mine）及审批详情中的任务列表。附带所属实例的标题、流程名称、申请人和实例状态，便于无需二次查询即可渲染待办列表。
/// </summary>
public class ApprovalTaskDto
{
    /// <summary>
    /// 审批任务主键编号（SysApprovalTask.Id），用于处理、转交、加签接口的路径参数。
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// 所属审批实例主键（SysApprovalInstance.Id）。
    /// </summary>
    public long InstanceId { get; set; }
    /// <summary>
    /// 所属审批节点在流程节点数组中的 0 基索引，同一实例同一节点可生成多个审批人任务。
    /// </summary>
    public int NodeIndex { get; set; }
    /// <summary>
    /// 审批节点名称快照，来自流程节点配置的 name。
    /// </summary>
    public string NodeName { get; set; } = string.Empty;
    /// <summary>
    /// 任务当前处理人（审批人）用户主键；只有该用户本人可处理、转交或加签自己的待办任务。
    /// </summary>
    public long AssigneeId { get; set; }
    /// <summary>
    /// 任务处理人显示名称快照，优先取用户姓名，为空时回退账号。
    /// </summary>
    public string AssigneeName { get; set; } = string.Empty;
    /// <summary>
    /// 任务状态：0 待处理、1 已通过、2 已驳回、3 已关闭（流程流转、撤回或驳回时系统自动关闭尚未处理的任务）。
    /// </summary>
    public int Status { get; set; }
    /// <summary>
    /// 所属节点的签核方式：any（任一审批人通过即推进）、all（全部审批人通过后推进）、ratio（通过人数达到比例后推进）；默认 any，加签生成的任务沿用原任务 Mode。
    /// </summary>
    public string Mode { get; set; } = "any";
    /// <summary>
    /// 审批处理意见，最长 1000 个字符；任务关闭时由系统写入自动关闭说明，待处理时为 null。
    /// </summary>
    public string? Comment { get; set; }
    /// <summary>
    /// 任务处理或自动关闭时间；待处理时为 null。
    /// </summary>
    public DateTime? HandleTime { get; set; }
    /// <summary>
    /// 任务创建时间，由服务端写入。
    /// </summary>
    public DateTime CreateTime { get; set; }
    /// <summary>
    /// 所属审批实例的申请标题，仅用于待办列表展示，非任务表持久化字段。
    /// </summary>
    public string InstanceTitle { get; set; } = string.Empty;
    /// <summary>
    /// 所属审批实例的流程名称快照，仅用于待办列表展示。
    /// </summary>
    public string FlowName { get; set; } = string.Empty;
    /// <summary>
    /// 所属审批实例的申请人显示名称快照，仅用于待办列表展示。
    /// </summary>
    public string ApplicantName { get; set; } = string.Empty;
    /// <summary>
    /// 所属审批实例的当前状态（0 审批中、1 已通过、2 已驳回、3 已撤回），用于待办列表提示整体进度。
    /// </summary>
    public int InstanceStatus { get; set; }
    /// <summary>所属审批实例关联的业务对象类型（例如 form_data），独立审批任务为 null。</summary>
    public string? BizType { get; set; }
    /// <summary>所属审批实例关联的业务对象主键，独立审批任务为 null。</summary>
    public long? BizId { get; set; }
    /// <summary>超时截止时间（节点配置超时处理时生成），未配置为 null。</summary>
    public DateTime? Deadline { get; set; }
    /// <summary>超时处理动作：remind 提醒、auto_approve 自动通过、auto_reject 自动驳回；未配置为 null。</summary>
    public string? TimeoutAction { get; set; }
    /// <summary>委托来源原审批人主键，任务由委托代理生成时不为空。</summary>
    public long? DelegateFromId { get; set; }
    /// <summary>委托来源原审批人姓名（代某人审批展示）。</summary>
    public string? DelegateFromName { get; set; }
    /// <summary>所属流程分类名称（补充展示）。</summary>
    public string? CategoryName { get; set; }
    /// <summary>申请人所属机构名称（发起部门，补充展示）。</summary>
    public string? ApplicantOrgName { get; set; }
    /// <summary>所属审批实例申请优先级：0 普通、1 紧急、2 特急。</summary>
    public int Priority { get; set; }
}

/// <summary>
/// 审批操作记录响应模型，按时间顺序记录审批实例的全部流转轨迹（提交、通过、驳回、转交、加签、撤回、条件跳过），用于审批详情页时间线展示。
/// </summary>
public class ApprovalRecordDto
{
    /// <summary>
    /// 审批记录主键编号（SysApprovalRecord.Id）。
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// 所属审批实例主键。
    /// </summary>
    public long InstanceId { get; set; }
    /// <summary>
    /// 操作发生时对应的流程节点 0 基索引；发起/撤回等记录使用 0 或当前节点索引。
    /// </summary>
    public int NodeIndex { get; set; }
    /// <summary>
    /// 节点名称或操作环节名称（如“发起申请”“撤回申请”或流程节点名称）。
    /// </summary>
    public string NodeName { get; set; } = string.Empty;
    /// <summary>
    /// 操作人用户主键；条件跳过等系统自动记录使用 0 表示系统。
    /// </summary>
    public long OperatorId { get; set; }
    /// <summary>
    /// 操作人显示名称（姓名或账号）；系统自动记录为“系统”。
    /// </summary>
    public string OperatorName { get; set; } = string.Empty;
    /// <summary>
    /// 操作类型：submit（提交申请）、approve（通过）、reject（驳回）、transfer（转交）、add_sign（加签）、withdraw（撤回）、skip（条件不满足自动跳过）。
    /// </summary>
    public string Action { get; set; } = string.Empty;
    /// <summary>
    /// 操作说明或审批意见：审批时为审批意见；转交/加签时记录目标用户及附加说明；跳过时记录原因；发起时记录申请内容。
    /// </summary>
    public string? Comment { get; set; }
    /// <summary>
    /// 操作发生时间，由服务端写入；详情中按 ActionTime、Id 升序展示。
    /// </summary>
    public DateTime ActionTime { get; set; }
}

/// <summary>
/// 审批申请详情响应模型（GET api/approval/instances/{id} 以及处理任务返回），聚合实例基础信息、全部审批任务与操作记录时间线；非申请人/非任务参与人且非超级管理员查看会被 403 拒绝。
/// </summary>
public class ApprovalDetailDto
{
    /// <summary>
    /// 审批实例基础信息，包含流程名称、标题、内容、状态、当前节点与申请人等。
    /// </summary>
    public ApprovalInstanceDto Instance { get; set; } = new();
    /// <summary>
    /// 该实例下的全部审批任务（含待处理、已处理与已关闭任务），按节点索引和编号升序排列。
    /// </summary>
    public List<ApprovalTaskDto> Tasks { get; set; } = [];
    /// <summary>
    /// 该实例的全部审批操作记录时间线，按操作时间和编号升序排列。
    /// </summary>
    public List<ApprovalRecordDto> Records { get; set; } = [];
    /// <summary>
    /// 该实例下审批参与人发表的评论列表（含附件摘要），按创建时间与编号升序排列。
    /// </summary>
    public List<ApprovalCommentDto> Comments { get; set; } = [];
    /// <summary>
    /// 当前查看人对应审批节点的字段级权限列表；申请人、超级管理员或未配置权限时为空。
    /// 标记为 hidden 的变量已从实例 VariablesJson 中移除，readonly 的变量仅作只读提示。
    /// </summary>
    public List<ApprovalFieldPermissionDto> FieldPermissions { get; set; } = [];
}

/// <summary>
/// 发起审批申请请求体（POST api/approval/instances）。服务端校验流程存在且启用，解析并规范化申请变量 JSON，按流程节点条件从第一个可执行节点开始创建审批任务，并写入提交记录与待办/抄送消息通知；若无满足条件的节点则自动通过。
/// </summary>
public class StartApprovalRequest
{
    /// <summary>
    /// 发起的审批流程主键，必填且必须大于 0；流程不存在或已停用时会拒绝发起。
    /// </summary>
    [Range(1, long.MaxValue, ErrorMessage = "流程不能为空")]
    public long FlowId { get; set; }

    /// <summary>
    /// 申请标题，必填，最长 200 个字符，保存时去除首尾空白。
    /// </summary>
    [Required(ErrorMessage = "申请标题不能为空")]
    [StringLength(200, ErrorMessage = "申请标题长度不能超过 200")]
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// 申请正文/说明，可选，最长 4000 个字符，保存时去除首尾空白，并作为提交记录的评论内容。
    /// </summary>
    [StringLength(4000, ErrorMessage = "申请内容长度不能超过 4000")]
    public string? Content { get; set; }

    /// <summary>
    /// 可选审批变量 JSON 对象字符串，长度不超过 4000，用于节点 condition 条件判断（如 {"days": 5}）；必须是合法 JSON 对象，服务端会重新序列化保存，空字符串按 null 处理。
    /// </summary>
    [StringLength(4000, ErrorMessage = "申请变量长度不能超过 4000")]
    public string? VariablesJson { get; set; }

    /// <summary>
    /// 可选关联业务对象类型（例如 form_data），与 BizId 同时填写用于关联来源业务单据。
    /// </summary>
    [StringLength(64, ErrorMessage = "业务对象类型长度不能超过 64")]
    public string? BizType { get; set; }

    /// <summary>
    /// 可选关联业务对象主键，与 BizType 同时填写；发起时会校验当前用户对业务对象具有访问权限。
    /// </summary>
    [Range(1, long.MaxValue, ErrorMessage = "业务对象主键必须大于 0")]
    public long? BizId { get; set; }

    /// <summary>申请优先级：0 普通、1 紧急、2 特急，默认 0。</summary>
    [Range(0, 2, ErrorMessage = "申请优先级仅支持 0（普通）、1（紧急）或 2（特急）")]
    public int Priority { get; set; }

    /// <summary>
    /// 发起人自选审批人映射：键为审批节点标识（或节点名称），值为所选审批人用户主键数组；
    /// 流程中存在审批人类型为 initiator_select 的节点时必填对应节点选择。
    /// </summary>
    public Dictionary<string, List<long>>? SelectedApprovers { get; set; }
}

/// <summary>
/// 处理审批任务请求体（POST api/approval/tasks/{id}/handle）。审批人只能处理分配给自己的待处理任务；通过时按节点签核方式判断是否推进下一节点或整单通过，驳回时按签核方式判断是否整单驳回并关闭其它待办。
/// </summary>
public class HandleApprovalRequest
{
    /// <summary>
    /// 审批结论：true 表示通过，false 表示驳回；任务状态相应更新为 1 或 2，并写入 approve/reject 审批记录。
    /// </summary>
    public bool Approved { get; set; }

    /// <summary>
    /// 审批意见，可选，最长 1000 个字符，去除首尾空白后写入任务与审批记录；驳回并通知申请人时会附带展示。
    /// </summary>
    [StringLength(1000, ErrorMessage = "审批意见长度不能超过 1000")]
    public string? Comment { get; set; }
}

/// <summary>
/// 任务转交与加签请求体，同时用于 POST api/approval/tasks/{id}/transfer（转交）与 POST api/approval/tasks/{id}/add-sign（加签）。服务端校验目标用户不能是自己、需为存在且启用的用户，且不能已经是当前节点的待处理审批人。
/// </summary>
public class TransferTaskRequest
{
    /// <summary>
    /// 目标用户主键，必填且必须大于 0；转交时将当前任务的处理人改为该用户（原审批人不再持有该任务），加签时为其新增一条同节点待处理任务。
    /// </summary>
    [Range(1, long.MaxValue, ErrorMessage = "目标用户不能为空")]
    public long UserId { get; set; }

    /// <summary>
    /// 转交/加签说明，可选，最长 1000 个字符；会拼接在审批记录的 Comment 中便于追溯。
    /// </summary>
    [StringLength(1000, ErrorMessage = "说明长度不能超过 1000")]
    public string? Comment { get; set; }
}

/// <summary>
/// 审批流程发布版本快照响应模型，用于版本历史列表与历史版本详情查看。
/// </summary>
public class ApprovalFlowVersionDto
{
    /// <summary>版本快照主键。</summary>
    public long Id { get; set; }
    /// <summary>所属审批流程主键。</summary>
    public long FlowId { get; set; }
    /// <summary>版本号，从 1 开始递增。</summary>
    public int VersionNo { get; set; }
    /// <summary>发布时的流程名称。</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>发布时的流程编码。</summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>发布时的流程说明。</summary>
    public string? Description { get; set; }
    /// <summary>发布时的兼容节点 JSON 快照。</summary>
    public string NodesJson { get; set; } = "[]";
    /// <summary>发布时的图拓扑 JSON 快照。</summary>
    public string GraphJson { get; set; } = "{}";
    /// <summary>发布时的申请变量定义 JSON 快照。</summary>
    public string VariableDefsJson { get; set; } = "[]";
    /// <summary>发布或回滚说明。</summary>
    public string? ChangeNote { get; set; }
    /// <summary>发布人账号。</summary>
    public string PublishBy { get; set; } = string.Empty;
    /// <summary>发布时间。</summary>
    public DateTime PublishTime { get; set; }
    /// <summary>是否为当前生效版本：1 是、0 否。</summary>
    public int IsCurrent { get; set; }
}

/// <summary>
/// 发布审批流程请求体（POST api/approval/flows/{id}/publish）。
/// </summary>
public class PublishApprovalFlowRequest
{
    /// <summary>本次发布变更说明，可选，最长 500 字符。</summary>
    [StringLength(500, ErrorMessage = "变更说明长度不能超过 500")]
    public string? ChangeNote { get; set; }
}

/// <summary>
/// 回滚审批流程到指定历史版本请求体（POST api/approval/flows/{id}/rollback）。
/// 回滚会复制目标版本内容并追加生成新的发布版本，不覆盖历史版本。
/// </summary>
public class RollbackApprovalFlowRequest
{
    /// <summary>回滚目标历史版本号，必须大于 0 且对应版本存在。</summary>
    [Range(1, int.MaxValue, ErrorMessage = "回滚版本号必须大于 0")]
    public int VersionNo { get; set; }

    /// <summary>回滚说明，可选，最长 500 字符。</summary>
    [StringLength(500, ErrorMessage = "回滚说明长度不能超过 500")]
    public string? ChangeNote { get; set; }
}

/// <summary>
/// 审批流程分类响应模型，包含分类名称、编码、排序、启用状态与可见角色范围。
/// </summary>
public class ApprovalCategoryDto
{
    /// <summary>分类主键。</summary>
    public long Id { get; set; }
    /// <summary>分类名称。</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>分类编码。</summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>排序号，越小越靠前。</summary>
    public int SortNo { get; set; }
    /// <summary>启用状态：1 启用、0 停用。</summary>
    public int Status { get; set; }
    /// <summary>可见角色编码列表；为空表示所有用户可见。</summary>
    public List<string> RoleCodes { get; set; } = [];
    /// <summary>分类说明。</summary>
    public string? Remark { get; set; }
    /// <summary>创建时间。</summary>
    public DateTime CreateTime { get; set; }
    /// <summary>更新时间。</summary>
    public DateTime? UpdateTime { get; set; }
}

/// <summary>
/// 新增或编辑审批流程分类请求体。
/// </summary>
public class SaveApprovalCategoryRequest
{
    /// <summary>分类名称，必填，最长 64 字符。</summary>
    [Required(ErrorMessage = "分类名称不能为空")]
    [StringLength(64, ErrorMessage = "分类名称长度不能超过 64")]
    public string Name { get; set; } = string.Empty;
    /// <summary>分类编码，必填，仅允许字母、数字、下划线与短横线，最长 64 字符。</summary>
    [Required(ErrorMessage = "分类编码不能为空")]
    [StringLength(64, ErrorMessage = "分类编码长度不能超过 64")]
    [RegularExpression("^[a-zA-Z0-9_-]+$", ErrorMessage = "分类编码只能包含字母、数字、下划线和短横线")]
    public string Code { get; set; } = string.Empty;
    /// <summary>排序号，默认 0。</summary>
    public int SortNo { get; set; }
    /// <summary>启用状态：1 启用、0 停用，默认 1。</summary>
    [Range(0, 1, ErrorMessage = "状态仅支持 0（停用）或 1（启用）")]
    public int Status { get; set; } = 1;
    /// <summary>可见角色编码列表，为空表示所有用户可见。</summary>
    public List<string>? RoleCodes { get; set; }
    /// <summary>分类说明，可选，最长 500 字符。</summary>
    [StringLength(500, ErrorMessage = "分类说明长度不能超过 500")]
    public string? Remark { get; set; }
}

/// <summary>
/// 审批评论附件摘要，用于评论列表展示附件名称并触发下载。
/// </summary>
public class ApprovalCommentAttachmentDto
{
    /// <summary>文件主键（SysFile.Id）。</summary>
    public long Id { get; set; }
    /// <summary>文件原始名称。</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>文件大小（字节）。</summary>
    public long Size { get; set; }
}

/// <summary>
/// 审批评论响应模型，用于审批详情中的评论列表展示。
/// </summary>
public class ApprovalCommentDto
{
    /// <summary>评论主键。</summary>
    public long Id { get; set; }
    /// <summary>所属审批实例主键。</summary>
    public long InstanceId { get; set; }
    /// <summary>评论人用户主键。</summary>
    public long UserId { get; set; }
    /// <summary>评论人显示姓名。</summary>
    public string UserName { get; set; } = string.Empty;
    /// <summary>评论时所属节点名称。</summary>
    public string? NodeName { get; set; }
    /// <summary>评论正文。</summary>
    public string Content { get; set; } = string.Empty;
    /// <summary>附件文件主键列表。</summary>
    public List<long> AttachmentIds { get; set; } = [];
    /// <summary>附件摘要列表（名称与大小）。</summary>
    public List<ApprovalCommentAttachmentDto> Attachments { get; set; } = [];
    /// <summary>评论创建时间。</summary>
    public DateTime CreateTime { get; set; }
}

/// <summary>
/// 新增审批评论请求体（POST api/approval/instances/{id}/comments）。
/// </summary>
public class AddApprovalCommentRequest
{
    /// <summary>评论正文，必填，最长 2000 字符。</summary>
    [Required(ErrorMessage = "评论内容不能为空")]
    [StringLength(2000, ErrorMessage = "评论内容长度不能超过 2000")]
    public string Content { get; set; } = string.Empty;

    /// <summary>附件文件主键列表，最多 10 个；文件必须已上传且属于当前租户。</summary>
    public List<long>? AttachmentIds { get; set; }
}

/// <summary>
/// 审批节点字段级权限项：控制当前审批节点查看申请变量时的字段可见性。
/// access 支持 hidden（隐藏字段值，不返回给审批人）与 readonly（只读展示并标记）。
/// </summary>
public class ApprovalFieldPermissionDto
{
    /// <summary>申请变量标识（流程申请变量 key）。</summary>
    public string Field { get; set; } = string.Empty;
    /// <summary>权限级别：hidden 隐藏、readonly 只读。</summary>
    public string Access { get; set; } = "readonly";
}

/// <summary>
/// 审批委托代理响应模型，记录委托人与代理人、生效时间段、启用状态与当前是否生效。
/// </summary>
public class ApprovalDelegationDto
{
    /// <summary>委托记录主键。</summary>
    public long Id { get; set; }
    /// <summary>委托人用户主键。</summary>
    public long DelegatorId { get; set; }
    /// <summary>委托人显示姓名。</summary>
    public string DelegatorName { get; set; } = string.Empty;
    /// <summary>代理人用户主键。</summary>
    public long DelegateeId { get; set; }
    /// <summary>代理人显示姓名。</summary>
    public string DelegateeName { get; set; } = string.Empty;
    /// <summary>生效开始时间。</summary>
    public DateTime StartTime { get; set; }
    /// <summary>生效结束时间。</summary>
    public DateTime EndTime { get; set; }
    /// <summary>委托说明。</summary>
    public string? Reason { get; set; }
    /// <summary>启用状态：1 启用、0 停用。</summary>
    public int Status { get; set; }
    /// <summary>当前时间是否处于启用且有效时间段内。</summary>
    public bool IsEffective { get; set; }
    /// <summary>创建时间。</summary>
    public DateTime CreateTime { get; set; }
}

/// <summary>
/// 发起流程中心查询条件：按流程名称/编码关键字、分类与表单类型筛选可见的已发布启用流程。
/// </summary>
public class ApprovalStartCenterQuery
{
    /// <summary>关键字，模糊匹配流程名称、编码或说明。</summary>
    public string? Keyword { get; set; }
    /// <summary>流程分类主键，为空不过滤。</summary>
    public long? CategoryId { get; set; }
    /// <summary>表单类型：blank/custom/business，为空不过滤。</summary>
    public string? FormType { get; set; }
}

/// <summary>
/// 发起流程中心表单类型统计项。
/// </summary>
public class ApprovalFormTypeStatDto
{
    /// <summary>表单类型标识：blank/custom/business。</summary>
    public string FormType { get; set; } = "blank";
    /// <summary>该类型下可见的已发布流程数量。</summary>
    public int Count { get; set; }
}

/// <summary>
/// 发起流程中心响应模型：包含流程总数、已发布数、表单类型统计与可见流程卡片列表。
/// </summary>
public class ApprovalStartCenterDto
{
    /// <summary>可见已发布流程总数。</summary>
    public int Total { get; set; }
    /// <summary>可见已发布流程数（与 Total 口径一致，便于展示“已发布”统计卡片）。</summary>
    public int PublishedCount { get; set; }
    /// <summary>按表单类型分组统计。</summary>
    public List<ApprovalFormTypeStatDto> FormTypeStats { get; set; } = [];
    /// <summary>可见的已发布启用流程卡片数据。</summary>
    public List<ApprovalFlowDto> Flows { get; set; } = [];
}

/// <summary>
/// 抄送我的记录响应模型，用于独立“抄送我的”列表展示。
/// </summary>
public class ApprovalCcDto
{
    /// <summary>抄送记录主键。</summary>
    public long Id { get; set; }
    /// <summary>所属审批实例主键。</summary>
    public long InstanceId { get; set; }
    /// <summary>审批申请标题。</summary>
    public string InstanceTitle { get; set; } = string.Empty;
    /// <summary>流程名称。</summary>
    public string FlowName { get; set; } = string.Empty;
    /// <summary>抄送来源节点名称。</summary>
    public string NodeName { get; set; } = string.Empty;
    /// <summary>申请人姓名。</summary>
    public string ApplicantName { get; set; } = string.Empty;
    /// <summary>审批实例当前状态。</summary>
    public int InstanceStatus { get; set; }
    /// <summary>申请优先级。</summary>
    public int Priority { get; set; }
    /// <summary>抄送时间。</summary>
    public DateTime CreateTime { get; set; }
}

/// <summary>
/// 审批中心统计卡片数据：聚合当前用户发起的申请、待办、已办与抄送数量。
/// </summary>
public class ApprovalOverviewStatsDto
{
    /// <summary>我发起的申请总数。</summary>
    public int StartedTotal { get; set; }
    /// <summary>我发起的进行中申请数（审批中与已暂停）。</summary>
    public int StartedInProgress { get; set; }
    /// <summary>我发起的已结束申请数（通过/驳回/撤回/取消）。</summary>
    public int StartedEnded { get; set; }
    /// <summary>我的待办任务数。</summary>
    public int TodoPending { get; set; }
    /// <summary>我的已超时待办任务数（截止时间早于当前时间）。</summary>
    public int OverdueTodo { get; set; }
    /// <summary>我的已办任务数（已通过/已驳回）。</summary>
    public int DoneHandled { get; set; }
    /// <summary>抄送我的记录数（按去重实例统计）。</summary>
    public int CcTotal { get; set; }
}

/// <summary>
/// 新增或编辑审批委托代理请求体（POST/PUT api/approval/delegations）。
/// </summary>
public class SaveApprovalDelegationRequest
{
    /// <summary>代理人用户主键，必填，不能为当前委托人本人。</summary>
    [Range(1, long.MaxValue, ErrorMessage = "代理人不能为空")]
    public long DelegateeId { get; set; }

    /// <summary>委托生效开始时间，必填。</summary>
    public DateTime StartTime { get; set; }

    /// <summary>委托生效结束时间，必填，必须晚于开始时间。</summary>
    public DateTime EndTime { get; set; }

    /// <summary>委托原因说明，可选，最长 500 字符。</summary>
    [StringLength(500, ErrorMessage = "委托说明长度不能超过 500")]
    public string? Reason { get; set; }

    /// <summary>启用状态：1 启用、0 停用，默认 1。</summary>
    [Range(0, 1, ErrorMessage = "状态仅支持 0（停用）或 1（启用）")]
    public int Status { get; set; } = 1;
}

#endregion

#region 在线表单

/// <summary>
/// 在线表单定义分页查询条件（GET api/system/forms）。继承 PagedQuery 的分页与 Keyword 能力（关键字模糊匹配表单名称、编码或说明），并可按状态筛选，结果按编号倒序。
/// </summary>
public class FormDefQuery : PagedQuery
{
    /// <summary>
    /// 按表单定义状态精确筛选：0 停用、1 启用；为空时不过滤。
    /// </summary>
    public int? Status { get; set; }
}

/// <summary>
/// 在线表单定义响应模型，用于表单定义分页、启用表单清单（GET api/system/forms/enabled）、表单详情与保存回显。表单以 SchemaJson 描述字段集合，提交数据时按字段 Key、类型与必填规则校验；已有提交数据的表单不允许删除，只能停用。
/// </summary>
public class FormDefDto
{
    /// <summary>
    /// 表单定义主键编号（SysFormDef.Id）。
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// 表单显示名称，最长 128 个字符。
    /// </summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>
    /// 表单业务编码，最长 64 个字符，仅允许字母、数字、下划线和短横线，在未删除表单中唯一；同步冗余到提交数据 FormCode 并用于 CSV 导出文件名。
    /// </summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>
    /// 表单说明文字，可选，最长 500 个字符。
    /// </summary>
    public string? Description { get; set; }
    /// <summary>
    /// 表单字段定义 JSON 数组，每个元素对应 FormFieldDto（key 字段标识、label 显示标签、type 控件类型、required 是否必填、options 下拉选项）；空数组表示无字段。服务端在保存和提交时都会校验并规范化该结构。
    /// </summary>
    public string SchemaJson { get; set; } = "[]";
    /// <summary>
    /// 可视化设计器原始配置 JSON（FormCreate 规则数组与表单配置对象），未使用新设计器的旧表单为空。
    /// </summary>
    public string? DesignerJson { get; set; }
    /// <summary>
    /// 表单定义状态：0 停用（不可提交或修改数据）、1 启用。
    /// </summary>
    public int Status { get; set; }
    /// <summary>
    /// 创建该表单的操作人账号，由服务端写入。
    /// </summary>
    public string CreateBy { get; set; } = string.Empty;
    /// <summary>
    /// 表单定义创建时间，由服务端写入。
    /// </summary>
    public DateTime CreateTime { get; set; }
    /// <summary>
    /// 表单定义最近一次修改时间，未修改时为 null。
    /// </summary>
    public DateTime? UpdateTime { get; set; }
    /// <summary>表单提交后自动发起的审批流程主键，为空表示不自动发起审批。</summary>
    public long? ApprovalFlowId { get; set; }
}

/// <summary>
/// 新增或编辑在线表单定义请求体（POST /api/system/forms 或 PUT /api/system/forms/{id}）。服务端校验表单编码在未删除表单中唯一，并对 SchemaJson 做 JSON 解析与字段结构校验（字段 Key 需匹配 ^[a-zA-Z][a-zA-Z0-9_]{1,31}$ 且在表单内唯一等）。
/// </summary>
public class SaveFormDefRequest
{
    /// <summary>
    /// 表单名称，必填，最长 128 个字符，保存时去除首尾空白。
    /// </summary>
    [Required(ErrorMessage = "表单名称不能为空")]
    [StringLength(128, ErrorMessage = "表单名称长度不能超过 128")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 表单编码，必填，最长 64 个字符，需匹配 ^[a-zA-Z0-9_-]+$（仅字母、数字、下划线和短横线），保存时去除首尾空白，未删除表单内唯一，重复时报错。
    /// </summary>
    [Required(ErrorMessage = "表单编码不能为空")]
    [StringLength(64, ErrorMessage = "表单编码长度不能超过 64")]
    [RegularExpression("^[a-zA-Z0-9_-]+$", ErrorMessage = "表单编码只能包含字母、数字、下划线和短横线")]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 表单说明，可选，最长 500 个字符，保存时去除首尾空白。
    /// </summary>
    [StringLength(500, ErrorMessage = "表单说明长度不能超过 500")]
    public string? Description { get; set; }

    /// <summary>
    /// 表单字段定义 JSON 数组字符串，必填；数组元素包含 key（字段标识，须匹配 ^[a-zA-Z][a-zA-Z0-9_]{1,31}$ 且不能重复）、label（显示名称，必填）、type（控件类型，仅支持 text、textarea、number、select、date、switch，默认 text）、required（是否必填）、options（select 类型的选项字符串数组）。服务端会规范化后保存。
    /// </summary>
    [Required(ErrorMessage = "表单字段定义不能为空")]
    public string SchemaJson { get; set; } = "[]";

    /// <summary>
    /// 可视化设计器原始配置 JSON（可选）：对象结构包含 rule（设计器规则数组）与 option（表单配置对象），
    /// 最大 500000 字符；服务端校验 JSON 结构并压缩存储，用于完整保留布局、子表单、校验与联动配置。
    /// </summary>
    [StringLength(500000, ErrorMessage = "设计器配置长度不能超过 500000")]
    public string? DesignerJson { get; set; }

    /// <summary>
    /// 表单状态：0 停用、1 启用，取值范围 0-1，默认 1。
    /// </summary>
    [Range(0, 1, ErrorMessage = "状态仅支持 0（停用）或 1（启用）")]
    public int Status { get; set; } = 1;

    /// <summary>
    /// 可选配置的审批流程主键：表单提交后自动以该流程发起审批并关联表单数据；为空表示只保存提交数据。
    /// </summary>
    public long? ApprovalFlowId { get; set; }
}

/// <summary>
/// 在线表单字段定义项模型，对应 SchemaJson 数组中的单个字段描述；也用于提交数据校验与 CSV 导出时按字段顺序输出表头和值。
/// </summary>
public class FormFieldDto
{
    /// <summary>
    /// 字段标识（提交数据 JSON 的键名），需匹配 ^[a-zA-Z][a-zA-Z0-9_]{1,31}$（字母开头、2-32 位字母/数字/下划线），在所属表单内唯一。
    /// </summary>
    public string Key { get; set; } = string.Empty;
    /// <summary>
    /// 字段显示标签，最长 128 个字符，用于表单渲染、必填提示和 CSV 导出表头。
    /// </summary>
    public string Label { get; set; } = string.Empty;
    /// <summary>
    /// 字段控件类型，仅支持 text（单行文本，默认）、textarea（多行文本）、number（数字）、select（下拉选择）、date（日期文本）、switch（开关，布尔值）；提交数据按该类型校验与存储。
    /// </summary>
    public string Type { get; set; } = "text";
    /// <summary>
    /// 是否必填：true 时提交或编辑数据该字段不能为空（null、空白字符串、空数组均视为空），否则返回业务异常。
    /// </summary>
    public bool Required { get; set; }
    /// <summary>
    /// select 下拉类型的可选值字符串列表，可为空；非 select 类型字段该值可为空。
    /// </summary>
    public List<string>? Options { get; set; }
}

/// <summary>
/// 在线表单提交数据分页查询条件（GET api/system/forms/data 及 CSV 导出接口）。继承 PagedQuery 的分页与 Keyword 能力（关键字模糊匹配表单编码、提交人或 DataJson 内容），可按所属表单筛选；导出时要求必须指定 FormId，最多导出 5000 条。
/// </summary>
public class FormDataQuery : PagedQuery
{
    /// <summary>
    /// 按所属表单定义主键精确筛选提交数据；编辑查询时可为空表示查询全部表单数据，CSV 导出时必填，否则返回业务异常。
    /// </summary>
    public long? FormId { get; set; }
}

/// <summary>
/// 在线表单提交数据响应模型，用于提交（POST api/system/forms/{id}/data）、分页查询、编辑与删除回显。DataJson 为按表单 Schema 校验后的键值对象 JSON。
/// </summary>
public class FormDataDto
{
    /// <summary>
    /// 提交数据主键编号（SysFormData.Id）。
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// 所属表单定义主键（SysFormDef.Id）。
    /// </summary>
    public long FormId { get; set; }
    /// <summary>
    /// 所属表单的业务编码快照（SysFormDef.Code），用于按表单编码检索和导出。
    /// </summary>
    public string FormCode { get; set; } = string.Empty;
    /// <summary>
    /// 所属表单名称，由服务层查询关联表单后回填，仅用于列表与详情展示，非持久化字段。
    /// </summary>
    public string? FormName { get; set; }
    /// <summary>
    /// 提交数据 JSON 对象字符串，键为字段 Key：number 类型存为数字，switch 存为布尔值，select/date/text/textarea 存为字符串，未填字段为 null；提交与修改时均会按当前表单 Schema 校验类型与必填。
    /// </summary>
    public string DataJson { get; set; } = "{}";
    /// <summary>
    /// 数据提交人显示名称，优先取当前用户姓名，为空时回退登录账号。
    /// </summary>
    public string SubmitBy { get; set; } = string.Empty;
    /// <summary>
    /// 数据提交时间，由服务端写入；修改数据时保持不变，更新时间记录在审计字段中。
    /// </summary>
    public DateTime SubmitTime { get; set; }
    /// <summary>
    /// 提交数据记录创建时间，由服务端写入。
    /// </summary>
    public DateTime CreateTime { get; set; }
    /// <summary>提交后自动创建的审批实例主键，未配置审批流程时为 null。</summary>
    public long? ApprovalInstanceId { get; set; }
    /// <summary>关联审批实例的当前状态（0 审批中、1 已通过、2 已驳回、3 已撤回），未关联审批流程时为 null。</summary>
    public int? ApprovalStatus { get; set; }
    /// <summary>关联审批实例状态的中文文本，未关联审批流程时为 null。</summary>
    public string? ApprovalStatusText { get; set; }
}

/// <summary>
/// 提交或修改在线表单数据请求体（POST api/system/forms/{id}/data 与 PUT api/system/forms/data/{id}）。服务端会校验表单存在且启用，并按表单字段定义校验数据类型、必填项及 select 选项合法性后保存规范化 JSON。
/// </summary>
public class SubmitFormDataRequest
{
    /// <summary>
    /// 表单数据 JSON 对象，必填；属性名为字段 Key，值按表单字段类型校验：number 必须为 JSON 数字，switch 需为布尔值，select 值必须在对应 options 中，date/text/textarea 需为字符串；必填字段缺省或为空会报错。
    /// </summary>
    [Required(ErrorMessage = "表单数据不能为空")]
    public JsonElement Data { get; set; }
}

#endregion
