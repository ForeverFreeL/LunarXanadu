// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/PdfService.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.Net;
using System.Text.RegularExpressions;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Application.Services;

/// <summary>
/// LunarPdfFontResolver：应用服务/处理器（src/backend/LunarXanadu.Application/Services/PdfService.cs）
/// </summary>
public sealed class LunarPdfFontResolver : IFontResolver
{
    private readonly string _fontPath;

    /// <summary>
    /// 构造函数：初始化 LunarPdfFontResolver 实例及其依赖
    /// </summary>
    public LunarPdfFontResolver(string fontPath) => _fontPath = fontPath;

    /// <summary>
    /// 解析 Typeface（LunarPdfFontResolver.ResolveTypeface）
    /// </summary>
    public FontResolverInfo ResolveTypeface(string familyName, bool bold, bool italic)
        => new("LunarChinese");

    /// <summary>
    /// 获取 Font（LunarPdfFontResolver.GetFont）
    /// </summary>
    public byte[]? GetFont(string faceName)
        => File.Exists(_fontPath) ? File.ReadAllBytes(_fontPath) : null;
}

/// <summary>
/// PdfService：应用服务/处理器（src/backend/LunarXanadu.Application/Services/PdfService.cs）
/// </summary>
public class PdfService
{
    private static readonly object FontLock = new();
    private static readonly Regex StyleScriptRegex = new(@"<(style|script)[^>]*>[\s\S]*?</\1>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex BlockCloseRegex = new(@"</(p|div|h[1-6]|tr|li|table|section|article)\s*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex LineBreakRegex = new(@"<br\s*/?>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex CellCloseRegex = new(@"</(td|th)\s*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex TagRegex = new(@"<[^>]+>", RegexOptions.Compiled);
    private static readonly Regex WhitespaceRegex = new(@"[ \t\r\f\v]+", RegexOptions.Compiled);

    private readonly PdfSettings _settings;
    private readonly PrintTemplateService _printTemplates;

    /// <summary>
    /// 构造函数：初始化 PdfService 实例及其依赖
    /// </summary>
    public PdfService(PdfSettings settings, PrintTemplateService printTemplates)
    {
        _settings = settings;
        _printTemplates = printTemplates;
    }

    public async Task<(string FileName, byte[] Content)> RenderTemplatePdfAsync(PrintRenderRequest request)
    {
        var rendered = await _printTemplates.RenderAsync(request);
        EnsureFontResolver();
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
            gfx.Dispose();
        }

        using var stream = new MemoryStream();
        document.Save(stream);
        return ($"{rendered.TemplateCode}_{DateTime.Now:yyyyMMddHHmmss}.pdf", stream.ToArray());
    }

    /// <summary>
    /// 确保 Font Resolver（PdfService.EnsureFontResolver）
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
    /// 解析 Font 路径（PdfService.ResolveFontPath）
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
        candidates.Add("/usr/share/fonts/truetype/wqy/wqy-zenhei.ttc");
        candidates.Add("/usr/share/fonts/opentype/noto/NotoSansCJK-Regular.ttc");
        var found = candidates.FirstOrDefault(File.Exists);
        if (found is null) throw new BusinessException("PDF 字体未配置：请设置 Pdf:FontPath 指向可用的 TrueType 中文字体文件");
        return found;
    }

    /// <summary>
    /// 处理 WrapLine 相关业务逻辑（PdfService.WrapLine）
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
    /// html 转 Lines（PdfService.HtmlToLines）
    /// </summary>
    private static List<string> HtmlToLines(string html)
    {
        var text = StyleScriptRegex.Replace(html ?? string.Empty, string.Empty);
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
