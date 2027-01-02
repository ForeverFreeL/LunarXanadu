// ------------------------------------------------------------
// 文件说明：核心实体——V4 工作流与在线表单数据表模型（审批流程、审批实例、审批任务、审批流转记录、表单定义、表单提交数据）。
// 主要职责：支撑可配置审批流（节点审批人、或签/会签/比例签、条件跳过、转交、加签、撤回与流转留痕）和在线表单（字段 Schema 定义、校验规范化后的提交数据存储与导出）。
// ------------------------------------------------------------
using SqlSugar;

namespace LunarXanadu.Core.Entities;

/// <summary>
/// 审批流程定义（sys_approval_flow）。保存流程名称、编码与节点配置 JSON；流程启用后可被发起审批，节点 JSON 定义每个审批节点的名称、签核方式、审批人、抄送人及条件表达式，编码在未删除记录中唯一。
/// </summary>
[SugarTable("sys_approval_flow")]
public class SysApprovalFlow : EntityBase
{
    /// <summary>
    /// 审批流程显示名称，用于流程选择、发起页面展示，并在实例中保存名称快照。
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 128, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 流程业务编码，在未删除流程中唯一，用于识别流程及对外集成。
    /// </summary>
    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 流程适用场景说明，最长 500 字符，可为空。
    /// </summary>
    [SugarColumn(ColumnName = "description", Length = 500, IsNullable = true)]
    public string? Description { get; set; }

    /// <summary>
    /// 审批节点定义 JSON 数组（TEXT），每个节点包含 name 节点名、mode 签核方式（any 或签，任一人通过即可；all 会签，全部通过；ratio 比例签，通过人数达到比例阈值）、approveRatio 比例阈值（0 到 1，ratio 模式默认 0.6）、approvers 审批人用户 ID 数组、cc 抄送人用户 ID 数组，以及可选的 condition 条件（field 变量名、operator 操作符 eq/ne/gt/gte/lt/lte/contains/in、value 比较值）；最多 20 个节点，按数组顺序流转。
    /// </summary>
    [SugarColumn(ColumnName = "nodes_json", ColumnDataType = "TEXT", IsNullable = false)]
    public string NodesJson { get; set; } = "[]";

    /// <summary>
    /// 图形化流程拓扑 JSON（TEXT）：包含 nodes（start 开始、approval 审批、condition 条件网关、parallel 并行网关、end 结束，含画布坐标 x/y 与节点属性 props）与 edges（source/target 连接及边条件 condition）；为空表示历史线性流程，继续按 NodesJson 顺序执行。
    /// </summary>
    [SugarColumn(ColumnName = "graph_json", ColumnDataType = "TEXT", IsNullable = true)]
    public string? GraphJson { get; set; }

    /// <summary>
    /// 申请变量定义 JSON 数组（TEXT）：定义手动发起审批时固定展示的变量清单（key、label、type、required、defaultValue、options）；图流程条件分支只能引用此处定义的变量，为空时历史流程按节点条件推导兼容定义。
    /// </summary>
    [SugarColumn(ColumnName = "variable_defs_json", ColumnDataType = "TEXT", IsNullable = true)]
    public string? VariableDefsJson { get; set; }

    /// <summary>
    /// 流程启用状态：1 启用、0 停用；仅未删除、已发布且启用的流程允许发起审批申请。
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    /// <summary>
    /// 流程所属分类主键（SysApprovalCategory.Id），为空表示未分类；分类可配置角色可见范围。
    /// </summary>
    [SugarColumn(ColumnName = "category_id", IsNullable = true)]
    public long? CategoryId { get; set; }

    /// <summary>
    /// 流程表单类型标识：blank 空白流程、custom 自定义表单、business 业务表单；默认 blank。
    /// </summary>
    [SugarColumn(ColumnName = "form_type", Length = 32, IsNullable = false)]
    public string FormType { get; set; } = "blank";

    /// <summary>
    /// 流程绑定的在线表单主键（V051，SysFormDef.Id）：仅 form_type 为 custom 时生效，发起流程中心按该表单字段渲染填写。
    /// </summary>
    [SugarColumn(ColumnName = "form_id", IsNullable = true)]
    public long? FormId { get; set; }

