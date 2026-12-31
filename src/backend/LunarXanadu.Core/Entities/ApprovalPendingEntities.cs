// ------------------------------------------------------------
// 文件说明：核心实体——系统菜单单据新增审批待生效记录（ApprovalPendingEntities.cs）
// 主要职责：定义 SysApprovalPendingBiz 实体，保存菜单单据新增时被审批流程拦截的待生效业务数据、
//           对应审批实例与生效状态；审批通过后回写生效业务主键，驳回/撤回时作废不生效。
// ------------------------------------------------------------
using SqlSugar;

namespace LunarXanadu.Core.Entities;

/// <summary>
/// 系统菜单单据新增审批待生效记录（sys_approval_pending_biz）。
/// 当页面菜单绑定了启用的系统菜单单据审批流程时，新增操作不直接写入业务表，而是保存待生效数据并发起审批；
/// 审批通过事件触发后执行业务生效并回写 AppliedBizId，审批驳回或撤回时仅更新状态、不写入业务表。
/// 密码等敏感字段在入库前已转为不可逆哈希，不保存明文。
/// </summary>
[SugarTable("sys_approval_pending_biz")]
[SugarIndex("ix_sys_approval_pending_biz_instance", nameof(InstanceId), OrderByType.Asc)]
[SugarIndex("ix_sys_approval_pending_biz_scope", nameof(TenantId), OrderByType.Asc, nameof(TableName), OrderByType.Asc, nameof(Status), OrderByType.Asc)]
public class SysApprovalPendingBiz : EntityBase
{
    /// <summary>单据类型标识：当前用于 sys_menu（系统菜单单据）。</summary>
    [SugarColumn(ColumnName = "doc_type", Length = 64, IsNullable = false)]
    public string DocType { get; set; } = string.Empty;

    /// <summary>单据标识：系统菜单单据为具体菜单主键字符串（SysMenu.Id）。</summary>
    [SugarColumn(ColumnName = "doc_key", Length = 128, IsNullable = false)]
    public string DocKey { get; set; } = string.Empty;

    /// <summary>命中的系统菜单主键（SysMenu.Id），用于回溯是哪个菜单页面的新增审批。</summary>
    [SugarColumn(ColumnName = "menu_id", IsNullable = false)]
    public long MenuId { get; set; }

    /// <summary>待写入的业务表名（例如 sys_user），审批通过后由对应业务处理器据此选择生效逻辑。</summary>
    [SugarColumn(ColumnName = "table_name", Length = 128, IsNullable = false)]
    public string TableName { get; set; } = string.Empty;

    /// <summary>审批申请标题，展示在审批中心与待办列表中。</summary>
    [SugarColumn(ColumnName = "title", Length = 200, IsNullable = false)]
    public string Title { get; set; } = string.Empty;

    /// <summary>待生效业务数据 JSON：保存经过预校验并脱敏（密码为哈希）的创建请求字段，审批通过后据此执行业务写入。</summary>
    [SugarColumn(ColumnName = "payload_json", ColumnDataType = "TEXT", IsNullable = false)]
    public string PayloadJson { get; set; } = "{}";

    /// <summary>关联的审批实例主键（SysApprovalInstance.Id），审批状态变更事件按该字段定位待生效记录。</summary>
    [SugarColumn(ColumnName = "instance_id", IsNullable = false)]
    public long InstanceId { get; set; }

    /// <summary>生效状态：0 待生效（审批中）、1 已生效、2 已作废（审批驳回或撤回）、3 生效失败。</summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; }

    /// <summary>审批通过并生效后创建的业务记录主键（例如新用户 SysUser.Id）；未生效时为 null。</summary>
    [SugarColumn(ColumnName = "applied_biz_id", IsNullable = true)]
    public long? AppliedBizId { get; set; }

    /// <summary>生效结果或失败原因说明，最多 500 字符。</summary>
    [SugarColumn(ColumnName = "result_message", Length = 500, IsNullable = true)]
    public string? ResultMessage { get; set; }
}
