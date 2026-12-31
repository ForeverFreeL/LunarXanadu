// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/SystemManagement/FilePreviewBuilder.cs（文件在线预览解析工具）
// 主要职责：把服务端可结构化解析的文件字节转换为前端可安全渲染的预览模型：
//           1. docx 通过 OOXML 包内 word/document.xml 解析段落/标题/列表/表格并输出已转义 HTML；
//           2. doc 通过 WordDocTextExtractor 提取旧版 Word 二进制文本；
//           3. xls/xlsx 通过 ExcelDataReader 读取工作表与单元格显示值，输出有行/列上限的二维表格；
//           4. zip/rar 通过 SharpCompress 列出压缩包内部条目，不解压落盘。
//           所有解析均带容量上限，避免超大文件或恶意压缩包耗尽内存/界面卡死。
// ------------------------------------------------------------
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using b2xtranslator.txt;
using ExcelDataReader;
using SharpCompress.Archives;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Application.Services.Framework.SystemManagement;

/// <summary>
/// 文件在线预览解析器：按文件扩展名分派到 Office 文档或压缩包解析流程，
/// 输出结构统一为 FilePreviewDto，由 FileService 在复核文件访问权限后调用。
/// </summary>
internal static class FilePreviewBuilder
{
    /// <summary>文档预览 HTML / 文本最大字符数，超过后截断并标记 Truncated，防止超大文档拖垮响应。</summary>
    private const int MaxTextLength = 200_000;
    /// <summary>docx 最多解析的正文块数量上限（段落 + 表格）。</summary>
    private const int MaxDocxBlocks = 1500;
    /// <summary>电子表格最多返回的工作表数量。</summary>
    private const int MaxSheets = 20;
    /// <summary>单个工作表最多返回的行数。</summary>
    private const int MaxSheetRows = 300;
    /// <summary>单个工作表最多返回的列数。</summary>
    private const int MaxSheetColumns = 50;
    /// <summary>压缩包最多列出的条目数量。</summary>
    private const int MaxArchiveEntries = 500;

    /// <summary>WordprocessingML 主命名空间，用于读取 docx 的 document.xml 标签。</summary>
    private static readonly XNamespace WordNs = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    /// <summary>
    /// 构建指定文件的预览结果：调用方已读取完整文件字节并校验访问权限。
    /// 仅支持 doc/docx/xls/xlsx/zip/rar，其余类型抛出参数异常供上层提示。
    /// </summary>
    /// <param name="extension">文件扩展名（统一小写，包含前导点）。</param>
    /// <param name="bytes">完整文件字节内容。</param>
    /// <returns>结构化预览模型。</returns>
    public static FilePreviewDto Build(string extension, byte[] bytes) => extension switch
    {
        ".docx" => BuildDocx(bytes),
        ".doc" => BuildLegacyDoc(bytes),
        ".xls" or ".xlsx" => BuildWorkbook(bytes),
        ".zip" or ".rar" => BuildArchive(bytes),
        _ => throw new BusinessException("该文件类型不支持结构化解析")
    };

    /// <summary>
    /// 解析 docx 文档：打开 OOXML 压缩包读取 word/document.xml，按正文顺序遍历段落与表格，
    /// 仅提取文字与基础格式（标题、加粗、斜体、删除线、列表），所有文本经 HTML 转义后拼接为安全 HTML。
    /// </summary>
    /// <param name="bytes">docx 文件字节。</param>
    /// <returns>Kind=html 的预览模型，包含转义后的文档 HTML。</returns>
    private static FilePreviewDto BuildDocx(byte[] bytes)
    {
        try
        {
            using var stream = new MemoryStream(bytes, writable: false);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: false);
            // OOXML 主文档固定位于 word/document.xml，找到后加载 XML；缺失或损坏视为文档解析失败。
            var entry = archive.GetEntry("word/document.xml");
            if (entry is null)
            {
                throw new BusinessException("文档解析失败：缺少正文内容");
            }

            using var entryStream = entry.Open();
            // 禁止 DTD 解析并限制单个 XML 字符数，避免恶意 docx 通过外部实体或超大正文造成安全风险。
            var readerSettings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = MaxTextLength * 5
            };
            using var xmlReader = XmlReader.Create(entryStream, readerSettings);
            var document = XDocument.Load(xmlReader);
            var body = document.Root?.Element(WordNs + "body");
            if (body is null)
            {
                return new FilePreviewDto { Kind = "html", Html = string.Empty };
            }