    /// <summary>
    /// 当前已发布的最新版本号；0 表示草稿尚未发布，草稿与未发布修改不可发起新审批。
    /// </summary>
    [SugarColumn(ColumnName = "version_no", IsNullable = false)]
    public int VersionNo { get; set; }

    /// <summary>
    /// 已发布流程是否存在未发布修改：1 表示工作副本与当前发布版本不一致，0 表示一致。
    /// </summary>
    [SugarColumn(ColumnName = "has_unpublished_changes", IsNullable = false)]
    public int HasUnpublishedChanges { get; set; }
}

/// <summary>
/// 审批申请实例（sys_approval_instance）。记录一次审批发起的内容、变量、当前节点与最终结果；发起时写入流程名称快照和“发起申请”记录，按顺序寻找满足条件的节点生成待办，节点驳回或申请人撤回则流程结束。
/// </summary>
[SugarTable("sys_approval_instance")]
public class SysApprovalInstance : BusinessEntityBase
{
    /// <summary>
    /// 关联的审批流程主键（SysApprovalFlow.Id），用于处理待办时重新读取流程节点定义。
    /// </summary>
    [SugarColumn(ColumnName = "flow_id", IsNullable = false)]
    public long FlowId { get; set; }

    /// <summary>
    /// 发起时的流程名称快照，便于流程后续改名或删除后历史实例仍可正确展示。
    /// </summary>
    [SugarColumn(ColumnName = "flow_name", Length = 128, IsNullable = false)]
    public string FlowName { get; set; } = string.Empty;

    /// <summary>
    /// 申请标题，最长 200 字符，用于待办列表、消息通知与详情页展示。
    /// </summary>
    [SugarColumn(ColumnName = "title", Length = 200, IsNullable = false)]
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// 申请正文或申请说明，可为空，最长 4000 字符；发起时会同时写入“发起申请”流转记录的备注。
    /// </summary>
    [SugarColumn(ColumnName = "content", Length = 4000, IsNullable = true)]
    public string? Content { get; set; }

    /// <summary>
    /// 申请变量 JSON（TEXT），以键值对保存申请参数（如 {days:3}），用于节点 condition 条件求值与跳过不满足条件的节点，可为空。
    /// </summary>
    [SugarColumn(ColumnName = "variables_json", ColumnDataType = "TEXT", IsNullable = true)]
    public string? VariablesJson { get; set; }

    /// <summary>
    /// 审批实例状态：0 进行中、1 已通过（所有应走节点通过或无满足条件节点自动通过）、2 已驳回、3 已撤回、4 已暂停、5 已取消。
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; }

    /// <summary>
    /// 发起时固定的流程发布版本号（对应 sys_approval_flow_version.version_no）；历史实例为空时回退读取流程当前定义。
    /// </summary>
    [SugarColumn(ColumnName = "flow_version_no", IsNullable = true)]
    public int? FlowVersionNo { get; set; }

    /// <summary>
    /// 申请优先级（V051）：0 普通、1 紧急、2 特急；默认 0，用于列表展示与催办优先级参考。
    /// </summary>
    [SugarColumn(ColumnName = "priority", IsNullable = false)]
    public int Priority { get; set; }

    /// <summary>
    /// 发起人自选审批人映射 JSON（V052）：键为节点标识或节点名称，值为用户主键数组，
    /// 仅对审批人类型为 initiator_select 的节点生效。
    /// </summary>
    [SugarColumn(ColumnName = "selected_approvers_json", ColumnDataType = "TEXT", IsNullable = true)]
    public string? SelectedApproversJson { get; set; }

    /// <summary>
    /// 当前审批节点在流程 NodesJson 数组中的下标（从 0 开始）；发起后若存在可执行节点则指向首个待办节点，流程结束（通过、驳回或撤回）后保留最后处理的节点下标，不再推进。
    /// </summary>
    [SugarColumn(ColumnName = "current_node", IsNullable = false)]
    public int CurrentNode { get; set; }

    /// <summary>
    /// 发起人用户主键（SysUser.Id），用于“我的申请”筛选、详情权限校验与撤回权限判断。
    /// </summary>
    [SugarColumn(ColumnName = "applicant_id", IsNullable = false)]
    public long ApplicantId { get; set; }

    /// <summary>
    /// 发起人显示姓名快照（优先用户姓名，缺失时回退账号），用于实例列表与通知展示。
    /// </summary>
    [SugarColumn(ColumnName = "applicant_name", Length = 64, IsNullable = false)]
    public string ApplicantName { get; set; } = string.Empty;

    /// <summary>
    /// 关联业务对象类型（多态关联）：例如 form_data 表示来源为在线表单提交数据；为空表示独立审批申请。
    /// </summary>
    [SugarColumn(ColumnName = "biz_type", Length = 64, IsNullable = true)]
    public string? BizType { get; set; }

    /// <summary>
    /// 关联业务对象主键（与 BizType 共同定位来源业务记录），为空表示独立审批申请。
    /// </summary>
    [SugarColumn(ColumnName = "biz_id", IsNullable = true)]
    public long? BizId { get; set; }
}

