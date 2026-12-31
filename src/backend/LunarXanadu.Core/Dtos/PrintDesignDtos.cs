// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Dtos/PrintDesignDtos.cs
// 主要职责：定义菜单数据源绑定、打印模板结构化布局与数据源字段预览相关 DTO，
//           供菜单管理、打印模板设计器与打印渲染/PDF 服务共用。
// ------------------------------------------------------------
using System.ComponentModel.DataAnnotations;

namespace LunarXanadu.Core.Dtos;

/// <summary>数据源对象（数据表或数据库视图）简要信息，用于菜单绑定对象下拉选择。</summary>
public class PrintDataSourceObjectDto
{
    /// <summary>对象名称（SQLite 实际表名或视图名）。</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>对象类型：table 或 view。</summary>
    public string Type { get; set; } = string.Empty;
    /// <summary>字段数量，便于在选项中展示规模。</summary>
    public int ColumnCount { get; set; }
}

/// <summary>数据源字段元数据：包含字段名、数据类型、是否主键、是否可空、注释与默认值。</summary>
public class PrintDataSourceFieldDto
{
    /// <summary>字段名。</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>SQLite 字段类型声明。</summary>
    public string DataType { get; set; } = string.Empty;
    /// <summary>是否为主键。</summary>
    public bool IsPrimaryKey { get; set; }
    /// <summary>是否允许为空。</summary>
    public bool IsNullable { get; set; } = true;
    /// <summary>字段默认值。</summary>
    public string? DefaultValue { get; set; }
    /// <summary>字段中文注释（来自实体注释反射目录，可为空）。</summary>
    public string? Comment { get; set; }
}

/// <summary>
/// 菜单绑定数据源及打印设计所需元数据：包含菜单信息、数据源类型/名称、字段清单与前 3 条示例数据，
/// 供打印模板设计器展示字段面板并进行预览。
/// </summary>
public class PrintMenuDataSourceDto
{
    /// <summary>菜单主键。</summary>
    public long MenuId { get; set; }
    /// <summary>菜单名称。</summary>
    public string MenuName { get; set; } = string.Empty;
    /// <summary>菜单路径。</summary>
    public string? MenuPath { get; set; }
    /// <summary>主表数据源类型：table 或 view（兼容旧单表结构，等同 Bindings 中 IsMaster 项的字段）。</summary>
    public string DataSourceType { get; set; } = string.Empty;
    /// <summary>主表数据源名称（兼容旧单表结构）。</summary>
    public string DataSourceName { get; set; } = string.Empty;
    /// <summary>主表字段元数据列表（兼容旧单表结构）。</summary>
    public List<PrintDataSourceFieldDto> Fields { get; set; } = [];
    /// <summary>主表示例数据（最多 3 行，兼容旧单表结构）。</summary>
    public List<Dictionary<string, object?>> SampleRows { get; set; } = [];
    /// <summary>菜单全部数据绑定列表：第一项为主表，其余为表体（明细表），各自带字段元数据与示例数据。</summary>
    public List<PrintMenuBindingSourceDto> Bindings { get; set; } = [];
}

/// <summary>
/// 菜单单个数据绑定数据源信息：包含绑定名称、主表/表体标识、数据源类型与对象名、
/// 表体与主表关联字段，以及该数据源的字段元数据与最多 3 条示例数据，供打印设计器分组展示字段。
/// </summary>
public class PrintMenuBindingSourceDto
{
    /// <summary>绑定显示名称，菜单内唯一；表体字段在打印模板中使用“绑定名称.字段名”组合键。</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>是否为主表。</summary>
    public bool IsMaster { get; set; }
    /// <summary>数据源类型：table 或 view。</summary>
    public string DataSourceType { get; set; } = string.Empty;
    /// <summary>数据源名称（表名或视图名）。</summary>
    public string DataSourceName { get; set; } = string.Empty;
    /// <summary>表体关联的主表字段名；主表为空。</summary>
    public string? MasterField { get; set; }
    /// <summary>表体自身关联字段名；主表为空。</summary>
    public string? DetailField { get; set; }
    /// <summary>该绑定数据源的字段元数据列表。</summary>
    public List<PrintDataSourceFieldDto> Fields { get; set; } = [];
    /// <summary>该绑定数据源的示例数据（最多 3 行），用于设计器展示与字段预览。</summary>
    public List<Dictionary<string, object?>> SampleRows { get; set; } = [];
}

