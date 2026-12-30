using SqlSugar;

namespace LunarXanadu.Core.Entities;

/// <summary>数据库视图定义（平台级）。</summary>
[SugarTable("sys_db_view")]
public class SysDbView : GlobalEntityBase
{
    [SugarColumn(ColumnName = "name", Length = 128, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "sql_definition", ColumnDataType = "TEXT", IsNullable = false)]
    public string SqlDefinition { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "description", Length = 500, IsNullable = true)]
    public string? Description { get; set; }

    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;
}
