// ------------------------------------------------------------
// 文件说明：应用服务模型——审批图流程与申请变量内部模型（ApprovalGraphModels.cs）
// 主要职责：定义图流程拓扑（节点、连线、边条件、节点属性、完成回调）与申请变量定义的反序列化模型，
//           由 ApprovalService 在保存校验与运行期路由解析时使用，不直接对外暴露。
// ------------------------------------------------------------
using System.Text.Json;

namespace LunarXanadu.Application.Services.Modules.Workflow;

/// <summary>
/// 图形化审批流程拓扑模型：保存节点列表与连线列表，对应 sys_approval_flow.graph_json。
/// 节点类型支持 start（开始）、approval（审批）、condition（条件网关）、parallel（并行网关）、end（结束）。
/// </summary>
internal sealed class ApprovalGraphModel
{
    /// <summary>流程节点集合，至少包含一个开始节点与一个结束节点。</summary>
    public List<GraphNodeModel> Nodes { get; set; } = [];
    /// <summary>流程连线集合，记录源节点、目标节点与可选条件表达式。</summary>
    public List<GraphEdgeModel> Edges { get; set; } = [];
}

/// <summary>
/// 图流程节点模型：包含节点标识、类型、显示名称、画布坐标及按类型保存的扩展属性。
/// </summary>
internal sealed class GraphNodeModel
{
    /// <summary>节点唯一标识（字母开头，允许字母、数字、下划线、短横线），用于连线端点与任务节点定位。</summary>
    public string Id { get; set; } = string.Empty;
    /// <summary>节点类型：start/approval/condition/parallel/end。</summary>
    public string Type { get; set; } = string.Empty;
    /// <summary>节点显示名称，用于流程图展示、待办任务与审批记录。</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>节点在画布上的横坐标，用于设计器回显。</summary>
    public double X { get; set; }
    /// <summary>节点在画布上的纵坐标，用于设计器回显。</summary>
    public double Y { get; set; }
    /// <summary>节点类型相关扩展属性，不适用字段保持默认值。</summary>
    public GraphNodePropsModel Props { get; set; } = new();
}

/// <summary>
/// 图节点扩展属性模型：统一承载开始节点的单据绑定、审批节点的审批规则与回调、并行网关与结束节点配置。
/// </summary>
internal sealed class GraphNodePropsModel
{
    /// <summary>开始节点绑定的单据业务对象类型（如 form_data、pay_order），可选。</summary>
    public string? BizType { get; set; }
    /// <summary>开始节点绑定的具体在线表单定义主键（仅 BizType 为 form_data 时使用），可选。</summary>
    public long? FormId { get; set; }
    /// <summary>开始节点绑定的具体系统菜单主键（仅 BizType 为 sys_menu 时使用），可选。</summary>
    public long? MenuId { get; set; }
    /// <summary>审批模式：single 单人审批、any 或签、all 会签、ratio 比例通过；默认 single。</summary>
    public string ApproveMode { get; set; } = "single";
    /// <summary>比例通过阈值（0 到 1，仅 ratio 模式有效），未配置默认 0.6。</summary>
    public double? ApproveRatio { get; set; }
    /// <summary>审批人类型：member 指定成员、role 指定角色、initiator 发起人本人；默认 member。</summary>
    public string AssigneeType { get; set; } = "member";
    /// <summary>指定成员类型的审批人用户主键列表。</summary>
    public List<long>? AssigneeIds { get; set; }
    /// <summary>指定角色类型的角色编码列表，运行时解析角色下启用用户作为审批人。</summary>
    public List<string>? RoleCodes { get; set; }
    /// <summary>驳回规则：terminate 终止流程（驳回即整单驳回）；默认 terminate。</summary>
    public string RejectRule { get; set; } = "terminate";
    /// <summary>待办提醒渠道列表：site 站内信、sms 短信、email 邮件；默认仅站内信。</summary>
    public List<string>? NotifyChannels { get; set; }
    /// <summary>抄送人类型：member 指定成员、role 指定角色；默认 member。</summary>
    public string CcType { get; set; } = "member";
    /// <summary>抄送人用户主键列表（节点通过后发送抄送消息）。</summary>
    public List<long>? CcIds { get; set; }
    /// <summary>抄送角色编码列表。</summary>
    public List<string>? CcRoles { get; set; }
    /// <summary>审批完成回调配置：节点通过后调用 HTTP 接口并支持变量替换。</summary>
    public GraphCallbackModel? Callback { get; set; }
    /// <summary>结束策略（结束节点）：auto 自动结束，默认 auto。</summary>
    public string? EndStrategy { get; set; }
    /// <summary>节点说明或备注，最多 500 字符。</summary>
    public string? Remark { get; set; }
    /// <summary>并行网关分组编号，用于标识同一并行分支组。</summary>
    public int? GroupNo { get; set; }
    /// <summary>并行策略（并行网关）：all 全部完成汇聚，默认 all。</summary>
    public string? ParallelStrategy { get; set; }
    /// <summary>审批节点超时小时数（0 到 720，可小数），与 TimeoutAction 配合生效；未配置时为 null。</summary>
    public double? TimeoutHours { get; set; }
    /// <summary>审批节点超时处理动作：none 不处理、remind 仅提醒、auto_approve 自动通过、auto_reject 自动驳回；默认 none。</summary>
    public string? TimeoutAction { get; set; }
    /// <summary>审批节点字段级权限列表：限制当前节点审批人查看申请变量时的字段可见性。</summary>
    public List<GraphFieldPermissionModel>? FieldPermissions { get; set; }
    /// <summary>审批人类型为 form_variable 时引用的申请变量标识，变量值可为用户主键、账号或名称。</summary>
    public string? AssigneeVariable { get; set; }
    /// <summary>是否依次审批：多人审批时按顺序逐个生成待办，前一人通过后才生成下一人任务。</summary>
    public bool Sequential { get; set; }
    /// <summary>无审批人全局策略：auto_approve 自动通过（默认）、assign_user 指定兜底审批人处理。</summary>
    public string? NoApproverPolicy { get; set; }
    /// <summary>无审批人策略为 assign_user 时指定的兜底审批人用户主键。</summary>
    public long? NoApproverUserId { get; set; }
}