/// <summary>
/// 审批任务（sys_approval_task）。节点审批人的待办记录；流程按节点 approvers 为每位审批人生成一条待处理任务，处理结果为通过或驳回，节点流转、驳回或撤回时未处理的待办会被批量关闭（状态 3）。
/// </summary>
[SugarTable("sys_approval_task")]
public class SysApprovalTask : EntityBase
{
    /// <summary>
    /// 所属审批实例主键（SysApprovalInstance.Id），用于汇总实例下的任务与进度。
    /// </summary>
    [SugarColumn(ColumnName = "instance_id", IsNullable = false)]
    public long InstanceId { get; set; }

    /// <summary>
    /// 任务所属审批节点在流程 NodesJson 中的下标（从 0 开始）；同一实例同一节点可因多个审批人或加签产生多条任务。
    /// </summary>
    [SugarColumn(ColumnName = "node_index", IsNullable = false)]
    public int NodeIndex { get; set; }

    /// <summary>
    /// 图流程节点标识（同 GraphJson 中的 node.id）：用于并行分支下按节点汇总审批进度；历史线性流程为空。
    /// </summary>
    [SugarColumn(ColumnName = "node_id", Length = 64, IsNullable = true)]
    public string? NodeId { get; set; }

    /// <summary>
    /// 节点名称快照，来源于流程节点定义中的 name。
    /// </summary>
    [SugarColumn(ColumnName = "node_name", Length = 128, IsNullable = false)]
    public string NodeName { get; set; } = string.Empty;

    /// <summary>
    /// 当前任务处理人（审批人）用户主键；转交操作会将该字段更新为新审批人。
    /// </summary>
    [SugarColumn(ColumnName = "assignee_id", IsNullable = false)]
    public long AssigneeId { get; set; }

    /// <summary>
    /// 当前处理人显示姓名快照（姓名优先，缺失时回退账号），转交时同步更新。
    /// </summary>
    [SugarColumn(ColumnName = "assignee_name", Length = 64, IsNullable = false)]
    public string AssigneeName { get; set; } = string.Empty;

    /// <summary>
    /// 任务处理状态：0 待处理、1 已通过、2 已驳回、3 已关闭（因流程流转、驳回或撤回被系统自动关闭，不再可处理）。
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; }

    /// <summary>
    /// 该节点采用的签核方式快照：any 任一审批人通过即推进，all 全部审批人通过才推进，ratio 通过人数达到流程节点 ApproveRatio 计算出的最小人数后推进。
    /// </summary>
    [SugarColumn(ColumnName = "mode", Length = 16, IsNullable = false)]
    public string Mode { get; set; } = "any";

    /// <summary>
    /// 审批处理意见（通过或驳回时填写）或系统关闭说明（如“流程已流转，任务自动关闭”），可为空，最长 1000 字符。
    /// </summary>
    [SugarColumn(ColumnName = "comment", Length = 1000, IsNullable = true)]
    public string? Comment { get; set; }

    /// <summary>
    /// 任务被处理或自动关闭的时间；待处理时为 null。
    /// </summary>
    [SugarColumn(ColumnName = "handle_time", IsNullable = true)]
    public DateTime? HandleTime { get; set; }

    /// <summary>超时截止时间（V050），等于任务创建时间加节点配置的超时小时数；未配置超时时为 null。</summary>
    [SugarColumn(ColumnName = "deadline", IsNullable = true)]
    public DateTime? Deadline { get; set; }

    /// <summary>超时处理动作（V050）：remind 仅提醒、auto_approve 自动通过、auto_reject 自动驳回；未配置时为 null。</summary>
    [SugarColumn(ColumnName = "timeout_action", Length = 32, IsNullable = true)]
    public string? TimeoutAction { get; set; }

    /// <summary>超时提醒已发送时间（V050），避免定时扫描重复发送提醒；未提醒时为 null。</summary>
    [SugarColumn(ColumnName = "timeout_reminded_at", IsNullable = true)]
    public DateTime? TimeoutRemindedAt { get; set; }

    /// <summary>委托来源用户主键（V050）：任务由委托代理生成时记录原审批人主键，普通任务为 null。</summary>
    [SugarColumn(ColumnName = "delegate_from_id", IsNullable = true)]
    public long? DelegateFromId { get; set; }

    /// <summary>委托来源用户姓名快照（V050），用于审批任务与详情展示“代某人审批”。</summary>
    [SugarColumn(ColumnName = "delegate_from_name", Length = 64, IsNullable = true)]
    public string? DelegateFromName { get; set; }
}

