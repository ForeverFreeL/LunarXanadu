// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Entities/V6Entities.cs（核心领域模型、DTO、通用配置与抽象接口）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using SqlSugar;

namespace LunarXanadu.Core.Entities;

/// <summary>数据库视图定义（平台级）。</summary>
[SugarTable("sys_db_view")]
public class SysDbView : GlobalEntityBase
{
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 128, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Code 属性：编码
    /// </summary>
    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// SqlDefinition 属性：SQL Definition
    /// </summary>
    [SugarColumn(ColumnName = "sql_definition", ColumnDataType = "TEXT", IsNullable = false)]
    public string SqlDefinition { get; set; } = string.Empty;

    /// <summary>
    /// Description 属性：描述
    /// </summary>
    [SugarColumn(ColumnName = "description", Length = 500, IsNullable = true)]
    public string? Description { get; set; }

    /// <summary>
    /// Status 属性：状态
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;
}
