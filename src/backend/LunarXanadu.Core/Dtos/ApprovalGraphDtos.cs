// ------------------------------------------------------------
// 文件说明：核心 DTO——图形化审批与租户单据流程配置（ApprovalGraphDtos.cs）
// 主要职责：定义单据流程配置的查询、保存、响应模型，单据流程页面所需的租户/单据类型/表单/流程/菜单选项模型，
//           菜单绑定表/视图字段目录模型，以及通用的单据触发审批请求与结果模型。
// ------------------------------------------------------------
using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Core.Dtos;

/// <summary>
/// 单据流程配置分页查询条件（GET /api/approval/doc-flows）。
/// 继承 PagedQuery 的分页与关键字能力（匹配单据名称、单据类型、流程名称或备注），可按租户、单据类型与启用状态筛选；非超级管理员强制只查询本租户。
/// </summary>
public class DocApprovalFlowQuery : PagedQuery
{
    /// <summary>
    /// 租户主键筛选：仅超级管理员可指定任意租户；普通租户管理员传入其他租户时会被服务端忽略并强制当前租户。
    /// </summary>
    public long? TenantId { get; set; }

    /// <summary>
    /// 单据业务对象类型精确筛选（如 form_data、pay_order），为空时不过滤。
    /// </summary>
    public string? DocType { get; set; }

    /// <summary>
    /// 启用状态精确筛选：1 启用走流程、0 停用不走流程；为空时不过滤。
    /// </summary>
    public int? Enabled { get; set; }
}

/// <summary>
/// 单据流程发起条件项模型：描述针对单据关联菜单数据源字段的比较规则。
/// Value 保存 JSON 原始标量或数组，支持数字、字符串、布尔与 in 列表，保存时按字段类型校验。
/// </summary>
public class DocApprovalConditionDto
{
    /// <summary>
    /// 字段来源绑定标识：master 表示菜单主表数据源，其余为菜单数据绑定记录的名称（表体名称）。
    /// </summary>
    public string Source { get; set; } = "master";

    /// <summary>
    /// 字段名（数据库表或视图的真实列名），必须存在于所选菜单绑定的表/视图列目录中。
    /// </summary>
    public string Field { get; set; } = string.Empty;

    /// <summary>
    /// 比较运算符：eq/ne/gt/gte/lt/lte/contains/in。
    /// </summary>
    public string Operator { get; set; } = "eq";

    /// <summary>
    /// 比较目标值（JSON 标量或数组），不可为空；in 运算符要求必须为数组。
    /// </summary>
    public JsonElement? Value { get; set; }
}

/// <summary>
/// 租户单据流程配置响应模型：用于单据流程配置页面分页展示与编辑回显。
/// 包含租户、单据类型与标识、审批流程、启用状态、字段来源菜单及发起条件 JSON 与中文条件摘要。
/// </summary>
public class DocApprovalFlowDto
{
    /// <summary>配置主键编号（SysDocApprovalFlow.Id）。</summary>
    public long Id { get; set; }
    /// <summary>所属租户主键编号。</summary>
    public long TenantId { get; set; }
    /// <summary>所属租户名称，由租户表回填，仅展示用。</summary>
    public string TenantName { get; set; } = string.Empty;
    /// <summary>单据业务对象类型标识（如 form_data、pay_order）。</summary>
    public string DocType { get; set; } = string.Empty;
    /// <summary>单据类型中文名称（如 在线表单、支付订单）。</summary>
    public string DocTypeLabel { get; set; } = string.Empty;
    /// <summary>单据标识：在线表单为表单定义主键字符串，其他类型为 * 或具体单据编号。</summary>
    public string DocKey { get; set; } = "*";
    /// <summary>单据显示名称快照。</summary>
    public string DocName { get; set; } = string.Empty;
    /// <summary>命中的审批流程主键。</summary>
    public long FlowId { get; set; }
    /// <summary>审批流程名称，由流程表回填，仅展示用。</summary>
    public string FlowName { get; set; } = string.Empty;
    /// <summary>是否启用走流程：1 启用、0 停用。</summary>
    public int Enabled { get; set; }
    /// <summary>发起条件字段来源菜单主键，为空表示无条件。</summary>
    public long? MenuId { get; set; }
    /// <summary>字段来源菜单名称，仅展示用。</summary>
    public string? MenuName { get; set; }
    /// <summary>发起条件 JSON 数组字符串，空数组或空表示无条件。</summary>
    public string ConditionJson { get; set; } = "[]";
    /// <summary>发起条件中文摘要，用于列表展示（例如 amount > 1000 且 type = 报销）。</summary>
    public string ConditionText { get; set; } = string.Empty;
    /// <summary>配置备注，最多 500 字符。</summary>
    public string? Remark { get; set; }
    /// <summary>创建配置的操作账号。</summary>
    public string CreateBy { get; set; } = string.Empty;
    /// <summary>配置创建时间。</summary>
    public DateTime CreateTime { get; set; }
    /// <summary>配置最近修改时间，未修改时为 null。</summary>
    public DateTime? UpdateTime { get; set; }
}

