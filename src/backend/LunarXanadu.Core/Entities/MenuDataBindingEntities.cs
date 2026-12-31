// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Entities/MenuDataBindingEntities.cs
// 主要职责：定义菜单数据绑定实体 SysMenuDataBinding，用于页面菜单绑定主表与多个表体（明细表），
//           记录数据源类型/对象名、主表标识以及表体与主表的关联字段，供菜单管理与打印模板数据源读取。
// ------------------------------------------------------------
using SqlSugar;

namespace LunarXanadu.Core.Entities;

/// <summary>
/// 菜单数据绑定（sys_menu_data_binding）：一个页面菜单可绑定一张主表（IsMaster=true）与多张表体明细表，
/// 表体通过 MasterField 与 DetailField 指定与主表的关联字段；同一菜单下所有绑定按 Sort、Id 排序。
/// 继承 GlobalEntityBase 表示菜单数据绑定为全局共享配置，与 SysMenu 一致不参与租户隔离。
/// </summary>
[SugarTable("sys_menu_data_binding")]
[SugarIndex("ix_sys_menu_data_binding_menu_id", nameof(MenuId), OrderByType.Asc)]
public class SysMenuDataBinding : GlobalEntityBase
{
    /// <summary>
    /// 所属页面菜单主键（SysMenu.Id），绑定随菜单保存同步维护并在删除菜单时一并清理。
    /// </summary>
    [SugarColumn(ColumnName = "menu_id", IsNullable = false)]
    public long MenuId { get; set; }

    /// <summary>
    /// 绑定显示名称（菜单内唯一，例如“主表”“表体”），用于打印模板字段面板分组与表体字段键前缀；
    /// 名称不允许包含英文句点，以便使用“绑定名称.字段名”组合表体字段键。
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 是否为主表：同一菜单有绑定时必须且只能有一个主表，其余均为表体（明细表）。
    /// </summary>
    [SugarColumn(ColumnName = "is_master", IsNullable = false)]
    public bool IsMaster { get; set; }

    /// <summary>
    /// 数据源类型：table 数据表、view 数据库视图。
    /// </summary>
    [SugarColumn(ColumnName = "data_source_type", Length = 16, IsNullable = false)]
    public string DataSourceType { get; set; } = string.Empty;

    /// <summary>
    /// 数据源名称（SQLite 实际表名或视图名）。
    /// </summary>
    [SugarColumn(ColumnName = "data_source_name", Length = 128, IsNullable = false)]
    public string DataSourceName { get; set; } = string.Empty;

    /// <summary>
    /// 表体关联的主表字段名：仅表体（IsMaster=false）使用，必须存在于主表数据源字段中；主表为空。
    /// </summary>
    [SugarColumn(ColumnName = "master_field", Length = 128, IsNullable = true)]
    public string? MasterField { get; set; }

    /// <summary>
    /// 表体自身关联字段名：仅表体（IsMaster=false）使用，查询表体数据时按“DetailField = 主表 MasterField 值”关联；主表为空。
    /// </summary>
    [SugarColumn(ColumnName = "detail_field", Length = 128, IsNullable = true)]
    public string? DetailField { get; set; }

    /// <summary>
    /// 绑定排序值：较小的排在前面，通常主表为 0，表体按维护顺序递增。
    /// </summary>
    [SugarColumn(ColumnName = "sort", IsNullable = false)]
    public int Sort { get; set; }
}
