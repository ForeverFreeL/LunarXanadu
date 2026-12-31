// ------------------------------------------------------------
// 文件说明：核心实体——审批图执行令牌与租户单据流程配置（ApprovalGraphEntities.cs）
// 主要职责：定义图形化审批运行时的执行令牌 SysApprovalToken（记录审批等待与并行汇聚到达状态），
//           以及按租户区分的单据流程配置 SysDocApprovalFlow（单据类型、单据标识、审批流程、启用状态、发起条件与字段来源菜单）。
// ------------------------------------------------------------
using SqlSugar;

namespace LunarXanadu.Core.Entities;

/// <summary>
/// 审批实例图执行令牌（sys_approval_token）。记录图流程运行时各执行分支的停留位置：
/// Status = 0 表示并行网关等待汇聚的到达记录（FromEdge 标记由哪条入边到达），Status = 1 表示在审批节点等待处理，
/// Status = 2 表示已流转完成；并行网关依据同一节点到达的不同入边数量判断汇聚是否满足。
/// </summary>
[SugarTable("sys_approval_token")]
[SugarIndex("ix_sys_approval_token_instance", nameof(InstanceId), OrderByType.Asc, nameof(Status), OrderByType.Asc)]
public class SysApprovalToken : EntityBase
{
    /// <summary>
    /// 所属审批实例主键（SysApprovalInstance.Id），用于汇总实例下全部执行分支。
    /// </summary>
    [SugarColumn(ColumnName = "instance_id", IsNullable = false)]
    public long InstanceId { get; set; }

    /// <summary>
    /// 令牌停留的流程节点标识（GraphJson 中 node.id），审批节点用于定位节点配置，并行节点用于统计汇聚到达。
    /// </summary>
    [SugarColumn(ColumnName = "node_id", Length = 64, IsNullable = false)]
    public string NodeId { get; set; } = string.Empty;

    /// <summary>
    /// 进入当前节点所经过的连接线标识（GraphJson 中 edge.id），仅并行网关汇聚到达记录使用；空字符串表示起始进入。
    /// </summary>
    [SugarColumn(ColumnName = "from_edge", Length = 64, IsNullable = true)]
    public string? FromEdge { get; set; }

    /// <summary>
    /// 令牌状态：0 并行汇聚等待到达、1 审批节点等待处理、2 已流转完成。
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; }

    /// <summary>
    /// 节点名称快照，便于排查与展示。
    /// </summary>
    [SugarColumn(ColumnName = "node_name", Length = 128, IsNullable = false)]
    public string NodeName { get; set; } = string.Empty;
}

/// <summary>
/// 租户单据流程配置（sys_doc_approval_flow）。按租户维度维护“单据 → 审批流程”的启用配置：
/// 同一租户、同一单据类型与单据标识只允许一条启用记录；单据提交时仅当当前租户存在启用配置且满足发起条件时才发起审批，
/// 未配置或已停用的租户即使其他租户配置了流程也不会走审批。继承全局基类并显式保存 TenantId，便于超级管理员跨租户维护。
/// </summary>
[SugarTable("sys_doc_approval_flow")]
[SugarIndex("ix_sys_doc_approval_flow_scope", nameof(TenantId), OrderByType.Asc, nameof(DocType), OrderByType.Asc, nameof(DocKey), OrderByType.Asc, nameof(Enabled), OrderByType.Asc)]
public class SysDocApprovalFlow : GlobalEntityBase
{
    /// <summary>
    /// 配置所属租户主键（SysTenant.Id），运行时严格按当前登录租户匹配，实现租户间流程配置隔离。
    /// </summary>
    [SugarColumn(ColumnName = "tenant_id", IsNullable = false)]
    public long TenantId { get; set; } = 1;

    /// <summary>
    /// 单据业务对象类型标识（如 form_data 在线表单提交数据、pay_order 支付订单），取值来自已注册的业务对象解析器 BizType。
    /// </summary>
    [SugarColumn(ColumnName = "doc_type", Length = 64, IsNullable = false)]
    public string DocType { get; set; } = string.Empty;

    /// <summary>
    /// 单据标识：在线表单为具体表单定义主键（SysFormDef.Id），其他单据类型使用“*”表示该类型全部单据，也可填写具体单据类型记录主键。
    /// </summary>
    [SugarColumn(ColumnName = "doc_key", Length = 128, IsNullable = false)]
    public string DocKey { get; set; } = "*";

    /// <summary>
    /// 单据显示名称快照，用于列表与条件说明展示。
    /// </summary>
    [SugarColumn(ColumnName = "doc_name", Length = 128, IsNullable = false)]
    public string DocName { get; set; } = string.Empty;

    /// <summary>
    /// 命中的审批流程定义主键（SysApprovalFlow.Id），流程需与配置属于同一租户。
    /// </summary>
    [SugarColumn(ColumnName = "flow_id", IsNullable = false)]
    public long FlowId { get; set; }

    /// <summary>
    /// 是否启用走流程：1 启用（单据提交时命中即发起审批）、0 停用（即使配置了流程也不发起审批）。
    /// </summary>
    [SugarColumn(ColumnName = "enabled", IsNullable = false)]
    public int Enabled { get; set; } = 1;

    /// <summary>
    /// 发起条件字段来源菜单主键（SysMenu.Id）：其数据绑定（sys_menu_data_binding）或菜单主表数据源提供可选字段，条件字段只能从该表/视图真实字段中选择。
    /// </summary>
    [SugarColumn(ColumnName = "menu_id", IsNullable = true)]
    public long? MenuId { get; set; }

    /// <summary>
    /// 发起条件 JSON 数组（TEXT），元素包含 source（主表或表体绑定标识）、field（表/视图列名）、operator（运算符）、value（比较值）；为空表示无条件直接发起。
    /// </summary>
    [SugarColumn(ColumnName = "condition_json", ColumnDataType = "TEXT", IsNullable = true)]
    public string? ConditionJson { get; set; }

    /// <summary>
    /// 配置备注说明，最多 500 字符，可为空。
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 500, IsNullable = true)]
    public string? Remark { get; set; }
}
