// ------------------------------------------------------------
// 文件说明：核心实体——V6 数据库视图数据表模型（受控只读数据库视图定义）。
// 主要职责：保存平台级数据库视图元数据与经过安全校验的只读查询 SQL；保存时会在数据库中创建或替换名为 view_{code} 的物理视图，并支持元数据维护与最多 100 行数据预览。
// ------------------------------------------------------------
using SqlSugar;

namespace LunarXanadu.Core.Entities;

/// <summary>
/// 数据库视图定义（sys_db_view，平台级表）。维护受控只读视图的名称、编码、SQL 定义与启停状态；保存时服务层对 SQL 做只读白名单校验（仅允许单条 SELECT 或 WITH 查询，拒绝多语句、注释与写操作关键字），并同步在数据库创建物理视图 view_{code}，删除时同时删除物理视图并软删除元数据。
/// </summary>
[SugarTable("sys_db_view")]
public class SysDbView : GlobalEntityBase
{
    /// <summary>
    /// 视图显示名称，用于管理端列表与预览页面展示。
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 128, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 视图业务编码，统一转小写并在未删除记录中唯一；物理数据库视图名固定由该编码拼接为 view_{code}。
    /// </summary>
    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 经过安全校验与规范化后的只读查询 SQL（TEXT），仅允许以 SELECT 或 WITH 开头的单条查询，不得包含分号多语句、注释或 insert、update、delete 等写操作关键字；用于创建物理视图 view_{code} 及预览查询。
    /// </summary>
    [SugarColumn(ColumnName = "sql_definition", ColumnDataType = "TEXT", IsNullable = false)]
    public string SqlDefinition { get; set; } = string.Empty;

    /// <summary>
    /// 视图用途或数据口径说明，最长 500 字符，可为空。
    /// </summary>
    [SugarColumn(ColumnName = "description", Length = 500, IsNullable = true)]
    public string? Description { get; set; }

    /// <summary>
    /// 视图启用状态：1 启用、0 停用，用于管理端状态筛选与启停控制；物理视图仍随保存同步创建，预览接口不按该字段过滤。
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;
}
