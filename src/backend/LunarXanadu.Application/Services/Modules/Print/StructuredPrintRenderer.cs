// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Modules/Print/StructuredPrintRenderer.cs
// 主要职责：将结构化打印布局配置（纸张、信息区、明细表格、页脚）与数据源行数据渲染为可打印 HTML，
//           所有单元格内容均经过 HTML 编码，标题与页脚占位符使用首条记录字段值替换。
// ------------------------------------------------------------
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Application.Services.Modules.Print;

/// <summary>结构化打印文档模型：打印模板服务查询数据源后组装，供 HTML 渲染与 PDF 绘制共用。</summary>
public class PrintStructuredDocument
{
    /// <summary>经过校验和规范化的布局配置。</summary>
    public PrintLayoutConfig Layout { get; set; } = new();
    /// <summary>菜单名称，作为默认标题回退值。</summary>
    public string MenuName { get; set; } = string.Empty;
    /// <summary>数据源返回的数据行，列名使用大小写不敏感字典。</summary>
    public List<Dictionary<string, object?>> Rows { get; set; } = [];
    /// <summary>标题与页脚占位符取值字典（首行字段值加额外变量覆盖）。</summary>
    public Dictionary<string, string> Variables { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>打印时间，渲染时统一生成一次，避免 HTML 与 PDF 时间不一致。</summary>
    public DateTime PrintTime { get; set; } = DateTime.Now;
}

/// <summary>结构化打印 HTML 渲染器：输出带纸张尺寸、页边距与打印样式表的完整片段。</summary>
public static class StructuredPrintRenderer
{
    /// <summary>标题与页脚中的 {{字段名}} 占位符匹配规则。</summary>
    private static readonly Regex PlaceholderRegex = new(@"\{\{\s*([a-zA-Z0-9_.-]+)\s*\}\}", RegexOptions.Compiled);

    /// <summary>把纸张名称与方向转换为毫米尺寸；未知纸张回退 A4。</summary>
    public static (double WidthMm, double HeightMm) GetPaperSize(PrintLayoutConfig layout)
    {
        var (width, height) = (layout.PaperSize ?? "A4").Trim().ToUpperInvariant() switch
        {
            "A5" => (148d, 210d),
            "LETTER" => (215.9d, 279.4d),
            _ => (210d, 297d)
        };
        return string.Equals(layout.Orientation, "landscape", StringComparison.OrdinalIgnoreCase)
            ? (height, width)
            : (width, height);
    }

