// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Modules/Print/PdfService.cs（打印模板 PDF 生成服务）
// 主要职责：为 PdfSharp 提供可用的中文字体解析器，并将打印模板渲染出的 HTML 片段
// 去除样式/脚本与标签后转换为按 A4 页面测宽换行、自动分页的纯文本 PDF，返回文件名与字节内容。
// ------------------------------------------------------------
using System.Net;
using System.Text.RegularExpressions;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Application.Services.Modules.Print;

/// <summary>
/// 自定义 PdfSharp 字体解析器：将任意字体族、粗体、斜体请求统一映射到单一内部字体名 LunarChinese，
/// 并直接从配置或探测到的本地中文字体文件读取字体字节，使默认字体库缺失中文环境的服务器也能输出中文 PDF。
/// </summary>
internal sealed class LunarPdfFontResolver : IFontResolver
{
    /// <summary>
    /// 中文字体文件的绝对或相对路径，由 PdfService.ResolveFontPath 探测后传入；
    /// 每次获取字体字节时检查文件存在性，避免进程启动时因字体缺失直接失败。
    /// </summary>
    private readonly string _fontPath;

    /// <summary>
    /// 构造函数：保存解析到的中文字体文件路径，供 PdfSharp 后续按需读取字体字节。
    /// </summary>
    public LunarPdfFontResolver(string fontPath) => _fontPath = fontPath;

    /// <summary>
    /// 解析字体面：忽略调用方请求的 familyName、bold、italic，统一返回内部字体名 LunarChinese，
    /// 使得后续 GetFont 能定位到同一份中文字体文件。
    /// </summary>
    public FontResolverInfo ResolveTypeface(string familyName, bool bold, bool italic)
        => new("LunarChinese");

    /// <summary>
    /// 按字体面名称读取字体文件全部字节并交给 PdfSharp；若字体文件已不存在则返回 null 表示无法提供字体。
    /// </summary>
    public byte[]? GetFont(string faceName)
        => File.Exists(_fontPath) ? File.ReadAllBytes(_fontPath) : null;
}