/// <summary>
/// 审批流转记录（sys_approval_record）。按时间顺序记录一次申请的全部动作留痕，包括发起、通过、驳回、撤回、转交、加签以及条件不满足时的系统跳过；系统自动跳过时操作人记为系统（OperatorId 为 0）。
/// </summary>
[SugarTable("sys_approval_record")]
public class SysApprovalRecord : EntityBase
{
    /// <summary>
    /// 所属审批实例主键（SysApprovalInstance.Id）。
    /// </summary>
    [SugarColumn(ColumnName = "instance_id", IsNullable = false)]
    public long InstanceId { get; set; }

    /// <summary>
    /// 动作关联的节点下标（从 0 开始）；条件跳过记录使用被跳过节点的下标，发起与撤回记录使用当时节点下标。
    /// </summary>
    [SugarColumn(ColumnName = "node_index", IsNullable = false)]
    public int NodeIndex { get; set; }

    /// <summary>
    /// 图流程节点标识（同 GraphJson 中的 node.id）：记录审批动作发生的图节点；历史线性流程为空。
    /// </summary>
    [SugarColumn(ColumnName = "node_id", Length = 64, IsNullable = true)]
    public string? NodeId { get; set; }

    /// <summary>
    /// 节点名称或动作名称快照（发起申请、撤回申请或具体审批节点名称）。
    /// </summary>
    [SugarColumn(ColumnName = "node_name", Length = 128, IsNullable = false)]
    public string NodeName { get; set; } = string.Empty;

    /// <summary>
    /// 执行动作的用户主键；系统自动跳过不满足条件的节点时为 0，表示系统操作。
    /// </summary>
    [SugarColumn(ColumnName = "operator_id", IsNullable = false)]
    public long OperatorId { get; set; }

    /// <summary>
    /// 操作人显示姓名快照；系统自动跳过节点时为“系统”。
    /// </summary>
    [SugarColumn(ColumnName = "operator_name", Length = 64, IsNullable = false)]
    public string OperatorName { get; set; } = string.Empty;

    /// <summary>
    /// 流转动作类型：submit 发起申请、approve 通过、reject 驳回、withdraw 撤回、transfer 转交、add_sign 加签、skip 条件不满足由系统跳过。
    /// </summary>
    [SugarColumn(ColumnName = "action", Length = 32, IsNullable = false)]
    public string Action { get; set; } = string.Empty;

    /// <summary>
    /// 动作备注或意见：提交时为申请正文，审批时为审批意见，转交和加签记录目标人及说明，撤回和跳过时可为空，最长 1000 字符。
    /// </summary>
    [SugarColumn(ColumnName = "comment", Length = 1000, IsNullable = true)]
    public string? Comment { get; set; }

    /// <summary>
    /// 动作发生时间，默认取当前时间；详情页按该时间与主键升序展示流转时间线。
    /// </summary>
    [SugarColumn(ColumnName = "action_time", IsNullable = false)]
    public DateTime ActionTime { get; set; } = DateTime.Now;
}