            var html = new StringBuilder();
            var truncated = false;
            var blockCount = 0;

            // 正文可能包含段落、表格以及内容控件（sdt），逐块渲染并在达到输出上限时提前结束。
            foreach (var element in body.Elements())
            {
                if (blockCount >= MaxDocxBlocks || html.Length >= MaxTextLength)
                {
                    truncated = true;
                    break;
                }

                AppendDocxBodyElement(element, html, ref blockCount, ref truncated);
            }

            return new FilePreviewDto
            {
                Kind = "html",
                Html = html.ToString(),
                Truncated = truncated
            };
        }
        catch (BusinessException)
        {
            throw;
        }
        catch
        {
            throw new BusinessException("Word 文档解析失败，文件可能已损坏或格式不受支持");
        }
    }

    /// <summary>
    /// 把 docx 正文中的单个块元素（段落、表格或内容控件）追加到输出 HTML，并维护块计数与截断上限。
    /// </summary>
    private static void AppendDocxBodyElement(XElement element, StringBuilder html, ref int blockCount, ref bool truncated)
    {
        if (element.Name == WordNs + "p")
        {
            blockCount++;
            AppendParagraph(element, html, ref truncated);
            return;
        }

        if (element.Name == WordNs + "tbl")
        {
            blockCount++;
            AppendTable(element, html, ref truncated);
            return;
        }

        if (element.Name == WordNs + "sdt")
        {
            // 内容控件内部仍可嵌套段落或表格，展开 sdtContent 递归处理。
            var content = element.Element(WordNs + "sdtContent");
            if (content is not null)
            {
                foreach (var child in content.Elements())
                {
                    if (blockCount >= MaxDocxBlocks || html.Length >= MaxTextLength)
                    {
                        truncated = true;
                        break;
                    }

                    AppendDocxBodyElement(child, html, ref blockCount, ref truncated);
                }
            }
        }
    }

    /// <summary>
    /// 渲染 docx 段落：根据段落样式推断标题级别，识别列表段落，并按下划线/加粗/斜体/删除线组合 run 文本。
    /// </summary>
    private static void AppendParagraph(XElement paragraph, StringBuilder html, ref bool truncated)
    {
        var style = paragraph.Element(WordNs + "pPr")?.Element(WordNs + "pStyle")?.Attribute(WordNs + "val")?.Value ?? string.Empty;
        var isListItem = paragraph.Element(WordNs + "pPr")?.Element(WordNs + "numPr") is not null;
        var headingLevel = ResolveHeadingLevel(style);

        var content = new StringBuilder();
        foreach (var run in paragraph.Descendants(WordNs + "r"))
        {
            AppendRun(run, content);
        }

        if (content.Length == 0)
        {
            // 保留空段落占位，避免文档段落间距全部丢失。
            html.Append("<p class=\"doc-empty\">&nbsp;</p>");
            return;
        }

        if (headingLevel > 0)
        {
            html.Append($"<h{headingLevel}>{content}</h{headingLevel}>");
        }
        else if (isListItem)
        {
            html.Append("<p class=\"doc-list-item\">• ").Append(content).Append("</p>");
        }
        else
        {
            html.Append("<p>").Append(content).Append("</p>");
        }

        if (html.Length >= MaxTextLength)
        {
            truncated = true;
        }
    }

    /// <summary>
    /// 根据 Word 段落样式标识解析标题级别：兼容 Heading1/标题 1 等常见命名，无法识别时返回 0 表示普通段落。
    /// </summary>
    private static int ResolveHeadingLevel(string style)
    {
        if (string.IsNullOrWhiteSpace(style))
        {
            return 0;
        }

        var normalized = style.Trim().ToLowerInvariant();
        if (normalized is "title" or "标题")
        {
            return 1;
        }

        if (normalized.StartsWith("heading") || normalized.StartsWith("标题"))
        {
            var digits = new string(normalized.Where(char.IsDigit).ToArray());
            if (int.TryParse(digits, out var level) && level >= 1 && level <= 6)
            {
                return level;
            }
        }

        return 0;
    }

    /// <summary>
    /// 渲染单个 run：读取加粗、斜体、删除线属性并组合文本节点、换行与 Tab 制表符，所有文本统一 HTML 转义。
    /// </summary>
    private static void AppendRun(XElement run, StringBuilder output)
    {
        var runProperties = run.Element(WordNs + "rPr");
        var isBold = HasOnOffProperty(runProperties?.Element(WordNs + "b"));
        var isItalic = HasOnOffProperty(runProperties?.Element(WordNs + "i"));
        var isStrike = HasOnOffProperty(runProperties?.Element(WordNs + "strike"));

        var text = new StringBuilder();
        foreach (var node in run.Elements())
        {
            if (node.Name == WordNs + "t")
            {
                text.Append(node.Value);
            }
            else if (node.Name == WordNs + "tab")
            {
                text.Append("    ");
            }
            else if (node.Name == WordNs + "br" || node.Name == WordNs + "cr")
            {
                text.Append('\n');
            }
        }

        if (text.Length == 0)
        {
            return;
        }

        var encoded = WebUtility.HtmlEncode(text.ToString()).Replace("\n", "<br/>");
        if (isStrike)
        {
            encoded = $"<s>{encoded}</s>";
        }

        if (isItalic)
        {
            encoded = $"<em>{encoded}</em>";
        }

        if (isBold)
        {
            encoded = $"<strong>{encoded}</strong>";
        }

        output.Append(encoded);
    }

    /// <summary>
    /// 判断 OOXML 开关属性是否开启：元素存在且 val 不是 0/false/off 即视为启用。
    /// </summary>
    private static bool HasOnOffProperty(XElement? property)
    {
        if (property is null)
        {
            return false;
        }

        var value = property.Attribute(WordNs + "val")?.Value;
        return string.IsNullOrEmpty(value)
            || !(value.Equals("0", StringComparison.OrdinalIgnoreCase)
                || value.Equals("false", StringComparison.OrdinalIgnoreCase)
                || value.Equals("off", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// 渲染 docx 表格：逐行逐单元格提取文本（单元格内多段落使用换行分隔），输出带边框样式的只读 HTML 表格。
    /// </summary>
    private static void AppendTable(XElement table, StringBuilder html, ref bool truncated)
    {
        html.Append("<table class=\"doc-table\"><tbody>");
        var rowCount = 0;
        foreach (var row in table.Elements(WordNs + "tr"))
        {
            // 单个表格最多渲染 200 行，防止超大表格撑破弹窗。
            if (rowCount >= 200 || html.Length >= MaxTextLength)
            {
                truncated = true;
                break;
            }

            rowCount++;
            html.Append("<tr>");
            foreach (var cell in row.Elements(WordNs + "tc"))
            {
                var cellText = new StringBuilder();
                foreach (var paragraph in cell.Descendants(WordNs + "p"))
                {
                    var paragraphText = new StringBuilder();
                    foreach (var run in paragraph.Descendants(WordNs + "r"))
                    {
                        AppendRun(run, paragraphText);
                    }

                    if (paragraphText.Length > 0)
                    {
                        if (cellText.Length > 0)
                        {
                            cellText.Append("<br/>");
                        }

                        cellText.Append(paragraphText);
                    }
                }

                html.Append("<td>").Append(cellText).Append("</td>");
            }

            html.Append("</tr>");
        }

        html.Append("</tbody></table>");
    }

    /// <summary>
    /// 解析旧版 .doc 二进制文档：调用 WordDocTextExtractor 提取纯文本（需要文件路径，因此写入临时文件并在 finally 清理）。
    /// 结果按字符上限截断，返回 Kind=text 供前端只读展示。
    /// </summary>
    private static FilePreviewDto BuildLegacyDoc(byte[] bytes)
    {
        var tempPath = Path.Combine(Path.GetTempPath(), $"lx-doc-preview-{Guid.NewGuid():N}.doc");
        try
        {
            File.WriteAllBytes(tempPath, bytes);
            var text = DocTextExtractor.ExtractTextFromFile(tempPath) ?? string.Empty;
            var truncated = text.Length > MaxTextLength;
            if (truncated)
            {
                text = text[..MaxTextLength];
            }

            return new FilePreviewDto
            {
                Kind = "text",
                Text = text,
                Truncated = truncated
            };
        }
        catch
        {
            throw new BusinessException("Word 文档解析失败，文件可能已损坏或格式不受支持");
        }
        finally
        {
            try
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
            catch
            {
                // 临时文件清理失败不影响预览结果，忽略即可。
            }
        }
    }

    /// <summary>
    /// 解析 xls/xlsx 工作簿：使用 ExcelDataReader 顺序读取每个工作表并收集单元格值（自动识别旧版 xls 与新版 xlsx），
    /// 限制工作表数量、行数、列数并标记截断，返回 Kind=sheets 供前端按工作表切换查看。
    /// </summary>
    private static FilePreviewDto BuildWorkbook(byte[] bytes)
    {
        try
        {
            // ExcelDataReader 读取旧版 xls 时依赖系统代码页（如 GBK/Windows-1252），首次使用前注册代码页提供器。
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            using var stream = new MemoryStream(bytes, writable: false);
            using var reader = ExcelReaderFactory.CreateReader(stream, new ExcelReaderConfiguration
            {
                LeaveOpen = true
            });

            var sheets = new List<FilePreviewSheetDto>();
            var truncated = false;
            var sheetIndex = 0;

            do
            {
                if (sheetIndex >= MaxSheets)
                {
                    truncated = true;
                    break;
                }

                sheetIndex++;
                var sheetDto = new FilePreviewSheetDto
                {
                    Name = string.IsNullOrWhiteSpace(reader.Name) ? $"Sheet{sheetIndex}" : reader.Name
                };
                var rowIndex = 0;
                var rowLimitReached = false;

                while (reader.Read())
                {
                    // 超过单表行数上限后停止读取并结束整个工作簿预览，避免继续扫描超大工作表。
                    if (rowIndex >= MaxSheetRows)
                    {
                        truncated = true;
                        rowLimitReached = true;
                        break;
                    }

                    var columnCount = reader.FieldCount;
                    if (columnCount > MaxSheetColumns)
                    {
                        truncated = true;
                        columnCount = MaxSheetColumns;
                    }

                    var cells = new List<string>(columnCount);
                    for (var columnIndex = 0; columnIndex < columnCount; columnIndex++)
                    {
                        cells.Add(FormatCellValue(reader.GetValue(columnIndex)));
                    }

                    sheetDto.Rows.Add(cells);
                    rowIndex++;
                }

                sheets.Add(sheetDto);
                if (rowLimitReached)
                {
                    break;
                }
            }
            while (reader.NextResult());

            return new FilePreviewDto
            {
                Kind = "sheets",
                Sheets = sheets,
                Truncated = truncated
            };
        }
        catch (BusinessException)
        {
            throw;
        }
        catch
        {
            throw new BusinessException("Excel 表格解析失败，文件可能已损坏或格式不受支持");
        }
    }

    /// <summary>
    /// 将 ExcelDataReader 返回的单元格原始值格式化为只读显示文本：日期统一为中文场景常用格式，
    /// 数值按不变区域格式输出，布尔值转为 TRUE/FALSE，空值返回空字符串。
    /// </summary>
    private static string FormatCellValue(object? value)
    {
        return value switch
        {
            null => string.Empty,
            DateTime dateTime => dateTime.TimeOfDay == TimeSpan.Zero
                ? dateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                : dateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            bool boolean => boolean ? "TRUE" : "FALSE",
            double number => number.ToString(CultureInfo.InvariantCulture),
            float number => number.ToString(CultureInfo.InvariantCulture),
            decimal number => number.ToString(CultureInfo.InvariantCulture),
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture) ?? string.Empty,
            _ => value.ToString() ?? string.Empty
        };
    }

    /// <summary>
    /// 解析 zip/rar 压缩包目录：通过 SharpCompress 只读取条目元数据不落盘解压，
    /// 返回条目名称、大小与目录标记，超过条目上限时截断。
    /// </summary>
    private static FilePreviewDto BuildArchive(byte[] bytes)
    {
        try
        {
            using var stream = new MemoryStream(bytes, writable: false);
            using var archive = ArchiveFactory.OpenArchive(stream);
            var entries = new List<FilePreviewArchiveEntryDto>();
            var truncated = false;

            foreach (var entry in archive.Entries)
            {
                if (entries.Count >= MaxArchiveEntries)
                {
                    truncated = true;
                    break;
                }

                var key = entry.Key;
                if (string.IsNullOrEmpty(key))
                {
                    continue;
                }

                entries.Add(new FilePreviewArchiveEntryDto
                {
                    Name = key.Replace('\\', '/'),
                    Size = entry.Size,
                    IsDirectory = entry.IsDirectory
                });
            }

            return new FilePreviewDto
            {
                Kind = "archive",
                Entries = entries,
                Truncated = truncated
            };
        }
        catch (BusinessException)
        {
            throw;
        }
        catch
        {
            throw new BusinessException("压缩包解析失败，文件可能已损坏、已加密或格式不受支持");
        }
    }
}