/// <summary>
/// 新增或编辑单据流程配置请求体（POST/PUT /api/approval/doc-flows）。
/// 服务端按当前用户身份强制租户范围：超级管理员可为任意租户配置，普通租户管理员只能配置当前租户；
/// 同一租户、同一单据类型与标识只允许存在一条启用配置；条件字段必须来自所选菜单绑定的表或视图字段。
/// </summary>
public class SaveDocApprovalFlowRequest
{
    /// <summary>
    /// 目标租户主键：仅超级管理员可指定；普通租户管理员必须为空或等于当前租户，否则拒绝。
    /// </summary>
    public long? TenantId { get; set; }

    /// <summary>
    /// 单据业务对象类型标识，必填，需为已注册的业务对象解析器类型（如 form_data、pay_order）。
    /// </summary>
    [Required(ErrorMessage = "单据类型不能为空")]
    [StringLength(64, ErrorMessage = "单据类型长度不能超过 64")]
    public string DocType { get; set; } = string.Empty;

    /// <summary>
    /// 单据标识：在线表单必填具体表单定义主键；其他单据类型可为 *（全部该类型单据）或具体编号，留空默认 *。
    /// </summary>
    [StringLength(128, ErrorMessage = "单据标识长度不能超过 128")]
    public string? DocKey { get; set; }

    /// <summary>
    /// 单据显示名称，留空时服务端按表单名称或单据类型中文名自动回填。
    /// </summary>
    [StringLength(128, ErrorMessage = "单据名称长度不能超过 128")]
    public string? DocName { get; set; }

    /// <summary>
    /// 审批流程主键，必填，需为同租户下未删除的审批流程定义。
    /// </summary>
    [Range(1, long.MaxValue, ErrorMessage = "审批流程不能为空")]
    public long FlowId { get; set; }

    /// <summary>
    /// 是否启用走流程：1 启用、0 停用，默认 1；停用后即使配置了流程，单据提交也不会发起审批。
    /// </summary>
    [Range(0, 1, ErrorMessage = "启用状态仅支持 0 或 1")]
    public int Enabled { get; set; } = 1;

    /// <summary>
    /// 发起条件字段来源菜单主键：存在条件时必填，字段必须来自该菜单绑定的主表/表体表或视图字段。
    /// </summary>
    public long? MenuId { get; set; }

    /// <summary>
    /// 发起条件 JSON 数组字符串（可选）：每项包含 source、field、operator、value；为空表示单据提交直接走审批。
    /// </summary>
    [StringLength(4000, ErrorMessage = "发起条件长度不能超过 4000")]
    public string? ConditionJson { get; set; }

    /// <summary>
    /// 配置备注说明，最多 500 字符。
    /// </summary>
    [StringLength(500, ErrorMessage = "备注长度不能超过 500")]
    public string? Remark { get; set; }
}

/// <summary>
/// 租户选项：单据流程配置页面的租户下拉项；普通租户管理员仅返回本租户，超级管理员返回全部未删除租户。
/// </summary>
public class DocApprovalTenantOptionDto
{
    /// <summary>租户主键编号。</summary>
    public long Id { get; set; }
    /// <summary>租户名称。</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>租户编码。</summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>租户状态：1 启用、0 停用。</summary>
    public int Status { get; set; }
}