/// <summary>
/// 在线表单定义（sys_form_def）。保存表单元数据与字段 Schema JSON；业务表单按 Schema 校验提交数据并规范化存储，编码在未删除记录中唯一，已有提交数据的表单禁止删除只能停用。
/// </summary>
[SugarTable("sys_form_def")]
public class SysFormDef : EntityBase
{
    /// <summary>
    /// 表单显示名称，用于表单列表、填报选择与导出展示。
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 128, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 表单业务编码，在未删除表单中唯一；提交数据时会作为冗余字段写入 FormCode，便于筛选与导出。
    /// </summary>
    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 表单用途说明，最长 500 字符，可为空。
    /// </summary>
    [SugarColumn(ColumnName = "description", Length = 500, IsNullable = true)]
    public string? Description { get; set; }

    /// <summary>
    /// 字段定义 JSON 数组（TEXT），每项包含 key 字段标识（字母开头，2 到 32 位字母、数字或下划线）、label 展示标签、type 控件类型（text、textarea、number、select、date、switch）、required 是否必填、options 下拉选项等；保存时重新校验规范化，提交数据时据此过滤字段并校验类型。
    /// </summary>
    [SugarColumn(ColumnName = "schema_json", ColumnDataType = "TEXT", IsNullable = false)]
    public string SchemaJson { get; set; } = "[]";

    /// <summary>
    /// 可视化设计器原始 JSON（TEXT，可空）：保存 FormCreate 设计器导出的规则数组与表单配置对象，
    /// 完整保留布局、子表单、校验、联动、样式等高级配置；旧表单为空时由前端按 schema_json 自动转换回显。
    /// </summary>
    [SugarColumn(ColumnName = "designer_json", ColumnDataType = "TEXT", IsNullable = true)]
    public string? DesignerJson { get; set; }

    /// <summary>
    /// 表单启用状态：1 启用、0 停用；仅启用表单允许提交或修改数据，停用表单仍可查询历史数据。
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    /// <summary>
    /// 表单提交后自动发起的审批流程主键（SysApprovalFlow.Id），为空表示提交后不自动发起审批。
    /// </summary>
    [SugarColumn(ColumnName = "approval_flow_id", IsNullable = true)]
    public long? ApprovalFlowId { get; set; }
}

/// <summary>
/// 在线表单提交数据（sys_form_data）。保存用户按表单 Schema 提交并校验后的数据 JSON，支持分页查询、修改、逻辑删除与 CSV 导出；FormId 关联表单定义，FormCode 冗余保存表单编码。
/// </summary>
[SugarTable("sys_form_data")]
public class SysFormData : BusinessEntityBase
{
    /// <summary>
    /// 所属表单定义主键（SysFormDef.Id），用于按表单查询提交数据以及在删除表单前做引用校验。
    /// </summary>
    [SugarColumn(ColumnName = "form_id", IsNullable = false)]
    public long FormId { get; set; }

    /// <summary>
    /// 提交时所属表单编码的冗余快照，用于搜索与 CSV 导出文件命名，无需联表即可识别归属。
    /// </summary>
    [SugarColumn(ColumnName = "form_code", Length = 64, IsNullable = false)]
    public string FormCode { get; set; } = string.Empty;

    /// <summary>
    /// 按表单 Schema 校验并规范化后的提交数据 JSON 对象（TEXT），键为字段 key，空值以 null 保存，数字和开关等按类型存储；历史损坏数据导出行时按空值处理。
    /// </summary>
    [SugarColumn(ColumnName = "data_json", ColumnDataType = "TEXT", IsNullable = false)]
    public string DataJson { get; set; } = "{}";

    /// <summary>
    /// 提交人显示名称（优先用户姓名，缺失时回退账号），用于列表与导出展示；实际操作账号记录在基类 CreateBy 中。
    /// </summary>
    [SugarColumn(ColumnName = "submit_by", Length = 64, IsNullable = false)]
    public string SubmitBy { get; set; } = string.Empty;

    /// <summary>
    /// 表单提交时间，默认取当前时间；修改已提交数据不会改变该字段，修改信息见 UpdateBy 与 UpdateTime。
    /// </summary>
    [SugarColumn(ColumnName = "submit_time", IsNullable = false)]
    public DateTime SubmitTime { get; set; } = DateTime.Now;

    /// <summary>
    /// 表单提交后自动创建的审批实例主键（SysApprovalInstance.Id），未配置审批流程时为 null。
    /// </summary>
    [SugarColumn(ColumnName = "approval_instance_id", IsNullable = true)]
    public long? ApprovalInstanceId { get; set; }
}