/// <summary>菜单可绑定数据源菜单摘要（仅包含已配置数据源的页面菜单），供打印模板编辑时选择绑定菜单。</summary>
public class PrintableMenuDto
{
    /// <summary>菜单主键。</summary>
    public long Id { get; set; }
    /// <summary>菜单名称。</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>菜单路径。</summary>
    public string? Path { get; set; }
    /// <summary>绑定的数据源类型：table 或 view。</summary>
    public string DataSourceType { get; set; } = string.Empty;
    /// <summary>绑定的数据源名称（主表数据源）。</summary>
    public string DataSourceName { get; set; } = string.Empty;
    /// <summary>该菜单绑定的数据源总数（含主表与表体），便于打印设计器展示。</summary>
    public int BindingCount { get; set; }
}

/// <summary>结构化打印模板布局配置：纸张、方向、页边距、标题、信息区字段、明细表格列与页脚选项。</summary>
public class PrintLayoutConfig
{
    /// <summary>纸张大小：A4、A5 或 Letter，默认 A4。</summary>
    public string PaperSize { get; set; } = "A4";
    /// <summary>纸张方向：portrait 纵向（默认）或 landscape 横向。</summary>
    public string Orientation { get; set; } = "portrait";
    /// <summary>页边距（毫米），范围 5-40，默认 12。</summary>
    [Range(5, 40, ErrorMessage = "页边距必须在 5-40 毫米之间")]
    public decimal MarginMm { get; set; } = 12;
    /// <summary>打印标题，支持 {{字段名}} 占位符。</summary>
    [StringLength(200, ErrorMessage = "标题长度不能超过 200")]
    public string? Title { get; set; }
    /// <summary>信息区字段列表（单据抬头字段，按两列网格输出，取首条记录值）；主表字段用字段名，表体字段用“绑定名称.字段名”。</summary>
    public List<PrintLayoutFieldDto> InfoFields { get; set; } = [];
    /// <summary>
    /// 明细表格使用的数据绑定名称：为空时使用主表（兼容旧模板）；填写表体绑定名称时，
    /// 按表体关联字段自动查询当前主表记录对应的表体明细行，TableColumns 中的字段取自该绑定数据源。
    /// </summary>
    [StringLength(64, ErrorMessage = "明细表格绑定名称长度不能超过 64")]
    public string? TableBinding { get; set; }
    /// <summary>明细表格列列表（来自 TableBinding 指定数据源的多行记录逐行输出）。</summary>
    public List<PrintLayoutTableColumnDto> TableColumns { get; set; } = [];
    /// <summary>页脚文本，支持 {{字段名}} 占位符。</summary>
    [StringLength(500, ErrorMessage = "页脚长度不能超过 500")]
    public string? FooterText { get; set; }
    /// <summary>是否在页脚显示打印时间，默认 true。</summary>
    public bool ShowPrintTime { get; set; } = true;
    /// <summary>是否显示页码（PDF 输出），默认 true。</summary>
    public bool ShowPageNumber { get; set; } = true;
}

/// <summary>信息区字段配置：字段名与显示标签。</summary>
public class PrintLayoutFieldDto
{
    /// <summary>数据源字段名。</summary>
    [Required(ErrorMessage = "字段名不能为空")]
    [StringLength(128)]
    public string Field { get; set; } = string.Empty;
    /// <summary>显示标签，留空时使用字段名。</summary>
    [StringLength(128)]
    public string? Label { get; set; }
}

/// <summary>明细表格列配置：字段名、显示标签与相对列宽。</summary>
public class PrintLayoutTableColumnDto
{
    /// <summary>数据源字段名。</summary>
    [Required(ErrorMessage = "字段名不能为空")]
    [StringLength(128)]
    public string Field { get; set; } = string.Empty;
    /// <summary>显示标签，留空时使用字段名。</summary>
    [StringLength(128)]
    public string? Label { get; set; }
    /// <summary>相对列宽，范围 1-100，默认 20；渲染时按所有列宽占比分配可用宽度。</summary>
    [Range(1, 100)]
    public int Width { get; set; } = 20;
    /// <summary>单元格对齐方式：left、center 或 right，默认 left。</summary>
    public string Align { get; set; } = "left";
}

/// <summary>打印模板设计器即时预览请求：无需保存模板即可按菜单数据源和布局配置渲染预览 HTML。</summary>
public class PrintDesignPreviewRequest
{
    /// <summary>绑定的菜单主键，必填，菜单需配置数据源。</summary>
    [Range(1, long.MaxValue, ErrorMessage = "请选择绑定菜单")]
    public long MenuId { get; set; }
    /// <summary>结构化布局配置，必填。</summary>
    [Required(ErrorMessage = "布局配置不能为空")]
    public PrintLayoutConfig LayoutConfig { get; set; } = new();
    /// <summary>可选记录 ID，按数据源主键取单条记录；留空时使用数据源前 50 条预览。</summary>
    public long? RecordId { get; set; }
    /// <summary>额外变量覆盖（可选），用于覆盖或补充字段占位符取值。</summary>
    public Dictionary<string, string>? Variables { get; set; }
}