/// <summary>
/// 单据类型选项：来源于系统已注册的业务对象解析器（IBizObjectResolver.BizType），附带中文展示名称。
/// </summary>
public class DocApprovalBizTypeOptionDto
{
    /// <summary>业务对象类型标识（如 form_data）。</summary>
    public string BizType { get; set; } = string.Empty;
    /// <summary>业务对象类型中文名称（如 在线表单）。</summary>
    public string Label { get; set; } = string.Empty;
}

/// <summary>
/// 在线表单选项：用于单据类型为 form_data 时选择具体表单定义，按当前配置租户查询。
/// </summary>
public class DocApprovalFormOptionDto
{
    /// <summary>表单定义主键。</summary>
    public long Id { get; set; }
    /// <summary>表单名称。</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>表单业务编码。</summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>表单启用状态：1 启用、0 停用。</summary>
    public int Status { get; set; }
}

/// <summary>
/// 审批流程选项：用于单据流程配置选择目标流程，按所选租户查询未删除流程。
/// </summary>
public class DocApprovalFlowOptionDto
{
    /// <summary>审批流程主键。</summary>
    public long Id { get; set; }
    /// <summary>流程名称。</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>流程编码。</summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>流程启用状态：1 启用、0 停用。</summary>
    public int Status { get; set; }
}

/// <summary>
/// 菜单数据源选项：单据流程配置选择发起条件字段来源菜单；仅列出已配置主表数据源或数据绑定记录的页面菜单。
/// </summary>
public class DocApprovalMenuOptionDto
{
    /// <summary>菜单主键（SysMenu.Id）。</summary>
    public long Id { get; set; }
    /// <summary>菜单名称。</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>菜单路由路径。</summary>
    public string Path { get; set; } = string.Empty;
    /// <summary>菜单主表数据源类型（table/view），未配置为空。</summary>
    public string? DataSourceType { get; set; }
    /// <summary>菜单主表数据源名称（表名或视图名），未配置为空。</summary>
    public string? DataSourceName { get; set; }
}

/// <summary>
/// 单据流程配置页面选项集合：包含当前用户是否可跨租户选择、租户列表、单据类型列表、指定租户下的在线表单与审批流程列表、可选菜单列表。
/// </summary>
public class DocApprovalFlowOptionsDto
{
    /// <summary>当前用户是否可跨租户配置（超级管理员为 true）。</summary>
    public bool CanSelectTenant { get; set; }
    /// <summary>当前登录租户主键。</summary>
    public long CurrentTenantId { get; set; }
    /// <summary>可选择的租户列表（普通管理员仅包含本租户）。</summary>
    public List<DocApprovalTenantOptionDto> Tenants { get; set; } = [];
    /// <summary>支持的单据业务对象类型列表（来自已注册的业务对象解析器）。</summary>
    public List<DocApprovalBizTypeOptionDto> DocTypes { get; set; } = [];
    /// <summary>指定租户下未删除的在线表单列表（搭配 form_data 选择具体表单）。</summary>
    public List<DocApprovalFormOptionDto> Forms { get; set; } = [];
    /// <summary>指定租户下未删除的审批流程列表。</summary>
    public List<DocApprovalFlowOptionDto> Flows { get; set; } = [];
    /// <summary>可作为条件字段来源的菜单列表（已配置数据源或数据绑定）。</summary>
    public List<DocApprovalMenuOptionDto> Menus { get; set; } = [];
    /// <summary>系统菜单单据类型可选的菜单列表：来自菜单管理中的全部未删除页面菜单（Type=2），供单据类型为“系统菜单”时选择具体菜单。</summary>
    public List<DocApprovalMenuOptionDto> DocMenus { get; set; } = [];
}

/// <summary>
/// 字段列信息：表示菜单绑定表/视图中真实存在的列，供发起条件字段下拉选择。
/// </summary>
public class DocApprovalColumnDto
{
    /// <summary>列名（数据库真实字段名）。</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>列的数据类型名称，用于前端控件与比较方式提示。</summary>
    public string DataType { get; set; } = string.Empty;
    /// <summary>列展示标签。</summary>
    public string Label { get; set; } = string.Empty;
}