/// <summary>
/// 打印模板 PDF 生成服务：先调用 PrintTemplateService 渲染模板 HTML，再将其粗略转换为纯文本行，
/// 使用 PdfSharp 在 A4 页面上按字符测宽自动换行并逐页绘制，最终输出内存 PDF 文件。
/// 它不是完整 HTML/CSS 排版引擎，只保留文本内容与换行/单元格间隔语义，用于稳定输出可打印的中文文档。
/// </summary>
public class PdfService
{
    /// <summary>
    /// 字体解析器初始化互斥锁：PdfSharp 的 GlobalFontSettings.FontResolver 是进程级全局状态且只能成功赋值一次，
    /// 通过加锁保证并发首次生成 PDF 时不会重复探测字体或发生竞态。
    /// </summary>
    private static readonly object FontLock = new();
    /// <summary>
    /// 匹配并移除 HTML 中 style 与 script 标签及其内部文本，避免样式表或脚本代码被当作正文输出到 PDF。
    /// </summary>
    private static readonly Regex StyleScriptRegex = new(@"<(style|script)[^>]*>[\s\S]*?</\1>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    /// <summary>
    /// 匹配常见块级元素的结束标签（p、div、标题、表格行、列表项等），将其替换为换行以保留段落结构。
    /// </summary>
    private static readonly Regex BlockCloseRegex = new(@"</(p|div|h[1-6]|tr|li|table|section|article)\s*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    /// <summary>
    /// 匹配 br 换行标签，将其替换为换行符以保留显式换行。
    /// </summary>
    private static readonly Regex LineBreakRegex = new(@"<br\s*/?>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    /// <summary>
    /// 匹配表格单元格 td、th 结束标签，将其替换为空格，使同一行内的单元格文本在纯文本中保持分隔。
    /// </summary>
    private static readonly Regex CellCloseRegex = new(@"</(td|th)\s*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    /// <summary>
    /// 匹配任意剩余 HTML 标签，在结构化换行替换完成后统一剥离，避免标签字符进入 PDF 正文。
    /// </summary>
    private static readonly Regex TagRegex = new(@"<[^>]+>", RegexOptions.Compiled);
    /// <summary>
    /// 匹配连续的水平空白字符（空格、制表符、回车、换页、垂直制表符）并压缩为单个空格，
    /// 避免 HTML 缩进在 PDF 中产生大量空白。
    /// </summary>
    private static readonly Regex WhitespaceRegex = new(@"[ \t\r\f\v]+", RegexOptions.Compiled);

    /// <summary>
    /// PDF 生成配置：FontPath 可显式指定中文字体文件路径，为空时回退到跨平台候选字体探测。
    /// </summary>
    private readonly PdfSettings _settings;
    /// <summary>
    /// 打印模板服务：负责按模板主键与变量渲染出待转为 PDF 的 HTML 内容。
    /// </summary>
    private readonly PrintTemplateService _printTemplates;

    /// <summary>
    /// 构造函数：注入 PDF 字体配置与打印模板服务，后者用于生成 PDF 前渲染模板 HTML。
    /// </summary>
    public PdfService(PdfSettings settings, PrintTemplateService printTemplates)
    {
        _settings = settings;
        _printTemplates = printTemplates;
    }

    /// <summary>
    /// 将打印模板请求渲染为 A4 PDF：先调用 PrintTemplateService 渲染 HTML，确保进程级中文字体解析器已注册，
    /// 再去除 HTML 标签得到文本行；使用 12 号 LunarChinese 字体、40 磅页边距、18 磅行距逐行绘制，
    /// 每行按页面可用宽度逐字符测宽换行，内容超出页面底部边距时创建新 A4 页继续绘制。
    /// 绘制对象在 finally 中释放，最终把文档保存到内存流并返回「模板编码_时间戳.pdf」文件名与字节内容。
    /// </summary>
    public async Task<(string FileName, byte[] Content)> RenderTemplatePdfAsync(PrintRenderRequest request)
    {
        var (rendered, structured) = await _printTemplates.RenderForPdfAsync(request);
        // PdfSharp 绘图前必须已设置字体解析器，否则无法解析或加载中文字体。
        EnsureFontResolver();
        if (structured is not null)
        {
            var structuredPdf = RenderStructuredPdf(structured);
            return ($"{rendered.TemplateCode}_{DateTime.Now:yyyyMMddHHmmss}.pdf", structuredPdf);
        }

        var lines = HtmlToLines(rendered.Html);
        using var document = new PdfDocument();
        var font = new XFont("LunarChinese", 12, XFontStyleEx.Regular);
        const double margin = 40;
        const double lineHeight = 18;
        var page = document.AddPage();
        page.Size = PdfSharp.PageSize.A4;
        var gfx = XGraphics.FromPdfPage(page);
        var y = margin;
        try
        {
            foreach (var line in lines)
            {
                foreach (var wrapped in WrapLine(gfx, font, line, page.Width.Point - margin * 2))
                {
                    // 当前行绘制后会超出底部安全边距时先结束旧页绘图对象，再追加新 A4 页并从顶部开始。
                    if (y + lineHeight > page.Height.Point - margin)
                    {
                        gfx.Dispose();
                        page = document.AddPage();
                        page.Size = PdfSharp.PageSize.A4;
                        gfx = XGraphics.FromPdfPage(page);
                        y = margin;
                    }

                    if (wrapped.Length > 0) gfx.DrawString(wrapped, font, XBrushes.Black, margin, y, XStringFormats.TopLeft);
                    y += lineHeight;
                }
            }
        }
        finally
        {
            // 无论绘制成功或异常都释放当前页的 XGraphics，避免非托管绘图资源泄漏。
            gfx.Dispose();
        }

        using var stream = new MemoryStream();
        document.Save(stream);
        return ($"{rendered.TemplateCode}_{DateTime.Now:yyyyMMddHHmmss}.pdf", stream.ToArray());
    }

    /// <summary>
    /// 将结构化打印文档绘制为 PDF：按纸张尺寸与方向创建页面、绘制标题、两列信息网格、
    /// 带表头重复与自动分页的明细表格，最后逐页绘制页脚（含页脚文本、打印时间与页码）。
    /// </summary>
    private static byte[] RenderStructuredPdf(PrintStructuredDocument doc)
    {
        const double mmToPoint = 72d / 25.4;
        var (widthMm, heightMm) = StructuredPrintRenderer.GetPaperSize(doc.Layout);
        var pageWidth = widthMm * mmToPoint;
        var pageHeight = heightMm * mmToPoint;
        var margin = (double)Math.Clamp(doc.Layout.MarginMm, 5m, 40m) * mmToPoint;
        var contentWidth = pageWidth - margin * 2;
        var titleFont = new XFont("LunarChinese", 16, XFontStyleEx.Bold);
        var headerFont = new XFont("LunarChinese", 9.5, XFontStyleEx.Bold);
        var bodyFont = new XFont("LunarChinese", 9.5, XFontStyleEx.Regular);
        var footerFont = new XFont("LunarChinese", 8, XFontStyleEx.Regular);
        var gridPen = new XPen(XColor.FromArgb(80, 80, 80), 0.6);
        var headerBrush = new XSolidBrush(XColor.FromArgb(243, 244, 246));
        var pages = new List<PdfPage>();
        using var document = new PdfDocument();
        PdfPage page = document.AddPage();
        page.Width = XUnit.FromPoint(pageWidth);
        page.Height = XUnit.FromPoint(pageHeight);
        pages.Add(page);
        var gfx = XGraphics.FromPdfPage(page);
        var y = margin;
        var bottomLimit = pageHeight - margin - 18;
        try
        {
            // 标题居中对齐绘制，超长自动换行。
            var title = string.IsNullOrWhiteSpace(doc.Layout.Title) ? doc.MenuName : StructuredPrintRenderer.ResolveText(doc.Layout.Title, doc.Variables);
            if (string.IsNullOrWhiteSpace(title)) title = "打印单据";
            foreach (var line in WrapText(gfx, titleFont, title, contentWidth))
            {
                gfx.DrawString(line, titleFont, XBrushes.Black, new XRect(margin, y, contentWidth, 22), XStringFormats.TopCenter);
                y += 22;
            }

            y += 6;
            // 信息区：每行两组「标签 + 值」，按可用宽度换行并自动分页。
            var firstRow = doc.Rows.Count > 0 ? doc.Rows[0] : new Dictionary<string, object?>();
            for (var i = 0; i < doc.Layout.InfoFields.Count; i += 2)
            {
                var fields = new[] { doc.Layout.InfoFields[i] };
                if (i + 1 < doc.Layout.InfoFields.Count) fields = [doc.Layout.InfoFields[i], doc.Layout.InfoFields[i + 1]];
                var cellWidth = contentWidth / 2;
                var labelWidth = cellWidth * 0.3;
                var valueWidth = cellWidth - labelWidth;
                var maxLines = 1;
                var linesList = new List<(string Label, List<string> Value)>();
                foreach (var field in fields)
                {
                    var value = doc.Rows.Count > 0
                        ? StructuredPrintRenderer.ReadValue(firstRow, doc.Variables, field.Field)
                        : (doc.Variables.TryGetValue(field.Field, out var v) ? v : string.Empty);
                    var wrapped = WrapText(gfx, bodyFont, value, valueWidth - 8).ToList();
                    if (wrapped.Count == 0) wrapped.Add(string.Empty);
                    maxLines = Math.Max(maxLines, wrapped.Count);
                    linesList.Add((StructuredPrintRenderer.LabelOf(field.Label, field.Field), wrapped));
                }

                var rowHeight = maxLines * 13 + 8;
                if (y + rowHeight > bottomLimit) { gfx = AddStructuredPage(document, pages, pageWidth, pageHeight, gfx); y = margin; bottomLimit = pageHeight - margin - 18; }
                for (var c = 0; c < 2; c++)
                {
                    var x = margin + c * cellWidth;
                    gfx.DrawRectangle(headerBrush, x, y, labelWidth, rowHeight);
                    gfx.DrawRectangle(gridPen, x, y, labelWidth, rowHeight);
                    gfx.DrawRectangle(gridPen, x + labelWidth, y, valueWidth, rowHeight);
                    if (c < linesList.Count)
                    {
                        DrawCell(gfx, headerFont, linesList[c].Label, x + 4, y + 4, labelWidth - 8, rowHeight);
                        DrawLines(gfx, bodyFont, linesList[c].Value, x + labelWidth + 4, y + 4);
                    }
                }

                y += rowHeight;
            }

            if (doc.Layout.InfoFields.Count > 0) y += 8;
            // 明细表格：按相对列宽分配宽度，表头浅灰底色，跨页时重新绘制表头。
            if (doc.Layout.TableColumns.Count > 0)
            {
                var totalWeight = doc.Layout.TableColumns.Sum(x => Math.Max(1, x.Width));
                var colWidths = doc.Layout.TableColumns.Select(x => contentWidth * Math.Max(1, x.Width) / totalWeight).ToArray();
                var headerHeight = 22;
                if (y + headerHeight > bottomLimit) { gfx = AddStructuredPage(document, pages, pageWidth, pageHeight, gfx); y = margin; bottomLimit = pageHeight - margin - 18; }
                DrawTableHeader(gfx, doc.Layout, colWidths, margin, y, headerHeight, headerFont, gridPen, headerBrush);
                y += headerHeight;
                foreach (var row in doc.Rows)
                {
                    var cells = new List<List<string>>();
                    var maxLines = 1;
                    for (var c = 0; c < doc.Layout.TableColumns.Count; c++)
                    {
                        var column = doc.Layout.TableColumns[c];
                        var value = StructuredPrintRenderer.ReadValue(row, doc.Variables, column.Field);
                        var wrapped = WrapText(gfx, bodyFont, value, colWidths[c] - 8).ToList();
                        if (wrapped.Count == 0) wrapped.Add(string.Empty);
                        maxLines = Math.Max(maxLines, wrapped.Count);
                        cells.Add(wrapped);
                    }

                    var rowHeight = maxLines * 13 + 8;
                    if (y + rowHeight > bottomLimit)
                    {
                        gfx = AddStructuredPage(document, pages, pageWidth, pageHeight, gfx);
                        y = margin;
                        bottomLimit = pageHeight - margin - 18;
                        DrawTableHeader(gfx, doc.Layout, colWidths, margin, y, headerHeight, headerFont, gridPen, headerBrush);
                        y += headerHeight;
                    }

                    var x = margin;
                    for (var c = 0; c < doc.Layout.TableColumns.Count; c++)
                    {
                        var column = doc.Layout.TableColumns[c];
                        gfx.DrawRectangle(gridPen, x, y, colWidths[c], rowHeight);
                        var textWidth = colWidths[c] - 8;
                        var align = StructuredPrintRenderer.NormalizeAlign(column.Align);
                        for (var lineIndex = 0; lineIndex < cells[c].Count; lineIndex++)
                        {
                            var line = cells[c][lineIndex];
                            var textY = y + 4 + lineIndex * 13;
                            if (align == "center")
                                gfx.DrawString(line, bodyFont, XBrushes.Black, new XRect(x + 4, textY, textWidth, 13), XStringFormats.TopCenter);
                            else if (align == "right")
                                gfx.DrawString(line, bodyFont, XBrushes.Black, new XRect(x + 4, textY, textWidth, 13), XStringFormats.TopRight);
                            else
                                gfx.DrawString(line, bodyFont, XBrushes.Black, new XRect(x + 4, textY, textWidth, 13), XStringFormats.TopLeft);
                        }

                        x += colWidths[c];
                    }

                    y += rowHeight;
                }
            }
        }
        finally
        {
            gfx.Dispose();
        }

        // 所有页面内容绘制完成后统一在页脚区域绘制页脚文本、打印时间与页码。
        var footerText = StructuredPrintRenderer.ResolveText(doc.Layout.FooterText, doc.Variables);
        for (var index = 0; index < pages.Count; index++)
        {
            var footerGfx = XGraphics.FromPdfPage(pages[index]);
            try
            {
                var footerY = pageHeight - margin + 2;
                footerGfx.DrawLine(new XPen(XColor.FromArgb(160, 160, 160), 0.5), margin, footerY - 4, pageWidth - margin, footerY - 4);
                var left = footerText;
                if (doc.Layout.ShowPrintTime)
                {
                    var timeText = $"打印时间：{doc.PrintTime:yyyy-MM-dd HH:mm:ss}";
                    left = string.IsNullOrWhiteSpace(left) ? timeText : $"{left}    {timeText}";
                }

                if (!string.IsNullOrWhiteSpace(left))
                    footerGfx.DrawString(left, footerFont, XBrushes.DimGray, margin, footerY + 5, XStringFormats.TopLeft);
                if (doc.Layout.ShowPageNumber)
                    footerGfx.DrawString($"第 {index + 1} / {pages.Count} 页", footerFont, XBrushes.DimGray, pageWidth - margin, footerY + 5, XStringFormats.TopRight);
            }
            finally
            {
                footerGfx.Dispose();
            }
        }

        using var stream = new MemoryStream();
        document.Save(stream);
        return stream.ToArray();
    }

    /// <summary>为结构化 PDF 追加一页并返回新页绘图对象（旧页绘图对象在调用前已释放）。</summary>
    private static XGraphics AddStructuredPage(PdfDocument document, List<PdfPage> pages, double width, double height, XGraphics previous)
    {
        previous.Dispose();
        var page = document.AddPage();
        page.Width = XUnit.FromPoint(width);
        page.Height = XUnit.FromPoint(height);
        pages.Add(page);
        return XGraphics.FromPdfPage(page);
    }

    /// <summary>绘制明细表格表头：浅灰背景、单元格边框与居中文字。</summary>
    private static void DrawTableHeader(XGraphics gfx, PrintLayoutConfig layout, double[] colWidths, double margin, double y, double height, XFont font, XPen pen, XBrush headerBrush)
    {
        var x = margin;
        for (var c = 0; c < layout.TableColumns.Count; c++)
        {
            gfx.DrawRectangle(headerBrush, x, y, colWidths[c], height);
            gfx.DrawRectangle(pen, x, y, colWidths[c], height);
            var label = StructuredPrintRenderer.LabelOf(layout.TableColumns[c].Label, layout.TableColumns[c].Field);
            gfx.DrawString(label, font, XBrushes.Black, new XRect(x + 4, y + 4, colWidths[c] - 8, height - 8), XStringFormats.TopCenter);
            x += colWidths[c];
        }
    }

    /// <summary>在限宽区域内逐行绘制已换行的文本列表。</summary>
    private static void DrawLines(XGraphics gfx, XFont font, List<string> lines, double x, double y)
    {
        for (var i = 0; i < lines.Count; i++)
        {
            gfx.DrawString(lines[i], font, XBrushes.Black, x, y + i * 13, XStringFormats.TopLeft);
        }
    }

    /// <summary>在单元格内绘制可能多行的标签文本。</summary>
    private static void DrawCell(XGraphics gfx, XFont font, string text, double x, double y, double width, double height)
    {
        var lines = WrapText(gfx, font, text, width).ToList();
        for (var i = 0; i < lines.Count && y + i * 13 < y + height; i++)
        {
            gfx.DrawString(lines[i], font, XBrushes.Black, x, y + i * 13, XStringFormats.TopLeft);
        }
    }

    /// <summary>按可用宽度逐字符换行并返回行列表；空文本返回空列表。</summary>
    private static IEnumerable<string> WrapText(XGraphics gfx, XFont font, string? text, double maxWidth)
    {
        if (string.IsNullOrEmpty(text)) yield break;
        foreach (var paragraph in text.Replace("\r\n", "\n").Split('\n'))
        {
            foreach (var line in WrapLine(gfx, font, paragraph, maxWidth)) yield return line;
        }
    }

    /// <summary>
    /// 确保 PdfSharp 全局字体解析器已初始化：在锁内检查 GlobalFontSettings.FontResolver，
    /// 首次调用时探测可用中文字体路径并注册 LunarPdfFontResolver，后续调用直接复用。
    /// 使用锁是为了串行化进程级全局状态的首次写入，避免并发请求重复初始化。
    /// </summary>
    private void EnsureFontResolver()
    {
        lock (FontLock)
        {
            if (GlobalFontSettings.FontResolver is not null) return;
            var fontPath = ResolveFontPath();
            GlobalFontSettings.FontResolver = new LunarPdfFontResolver(fontPath);
        }
    }

    /// <summary>
    /// 解析中文字体文件路径：优先使用 PdfSettings.FontPath 且要求文件存在；
    /// 否则在 Windows 下依次探测黑体 simhei.ttf、宋体 simsun.ttf、微软雅黑 msyh.ttc，
    /// 并继续探测 Linux 常见的文泉驿正黑 wqy-zenhei.ttc 与 Noto Sans CJK；
    /// 返回首个实际存在的候选字体，全部缺失时抛出业务异常提示配置 Pdf:FontPath。
    /// </summary>
    private string ResolveFontPath()
    {
        if (!string.IsNullOrWhiteSpace(_settings.FontPath) && File.Exists(_settings.FontPath)) return _settings.FontPath;
        var candidates = new List<string>();
        if (OperatingSystem.IsWindows())
        {
            candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "simhei.ttf"));
            candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "simsun.ttf"));
            candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "msyh.ttc"));
        }
        // 兼顾 Linux 容器部署常见的开源中文字体路径。
        candidates.Add("/usr/share/fonts/truetype/wqy/wqy-zenhei.ttc");
        candidates.Add("/usr/share/fonts/opentype/noto/NotoSansCJK-Regular.ttc");
        var found = candidates.FirstOrDefault(File.Exists);
        if (found is null) throw new BusinessException("PDF 字体未配置：请设置 Pdf:FontPath 指向可用的 TrueType 中文字体文件");
        return found;
    }

    /// <summary>
    /// 按页面可用宽度对单行文本做逐字符测宽换行：空行产生一个空字符串保持段落间距；
    /// 依次累加字符并用当前字体测量候选串宽度，超过 maxWidth 时输出当前行并以当前字符作为新行起点，
    /// 最后输出剩余行。逐字符换行可兼容无空格分词的中文文本，避免长串中文溢出页面。
    /// </summary>
    private static IEnumerable<string> WrapLine(XGraphics gfx, XFont font, string line, double maxWidth)
    {
        if (string.IsNullOrEmpty(line))
        {
            yield return string.Empty;
            yield break;
        }

        var current = string.Empty;
        foreach (var ch in line)
        {
            var candidate = current + ch;
            if (current.Length > 0 && gfx.MeasureString(candidate, font).Width > maxWidth)
            {
                yield return current;
                current = ch.ToString();
            }
            else
            {
                current = candidate;
            }
        }

        if (current.Length > 0) yield return current;
    }

    /// <summary>
    /// 将 HTML 片段转换为用于 PDF 绘制的纯文本行列表：依次移除 style/script 内容、把 br 转为换行、
    /// 把块级结束标签转为换行、把单元格结束标签转为空格，再剥离所有剩余标签并解码 HTML 实体；
    /// 按换行拆分后压缩行内水平空白并去除首尾空白，跳过文件开头的空行和连续重复空行，保留单空行作为段落间隔。
    /// </summary>
    private static List<string> HtmlToLines(string html)
    {
        var text = StyleScriptRegex.Replace(html ?? string.Empty, string.Empty);
        // 先处理换行与单元格分隔，再剥离标签，避免 br 等标签被直接删除而丢失结构信息。
        text = LineBreakRegex.Replace(text, "\n");
        text = BlockCloseRegex.Replace(text, "\n");
        text = CellCloseRegex.Replace(text, " ");
        text = TagRegex.Replace(text, string.Empty);
        text = WebUtility.HtmlDecode(text);
        var lines = new List<string>();
        foreach (var rawLine in text.Split('\n'))
        {
            var line = WhitespaceRegex.Replace(rawLine, " ").Trim();
            if (line.Length == 0 && (lines.Count == 0 || lines[^1].Length == 0)) continue;
            lines.Add(line);
        }

        return lines;
    }
}
