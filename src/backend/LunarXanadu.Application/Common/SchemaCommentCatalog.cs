// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Common/SchemaCommentCatalog.cs
// 主要职责：反射 Core 层 SqlSugar 实体及其 XML 文档注释，为数据库表与字段提供中文业务说明，
//           供代码生成器与菜单编码规则选表/选字段界面展示，解决 SQLite 表结构本身不保存注释的问题。
// ------------------------------------------------------------
using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using SqlSugar;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Common;

/// <summary>
/// 数据库表/字段注释目录：启动后首次访问时扫描 Core 程序集实体的 [SugarTable]/[SugarColumn] 映射及 LunarXanadu.Core.xml 注释，
/// 建立“表名 -> 表注释”和“表名.字段名 -> 字段注释”只读缓存；无实体或注释缺失时使用常见审计字段兜底说明。
/// </summary>
public static class SchemaCommentCatalog
{
    /// <summary>
    /// 常见框架字段的兜底中文说明，用于实体未显式注释或迁移中额外添加的通用审计列。
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> CommonColumnComments = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["id"] = "主键编号",
        ["tenant_id"] = "所属租户编号",
        ["create_by"] = "创建人账号",
        ["create_time"] = "创建时间",
        ["update_by"] = "更新人账号",
        ["update_time"] = "最近更新时间",
        ["is_deleted"] = "是否软删除",
        ["remark"] = "备注说明",
        ["status"] = "状态：1 启用、0 禁用",
        ["sort"] = "排序值，数值越小越靠前",
        ["name"] = "名称",
        ["code"] = "业务编码",
        ["type"] = "类型",
        ["title"] = "标题"
    };

    /// <summary>
    /// 懒加载的表注释字典，键为数据库表名（如 sys_menu），值为实体类 XML 摘要整理后的中文说明。
    /// </summary>
    private static readonly Lazy<IReadOnlyDictionary<string, string>> TableComments = new(BuildTableComments);

    /// <summary>
    /// 懒加载的字段注释字典，外层键为数据库表名，内层键为数据库列名，值为属性 XML 摘要整理后的中文说明。
    /// </summary>
    private static readonly Lazy<IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>> ColumnComments = new(BuildColumnComments);

    /// <summary>
    /// 获取指定数据表的中文注释；无对应实体或 XML 注释时返回“数据表 {tableName}”兜底文本。
    /// </summary>
    public static string GetTableComment(string tableName)
    {
        if (string.IsNullOrWhiteSpace(tableName))
        {
            return string.Empty;
        }

        return TableComments.Value.TryGetValue(tableName, out var comment) && !string.IsNullOrWhiteSpace(comment)
            ? comment
            : $"数据表 {tableName}";
    }

    /// <summary>
    /// 获取指定表字段的中文注释；优先返回实体属性 XML 摘要，其次返回常见审计字段说明，否则回退为字段名本身。
    /// </summary>
    public static string GetColumnComment(string tableName, string columnName)
    {
        if (string.IsNullOrWhiteSpace(columnName))
        {
            return string.Empty;
        }

        if (ColumnComments.Value.TryGetValue(tableName ?? string.Empty, out var tableColumns)
            && tableColumns.TryGetValue(columnName, out var comment)
            && !string.IsNullOrWhiteSpace(comment))
        {
            return comment;
        }

        return CommonColumnComments.TryGetValue(columnName, out var fallback) ? fallback : columnName;
    }

    /// <summary>
    /// 构建表注释映射：遍历 Core 程序集中全部带 [SugarTable] 的实体类，读取类 XML summary 并清理多余空白。
    /// </summary>
    private static IReadOnlyDictionary<string, string> BuildTableComments()
    {
        var summaries = LoadXmlSummaries();
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var type in typeof(SysUser).Assembly.GetTypes())
        {
            var table = type.GetCustomAttribute<SugarTable>();
            if (table is null || string.IsNullOrWhiteSpace(table.TableName))
            {
                continue;
            }

            var comment = summaries.TryGetValue($"T:{type.FullName}", out var raw) ? CleanSummary(raw) : string.Empty;
            if (!string.IsNullOrWhiteSpace(comment))
            {
                result[table.TableName] = comment;
            }
        }

        return result;
    }

    /// <summary>
    /// 构建字段注释映射：遍历实体类的全部公共实例属性及其 [SugarColumn]，按“实体声明类型 + 属性名”查找 XML 摘要，
    /// 同时支持派生实体继承自 EntityBase/GlobalEntityBase 的公共字段注释。
    /// </summary>
    private static IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> BuildColumnComments()
    {
        var summaries = LoadXmlSummaries();
        var result = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var type in typeof(SysUser).Assembly.GetTypes())
        {
            var table = type.GetCustomAttribute<SugarTable>();
            if (table is null || string.IsNullOrWhiteSpace(table.TableName))
            {
                continue;
            }

            var columns = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                var column = property.GetCustomAttribute<SugarColumn>();
                if (column is null || string.IsNullOrWhiteSpace(column.ColumnName))
                {
                    continue;
                }

                var declaringType = property.DeclaringType ?? type;
                var comment = summaries.TryGetValue($"P:{declaringType.FullName}.{property.Name}", out var raw)
                    ? CleanSummary(raw)
                    : string.Empty;
                if (string.IsNullOrWhiteSpace(comment))
                {
                    comment = CommonColumnComments.TryGetValue(column.ColumnName, out var fallback) ? fallback : string.Empty;
                }

                if (!string.IsNullOrWhiteSpace(comment))
                {
                    columns[column.ColumnName] = comment;
                }
            }

            result[table.TableName] = columns;
        }

        return result.ToDictionary(
            pair => pair.Key,
            pair => (IReadOnlyDictionary<string, string>)pair.Value,
            StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 读取 Core 程序集同目录下 LunarXanadu.Core.xml 文档文件，把 member name 映射到 summary 原始文本；
    /// 文件不存在或解析失败时返回空字典，不影响表结构与代码生成主流程。
    /// </summary>
    private static Dictionary<string, string> LoadXmlSummaries()
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        var xmlPath = Path.Combine(AppContext.BaseDirectory, "LunarXanadu.Core.xml");
        if (!File.Exists(xmlPath))
        {
            return result;
        }

        try
        {
            var document = XDocument.Load(xmlPath);
            foreach (var member in document.Descendants("member"))
            {
                var name = member.Attribute("name")?.Value;
                var summary = member.Element("summary")?.Value;
                if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(summary))
                {
                    result[name] = summary;
                }
            }
        }
        catch
        {
            // XML 注释仅用于界面展示，读取失败时降级使用字段兜底说明，不阻塞业务运行
        }

        return result;
    }

    /// <summary>
    /// 整理 XML summary 文本：折叠换行与连续空白，去除参数引用标签残留空白，并限制最大长度 260 字符避免表格单元格过长。
    /// </summary>
    private static string CleanSummary(string raw)
    {
        var text = Regex.Replace(raw ?? string.Empty, @"\s+", " ").Trim();
        if (text.Length > 260)
        {
            text = text[..257] + "...";
        }

        return text;
    }
}