/// <summary>
/// 菜单数据绑定字段组：对应菜单主表或表体数据源（表/视图）及其列集合。
/// </summary>
public class DocApprovalBindingFieldsDto
{
    /// <summary>绑定来源标识：master 为主表，其余为表体绑定名称（保证菜单内唯一）。</summary>
    public string Key { get; set; } = "master";
    /// <summary>绑定显示名称（如 主表、表体）。</summary>
    public string Name { get; set; } = "主表";
    /// <summary>是否主表数据源。</summary>
    public bool IsMaster { get; set; }
    /// <summary>数据源类型：table 表、view 视图。</summary>
    public string DataSourceType { get; set; } = string.Empty;
    /// <summary>数据源名称（真实表名或视图名）。</summary>
    public string DataSourceName { get; set; } = string.Empty;
    /// <summary>数据源列集合。</summary>
    public List<DocApprovalColumnDto> Columns { get; set; } = [];
}

/// <summary>
/// 菜单字段目录响应模型（GET /api/approval/doc-flows/fields?menuId=）：返回该菜单绑定的全部数据源及其表/视图字段。
/// </summary>
public class DocApprovalMenuFieldsDto
{
    /// <summary>菜单主键。</summary>
    public long MenuId { get; set; }
    /// <summary>菜单名称。</summary>
    public string MenuName { get; set; } = string.Empty;
    /// <summary>菜单数据绑定字段组集合（至少包含主表；菜单未绑定数据源时为空）。</summary>
    public List<DocApprovalBindingFieldsDto> Bindings { get; set; } = [];
}

/// <summary>
/// 通用单据触发审批请求体（POST /api/approval/doc-flows/trigger）。
/// 业务单据提交后可调用该接口按当前租户的单据流程配置与发起条件决定是否发起审批；未配置启用记录或条件不满足时不发起。
/// </summary>
public class DocApprovalFlowTriggerRequest
{
    /// <summary>单据业务对象类型标识（如 pay_order）；在线表单提交内部已自动触发，通常无需手工调用。</summary>
    [Required(ErrorMessage = "单据类型不能为空")]
    [StringLength(64, ErrorMessage = "单据类型长度不能超过 64")]
    public string DocType { get; set; } = string.Empty;

    /// <summary>单据定义标识：在线表单为表单主键字符串，其他类型可传 * 或具体单据编号。</summary>
    [Required(ErrorMessage = "单据标识不能为空")]
    [StringLength(128, ErrorMessage = "单据标识长度不能超过 128")]
    public string DocKey { get; set; } = "*";

    /// <summary>业务单据记录主键（Sys 业务表主键），用于访问校验、条件字段取值与审批实例业务关联。</summary>
    [Range(1, long.MaxValue, ErrorMessage = "业务单据主键必须大于 0")]
    public long BizId { get; set; }

    /// <summary>审批申请标题，必填，最多 200 字符。</summary>
    [Required(ErrorMessage = "申请标题不能为空")]
    [StringLength(200, ErrorMessage = "申请标题长度不能超过 200")]
    public string Title { get; set; } = string.Empty;

    /// <summary>审批申请说明，可选，最多 4000 字符。</summary>
    [StringLength(4000, ErrorMessage = "申请内容长度不能超过 4000")]
    public string? Content { get; set; }

    /// <summary>可选的申请变量 JSON 对象字符串；为空时服务端按业务单据主表行字段自动组装。</summary>
    [StringLength(4000, ErrorMessage = "申请变量长度不能超过 4000")]
    public string? VariablesJson { get; set; }
}

/// <summary>
/// 通用单据触发审批结果模型：说明是否真正发起审批及原因，发起成功时附带新建审批实例摘要。
/// </summary>
public class DocApprovalFlowTriggerResultDto
{
    /// <summary>是否已发起审批：命中当前租户启用配置、流程启用且条件满足时为 true。</summary>
    public bool Started { get; set; }
    /// <summary>未发起时的原因说明（未配置、已停用、流程停用、条件不满足等）。</summary>
    public string? Reason { get; set; }
    /// <summary>命中的单据流程配置主键，未命中为 null。</summary>
    public long? DocFlowId { get; set; }
    /// <summary>命中的审批流程主键，未命中为 null。</summary>
    public long? FlowId { get; set; }
    /// <summary>发起成功时返回的审批实例摘要。</summary>
    public ApprovalInstanceDto? Instance { get; set; }
}