    /// <summary>渲染结构化打印 HTML 片段：包含 @page 纸张与边距样式、标题、两列信息网格、明细表格与页脚。</summary>
    public static string BuildHtml(PrintStructuredDocument doc)
    {
        var layout = doc.Layout;
        var (widthMm, heightMm) = GetPaperSize(layout);
        var margin = (double)Math.Clamp(layout.MarginMm, 5, 40);
        var marginCss = margin.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        var widthCss = widthMm.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        var heightCss = heightMm.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        var title = ResolveText(layout.Title, doc.Variables);
        if (string.IsNullOrWhiteSpace(title)) title = string.IsNullOrWhiteSpace(doc.MenuName) ? "打印单据" : doc.MenuName;
        var builder = new StringBuilder();
        builder.Append("<style>");
        builder.Append($"@page{{size:{widthCss}mm {heightCss}mm;margin:{marginCss}mm;}}");
        builder.Append("html,body{margin:0;padding:0;}");
        builder.Append($"body{{font-family:'Microsoft YaHei','SimSun',sans-serif;font-size:12px;color:#222;padding:{marginCss}mm;box-sizing:border-box;}}");
        builder.Append(".printer-title{font-size:20px;font-weight:700;text-align:center;margin:0 0 12px;letter-spacing:1px;}");
        builder.Append(".printer-info{width:100%;border-collapse:collapse;margin-bottom:10px;table-layout:fixed;}");
        builder.Append(".printer-info th,.printer-info td{border:1px solid #444;padding:5px 8px;text-align:left;word-break:break-all;vertical-align:top;}");
        builder.Append(".printer-info th{background:#f3f4f6;font-weight:600;width:16%;}");
        builder.Append(".printer-table{width:100%;border-collapse:collapse;table-layout:fixed;}");
        builder.Append(".printer-table th,.printer-table td{border:1px solid #444;padding:5px 6px;word-break:break-all;vertical-align:top;}");
        builder.Append(".printer-table th{background:#f3f4f6;font-weight:600;}");
        builder.Append(".printer-table thead{display:table-header-group;}");
        builder.Append(".printer-table tr{page-break-inside:avoid;}");
        builder.Append(".printer-footer{margin-top:14px;border-top:1px solid #999;padding-top:6px;font-size:11px;color:#555;display:flex;justify-content:space-between;gap:12px;}");
        builder.Append(".printer-empty{text-align:center;color:#888;padding:18px;border:1px dashed #bbb;}");
        builder.Append("</style>");
        builder.Append($"<h1 class=\"printer-title\">{Encode(title)}</h1>");

        if (layout.InfoFields.Count > 0)
        {
            var firstRow = doc.Rows.Count > 0 ? doc.Rows[0] : new Dictionary<string, object?>();
            builder.Append("<table class=\"printer-info\"><tbody>");
            for (var i = 0; i < layout.InfoFields.Count; i += 2)
            {
                builder.Append("<tr>");
                AppendInfoCell(builder, layout.InfoFields[i], firstRow, doc.Variables, doc.Rows.Count > 0);
                if (i + 1 < layout.InfoFields.Count)
                {
                    AppendInfoCell(builder, layout.InfoFields[i + 1], firstRow, doc.Variables, doc.Rows.Count > 0);
                }
                else
                {
                    builder.Append("<th></th><td></td>");
                }

                builder.Append("</tr>");
            }

            builder.Append("</tbody></table>");
        }

        if (layout.TableColumns.Count > 0)
        {
            var totalWidth = layout.TableColumns.Sum(x => Math.Max(1, x.Width));
            builder.Append("<table class=\"printer-table\"><colgroup>");
            foreach (var column in layout.TableColumns)
            {
                var percent = Math.Max(1, column.Width) * 100d / totalWidth;
                builder.Append($"<col style=\"width:{percent.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)}%\" />");
            }

            builder.Append("</colgroup><thead><tr>");
            foreach (var column in layout.TableColumns)
            {
                builder.Append($"<th style=\"text-align:{NormalizeAlign(column.Align)}\">{Encode(LabelOf(column.Label, column.Field))}</th>");
            }

            builder.Append("</tr></thead><tbody>");
            if (doc.Rows.Count == 0)
            {
                builder.Append($"<tr><td colspan=\"{layout.TableColumns.Count}\" style=\"text-align:center;color:#888\">暂无数据</td></tr>");
            }

            foreach (var row in doc.Rows)
            {
                builder.Append("<tr>");
                foreach (var column in layout.TableColumns)
                {
                    var value = ReadValue(row, doc.Variables, column.Field);
                    builder.Append($"<td style=\"text-align:{NormalizeAlign(column.Align)}\">{Encode(value)}</td>");
                }

                builder.Append("</tr>");
            }

            builder.Append("</tbody></table>");
        }
        else if (doc.Rows.Count == 0)
        {
            builder.Append("<div class=\"printer-empty\">暂无数据</div>");
        }

        var footerText = ResolveText(layout.FooterText, doc.Variables);
        var printTimeText = layout.ShowPrintTime ? $"打印时间：{doc.PrintTime:yyyy-MM-dd HH:mm:ss}" : string.Empty;
        if (!string.IsNullOrWhiteSpace(footerText) || printTimeText.Length > 0)
        {
            builder.Append("<div class=\"printer-footer\">");
            builder.Append($"<span>{Encode(footerText)}</span>");
            builder.Append($"<span>{Encode(printTimeText)}</span>");
            builder.Append("</div>");
        }

        return builder.ToString();
    }

    /// <summary>读取数据行字段值并转为打印文本；字段不存在时回退到额外变量字典。</summary>
    public static string ReadValue(Dictionary<string, object?> row, Dictionary<string, string> variables, string field)
    {
        if (row.TryGetValue(field, out var value))
        {
            return PrintDataSourceService.FormatValue(value);
        }

        return variables.TryGetValue(field, out var variable) ? variable : string.Empty;
    }

    /// <summary>将含占位符的文本按变量字典替换，变量值不参与二次解析。</summary>
    public static string ResolveText(string? template, Dictionary<string, string> variables)
    {
        if (string.IsNullOrWhiteSpace(template)) return string.Empty;
        return PlaceholderRegex.Replace(template, match =>
            variables.TryGetValue(match.Groups[1].Value, out var value) ? value : match.Value);
    }

    /// <summary>字段标签为空时回退到字段名本身。</summary>
    public static string LabelOf(string? label, string field)
        => string.IsNullOrWhiteSpace(label) ? field : label!;

    /// <summary>规范化对齐方式：仅接受 left、center、right，其余回退 left。</summary>
    public static string NormalizeAlign(string? align)
    {
        var normalized = (align ?? string.Empty).Trim().ToLowerInvariant();
        return normalized is "center" or "right" ? normalized : "left";
    }

    /// <summary>HTML 编码，防止数据值或标签中的尖括号、引号破坏打印结构。</summary>
    public static string Encode(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);

    /// <summary>追加单个信息区字段的标签与值单元格。</summary>
    private static void AppendInfoCell(
        StringBuilder builder,
        PrintLayoutFieldDto field,
        Dictionary<string, object?> firstRow,
        Dictionary<string, string> variables,
        bool hasRow)
    {
        var value = hasRow ? ReadValue(firstRow, variables, field.Field) : (variables.TryGetValue(field.Field, out var v) ? v : string.Empty);
        builder.Append($"<th>{Encode(LabelOf(field.Label, field.Field))}</th><td>{Encode(value)}</td>");
    }
}