/// <summary>
/// 审批节点字段级权限模型：指定申请变量字段对当前节点审批人的访问级别。
/// Access 为 hidden 时详情接口不返回该字段值，为 readonly 时只读展示并提示。
/// </summary>
internal sealed class GraphFieldPermissionModel
{
    /// <summary>申请变量标识（流程变量定义中的 key）。</summary>
    public string Field { get; set; } = string.Empty;
    /// <summary>访问级别：hidden 隐藏、readonly 只读；默认 readonly。</summary>
    public string Access { get; set; } = "readonly";
}

/// <summary>
/// 审批完成回调配置模型：节点审批通过并提交事务后，按配置发起 HTTP 请求。
/// 地址支持以 / 开头的相对路径或 http(s) 绝对地址；请求头按每行 Key: Value 配置，请求体支持 ${变量名} 占位符替换。
/// </summary>
internal sealed class GraphCallbackModel
{
    /// <summary>是否启用回调。</summary>
    public bool Enabled { get; set; }
    /// <summary>HTTP 请求方法：GET/POST/PUT/DELETE，默认 POST。</summary>
    public string Method { get; set; } = "POST";
    /// <summary>回调接口地址，最长 500 字符。</summary>
    public string Url { get; set; } = string.Empty;
    /// <summary>请求头文本（每行 Key: Value），最长 2000 字符。</summary>
    public string? Headers { get; set; }
    /// <summary>请求体模板（支持 ${bizId}、${instanceId}、${nodeId} 与申请变量占位符），最长 4000 字符。</summary>
    public string? Body { get; set; }
}

/// <summary>
/// 图流程连线模型：描述从源节点到目标节点的流转关系及可选边条件。
/// </summary>
internal sealed class GraphEdgeModel
{
    /// <summary>连线唯一标识（字母开头，允许字母、数字、下划线、短横线）。</summary>
    public string Id { get; set; } = string.Empty;
    /// <summary>连线起点节点标识。</summary>
    public string Source { get; set; } = string.Empty;
    /// <summary>连线终点节点标识。</summary>
    public string Target { get; set; } = string.Empty;
    /// <summary>连线显示名称，可为空。</summary>
    public string? Name { get; set; }
    /// <summary>边条件：条件全部满足（AND）时连线可走；为空表示默认连线（条件网关无匹配时作为兜底）。</summary>
    public GraphEdgeConditionModel? Condition { get; set; }
}

/// <summary>
/// 连线条件组模型：包含多个字段条件，当前统一按逻辑与（AND）判断。
/// </summary>
internal sealed class GraphEdgeConditionModel
{
    /// <summary>条件组合逻辑，当前固定 and。</summary>
    public string Logic { get; set; } = "and";
    /// <summary>字段条件列表，至少一条。</summary>
    public List<ApprovalConditionRuleModel> Conditions { get; set; } = [];
}

/// <summary>
/// 单条条件规则模型：字段名、比较运算符与目标比较值（保留 JSON 类型语义）。
/// </summary>
internal sealed class ApprovalConditionRuleModel
{
    /// <summary>条件字段名（流程变量标识，匹配时忽略大小写）。</summary>
    public string Field { get; set; } = string.Empty;
    /// <summary>比较运算符：eq/ne/gt/gte/lt/lte/contains/in。</summary>
    public string Operator { get; set; } = "eq";
    /// <summary>比较目标值，支持数字、字符串、布尔或数组。</summary>
    public JsonElement? Value { get; set; }
}

/// <summary>
/// 申请变量定义模型：描述手动发起审批时固定展示的输入项与取值约束。
/// </summary>
internal sealed class ApprovalVariableDefModel
{
    /// <summary>变量标识：字母开头，仅字母、数字、下划线，最长 32 位，流程内忽略大小写唯一。</summary>
    public string Key { get; set; } = string.Empty;
    /// <summary>中文显示名称，最长 64 字符。</summary>
    public string Label { get; set; } = string.Empty;
    /// <summary>变量类型：string 文本、number 数字、boolean 布尔、list 多值。</summary>
    public string Type { get; set; } = "string";
    /// <summary>是否必填：手动发起时必填变量不能为空。</summary>
    public bool Required { get; set; }
    /// <summary>默认值：按类型校验，空字符串、空数组与 null 视为未设置默认值。</summary>
    public JsonElement? DefaultValue { get; set; }
    /// <summary>可选值列表：仅 string 或 list 变量可配置，最多 50 项。</summary>
    public List<string> Options { get; set; } = [];
}
