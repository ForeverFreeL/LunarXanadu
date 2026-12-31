// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Modules/Print/PrintTemplateService.cs
// 主要职责：维护打印模板元数据（名称、编码、旧版 HTML 内容或结构化布局配置、绑定菜单、备注与启停状态），
//           提供分页/详情/新增/编辑/删除，以及旧版 HTML 占位符渲染与结构化数据源渲染。
// ------------------------------------------------------------
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;
using LunarXanadu.Application.Services.Framework.SystemManagement;

namespace LunarXanadu.Application.Services.Modules.Print;

/// <summary>
/// 打印模板应用服务：兼容两类模板——旧版 HTML 模板使用 content + {{变量}} 占位符渲染；
/// 结构化模板绑定菜单（菜单需配置数据表或数据库视图数据源），按 layoutConfig 输出纸张、信息区、
/// 明细表格与页脚，所有数据值均做 HTML 编码防止脚本注入。
/// </summary>
public class PrintTemplateService
{
    /// <summary>占位符匹配正则：变量名由 Unicode 字母/数字、下划线、点和短横线组成（支持表体绑定中文名前缀），允许花括号内存在空白。</summary>
    private static readonly Regex PlaceholderRegex = new(@"\{\{\s*([\p{L}\p{N}_.-]+)\s*\}\}", RegexOptions.Compiled);
    /// <summary>布局配置 JSON 序列化选项：使用小驼峰命名，反序列化忽略大小写兼容历史数据。</summary>
    private static readonly JsonSerializerOptions LayoutJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };
    /// <summary>SqlSugar 数据库客户端，用于读写 sys_print_template。</summary>
    private readonly ISqlSugarClient _db;
    /// <summary>打印数据源服务：校验绑定菜单的数据源并查询字段元数据与打印数据行。</summary>
    private readonly PrintDataSourceService _dataSources;
    /// <summary>业务对象关联服务：校验渲染请求可选的 biz_type/biz_id 业务关联与当前用户访问权限。</summary>
    private readonly BizAssociationService _bizAssociationService;
    /// <summary>当前登录用户上下文：渲染成功写入打印记录时提供操作人账号，创建人快照由 AOP 自动填充。</summary>
    private readonly ICurrentUser _currentUser;

    /// <summary>注入数据库客户端、打印数据源服务、业务对象关联服务与当前登录用户上下文。</summary>
    public PrintTemplateService(
        ISqlSugarClient db,
        PrintDataSourceService dataSources,
        BizAssociationService bizAssociationService,
        ICurrentUser currentUser)
    {
        _db = db;
        _dataSources = dataSources;
        _bizAssociationService = bizAssociationService;
        _currentUser = currentUser;
    }

    /// <summary>分页查询未删除的打印模板，支持状态精确筛选与名称/编码/备注关键字匹配。</summary>
    public async Task<PageResult<PrintTemplateDto>> GetPageAsync(PrintTemplateQuery query)
    {
        var keyword = query.Keyword?.Trim();
        RefAsync<int> total = 0;
        var list = await _db.Queryable<SysPrintTemplate>()
            .Where(x => !x.IsDeleted)
            .WhereIF(query.Status.HasValue, x => x.Status == query.Status!.Value)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x =>
                x.Name.Contains(keyword!) || x.Code.Contains(keyword!) ||
                (x.Remark != null && x.Remark.Contains(keyword!)))
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);
        return new PageResult<PrintTemplateDto>
        {
            Items = list.Select(ToDto).ToList(),
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

    /// <summary>按主键查询未删除打印模板并映射为 DTO，不存在时抛出 404 业务异常。</summary>
    public async Task<PrintTemplateDto> GetAsync(long id) => ToDto(await FindAsync(id));

    /// <summary>新增打印模板：校验编码唯一性与模板内容/布局合法性，写入创建人、创建时间与布局 JSON。</summary>
    public async Task<long> CreateAsync(SavePrintTemplateRequest request, string account)
    {
        var code = request.Code.Trim();
        if (await _db.Queryable<SysPrintTemplate>().AnyAsync(x => x.Code == code && !x.IsDeleted))
            throw new BusinessException("模板编码已存在");
        var prepared = await PrepareTemplateAsync(request);
        var entity = new SysPrintTemplate
        {
            Name = request.Name.Trim(),
            Code = code,
            Content = prepared.Content,
            MenuId = prepared.MenuId,
            LayoutConfig = prepared.LayoutJson,
            Remark = request.Remark?.Trim(),
            Status = request.Status,
            CreateBy = account,
            CreateTime = DateTime.Now
        };
        return await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
    }

    /// <summary>编辑指定打印模板：校验编码唯一性并重新校验内容或结构化布局，写入修改人与修改时间。</summary>
    public async Task UpdateAsync(long id, SavePrintTemplateRequest request, string account)
    {
        var entity = await FindAsync(id);
        var code = request.Code.Trim();
        if (await _db.Queryable<SysPrintTemplate>().AnyAsync(x => x.Code == code && x.Id != id && !x.IsDeleted))
            throw new BusinessException("模板编码已存在");
        var prepared = await PrepareTemplateAsync(request);
        entity.Name = request.Name.Trim();
        entity.Code = code;
        entity.Content = prepared.Content;
        entity.MenuId = prepared.MenuId;
        entity.LayoutConfig = prepared.LayoutJson;
        entity.Remark = request.Remark?.Trim();
        entity.Status = request.Status;
        entity.UpdateBy = account;
        entity.UpdateTime = DateTime.Now;
        await _db.Updateable(entity).ExecuteCommandAsync();
    }

    /// <summary>逻辑删除指定打印模板，保留历史记录并写入删除人与删除时间。</summary>
    public async Task DeleteAsync(long id, string account)
    {
        _ = await FindAsync(id);
        if (!DeleteModeContext.UseSoftDelete)
        {
            await _db.Deleteable<SysPrintTemplate>().Where(x => x.Id == id).ExecuteCommandAsync();
            return;
        }
        await _db.Updateable<SysPrintTemplate>()
            .SetColumns(x => new SysPrintTemplate { IsDeleted = true, UpdateBy = account, UpdateTime = DateTime.Now })
            .Where(x => x.Id == id && !x.IsDeleted)
            .ExecuteCommandAsync();
    }

    /// <summary>
    /// 查询指定菜单已绑定的启用打印模板摘要：仅返回未软删除、状态为启用且 MenuId 等于当前菜单的模板，
    /// 按模板主键倒序排列，供业务列表页打印弹窗的“使用打印模板”下拉选择使用。
    /// </summary>
    public async Task<List<PrintTemplateOptionDto>> GetEnabledByMenuAsync(long menuId)
    {
        if (menuId <= 0)
        {
            return [];
        }

        return await _db.Queryable<SysPrintTemplate>()
            .Where(x => !x.IsDeleted && x.Status == 1 && x.MenuId == menuId)
            .OrderBy(x => x.Id, OrderByType.Desc)
            .Select(x => new PrintTemplateOptionDto
            {
                Id = x.Id,
                Name = x.Name,
                Code = x.Code,
                MenuId = x.MenuId
            })
            .ToListAsync();
    }

    /// <summary>
    /// 按当前菜单渲染绑定模板：校验模板未删除、处于启用状态且绑定菜单与请求菜单一致，
    /// 防止普通业务页面通过登录可访问的打印接口渲染其他菜单模板或已停用模板；
    /// 校验通过后复用 RenderAsync 生成占位符替换结果或结构化打印 HTML。
    /// </summary>
    public async Task<PrintRenderResultDto> RenderByMenuAsync(long menuId, PrintRenderRequest request)
    {
        var entity = await FindAsync(request.TemplateId);
        if (entity.Status != 1)
        {
            throw new BusinessException("打印模板已停用，无法打印");
        }
        if (!entity.MenuId.HasValue || entity.MenuId.Value != menuId)
        {
            throw new BusinessException("打印模板未绑定当前菜单，无法打印");
        }

        return await RenderAsync(request);
    }

    /// <summary>
    /// 按模板与请求渲染 HTML：旧版 HTML 模板执行 {{变量}} 占位符替换并做 HTML 编码；
    /// 结构化模板按绑定菜单数据源查询记录并调用 StructuredPrintRenderer 生成带纸张样式的 HTML。
    /// </summary>
    public async Task<PrintRenderResultDto> RenderAsync(PrintRenderRequest request)
    {
        var (rendered, _) = await RenderCoreAsync(request);
        return rendered;
    }

    /// <summary>PDF 渲染入口：返回渲染结果以及结构化文档模型，供 PdfService 直接绘制表格与分页；
    /// 请求携带业务对象关联时打印记录格式记为 pdf。</summary>
    public async Task<(PrintRenderResultDto Rendered, PrintStructuredDocument? Structured)> RenderForPdfAsync(PrintRenderRequest request)
        => await RenderCoreAsync(request, "pdf");

    /// <summary>
    /// 设计器即时预览：不保存模板，直接按请求中的菜单与布局配置查询数据源并渲染 HTML，
    /// 用于打印模板编辑弹窗中的实时预览面板。
    /// </summary>
    public async Task<PrintRenderResultDto> PreviewDesignAsync(PrintDesignPreviewRequest request)
    {
        var layout = NormalizeLayout(request.LayoutConfig);
        var document = await BuildStructuredDocumentAsync(request.MenuId, layout, request.RecordId, request.Variables);
        return new PrintRenderResultDto
        {
            TemplateCode = "preview",
            Title = string.IsNullOrWhiteSpace(layout.Title) ? document.MenuName : layout.Title!,
            Html = StructuredPrintRenderer.BuildHtml(document)
        };
    }

    /// <summary>
    /// 渲染核心：先规范化并校验可选的业务对象关联（biz_type/biz_id 须成对且当前用户对来源对象有访问权限），
    /// 再读取模板：存在结构化布局配置时按数据源生成结构化文档，否则按旧版 HTML 占位符渲染；
    /// 渲染成功后若请求携带业务关联，则写入一条业务打印记录供关联查询追溯，format 标识 html 或 pdf。
    /// </summary>
    private async Task<(PrintRenderResultDto Rendered, PrintStructuredDocument? Structured)> RenderCoreAsync(PrintRenderRequest request, string format = "html")
    {
        // 业务关联权限校验必须在查询模板数据源与渲染前完成，避免无权用户借打印接口读取他人业务数据。
        var (bizType, bizId) = _bizAssociationService.NormalizeOptionalLink(request.BizType, request.BizId);
        if (bizType is not null && bizId.HasValue)
        {
            await _bizAssociationService.EnsureAccessAsync(bizType, bizId);
        }

        var entity = await FindAsync(request.TemplateId);
        PrintRenderResultDto rendered;
        PrintStructuredDocument? structured = null;
        if (!string.IsNullOrWhiteSpace(entity.LayoutConfig))
        {
            if (!entity.MenuId.HasValue)
            {
                throw new BusinessException("结构化打印模板未绑定菜单，请重新编辑模板");
            }

            var layout = ParseLayout(entity.LayoutConfig);
            var document = await BuildStructuredDocumentAsync(entity.MenuId.Value, layout, request.RecordId, request.Variables);
            structured = document;
            rendered = new PrintRenderResultDto
            {
                TemplateCode = entity.Code,
                Title = string.IsNullOrWhiteSpace(layout.Title) ? entity.Name : layout.Title!,
                Html = StructuredPrintRenderer.BuildHtml(document)
            };
        }
        else
        {
            var variables = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (request.Variables is not null)
            {
                foreach (var item in request.Variables) variables[item.Key] = item.Value ?? string.Empty;
            }

            var html = PlaceholderRegex.Replace(entity.Content ?? string.Empty, match =>
            {
                var key = match.Groups[1].Value;
                // 变量值来自外部输入，必须 HTML 编码后写入模板；缺失变量保留原占位符便于调用方识别。
                return variables.TryGetValue(key, out var value) ? WebUtility.HtmlEncode(value) : match.Value;
            });
            rendered = new PrintRenderResultDto { TemplateCode = entity.Code, Title = entity.Name, Html = html };
        }

        if (bizType is not null && bizId.HasValue)
        {
            // 仅当请求显式关联业务对象时记录打印轨迹，避免无业务关联的预览/打印产生无主记录；
            // 打印记录继承 BusinessEntityBase，租户与创建人/机构快照由 AOP 自动填充。
            await _db.Insertable(new SysPrintRecord
            {
                TemplateId = entity.Id,
                TemplateCode = entity.Code,
                TemplateName = entity.Name,
                BizType = bizType,
                BizId = bizId.Value,
                Format = format,
                CreateBy = _currentUser.Account,
                CreateTime = DateTime.Now
            }).ExecuteCommandAsync();
        }

        return (rendered, structured);
    }

    /// <summary>
    /// 校验并规范化保存请求：结构化布局要求绑定菜单且菜单已配置数据源、字段存在；
    /// 旧版 HTML 模板要求内容非空。返回清理后的内容、菜单、布局对象与序列化 JSON。
    /// </summary>
    private async Task<(string Content, long? MenuId, string? LayoutJson)> PrepareTemplateAsync(SavePrintTemplateRequest request)
    {
        if (request.LayoutConfig is null)
        {
            var legacyContent = request.Content?.Trim() ?? string.Empty;
            if (legacyContent.Length == 0)
            {
                throw new BusinessException("模板内容不能为空");
            }

            return (legacyContent, null, null);
        }

        if (!request.MenuId.HasValue)
        {
            throw new BusinessException("结构化打印模板必须绑定菜单");
        }

        var layout = NormalizeLayout(request.LayoutConfig);
        layout.TableBinding = await ValidateLayoutFieldsAsync(request.MenuId.Value, layout);
        var json = JsonSerializer.Serialize(layout, LayoutJsonOptions);
        return (request.Content?.Trim() ?? string.Empty, request.MenuId, json);
    }

    /// <summary>
    /// 校验布局中引用的字段与数据源绑定：信息区字段可来自主表（字段名）或表体（绑定名称.字段名）；
    /// 明细表格列必须属于 TableBinding 指定的数据源（为空默认主表），校验通过后返回实际绑定名称。
    /// </summary>
    private async Task<string> ValidateLayoutFieldsAsync(long menuId, PrintLayoutConfig layout)
    {
        var source = await _dataSources.GetMenuDataSourceAsync(menuId);
        var master = source.Bindings.FirstOrDefault(x => x.IsMaster) ?? source.Bindings[0];
        var infoFieldNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in master.Fields)
        {
            infoFieldNames.Add(field.Name);
        }

        foreach (var detail in source.Bindings.Where(x => !x.IsMaster))
        {
            foreach (var field in detail.Fields)
            {
                // 表体信息区字段键采用“绑定名称.字段名”，避免多张表体同名字段冲突。
                infoFieldNames.Add($"{detail.Name}.{field.Name}");
            }
        }

        foreach (var field in layout.InfoFields)
        {
            if (!infoFieldNames.Contains(field.Field))
            {
                throw new BusinessException($"信息区字段不存在：{field.Field}");
            }
        }

        var tableBindingName = string.IsNullOrWhiteSpace(layout.TableBinding) ? master.Name : layout.TableBinding.Trim();
        var tableBinding = source.Bindings.FirstOrDefault(x =>
            string.Equals(x.Name, tableBindingName, StringComparison.OrdinalIgnoreCase));
        if (tableBinding is null)
        {
            throw new BusinessException($"明细表格绑定的数据源不存在：{tableBindingName}");
        }

        var tableFieldNames = tableBinding.Fields.Select(x => x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var column in layout.TableColumns)
        {
            if (!tableFieldNames.Contains(column.Field))
            {
                throw new BusinessException($"明细表格字段不存在：{tableBinding.Name}.{column.Field}");
            }
        }

        // 统一保存实际绑定名称大小写，渲染与设计器回显时可直接匹配。
        return tableBinding.Name;
    }

    /// <summary>
    /// 按绑定菜单加载主表与表体数据并组装结构化打印文档：查询主表记录（记录 ID 单条或前 50 条），
    /// 主表字段放入变量字典（主表字段用原名，表体字段用“绑定名称.字段名”）；明细表格行取 TableBinding
    /// 指定数据源，表体按其关联字段查询首条主表记录对应的明细行；最后合并额外变量覆盖。
    /// </summary>
    private async Task<PrintStructuredDocument> BuildStructuredDocumentAsync(
        long menuId,
        PrintLayoutConfig layout,
        long? recordId,
        Dictionary<string, string>? extraVariables)
    {
        var source = await _dataSources.GetMenuDataSourceAsync(menuId);
        var master = source.Bindings.FirstOrDefault(x => x.IsMaster) ?? source.Bindings[0];
        var masterRows = await _dataSources.QueryRowsAsync(master.DataSourceType, master.DataSourceName, recordId, 50);
        var firstMasterRow = masterRows.Count > 0 ? masterRows[0] : new Dictionary<string, object?>();

        var variables = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in firstMasterRow)
        {
            variables[item.Key] = PrintDataSourceService.FormatValue(item.Value);
        }

        // 逐张表体加载首条主表记录对应的明细行，表体首行字段以“绑定名称.字段名”写入变量供信息区取值。
        var detailRowsByBinding = new Dictionary<string, List<Dictionary<string, object?>>>(StringComparer.OrdinalIgnoreCase);
        foreach (var detail in source.Bindings.Where(x => !x.IsMaster))
        {
            var detailRows = firstMasterRow.Count > 0
                ? await _dataSources.QueryRelatedRowsAsync(detail, firstMasterRow, 50)
                : [];
            detailRowsByBinding[detail.Name] = detailRows;
            if (detailRows.Count > 0)
            {
                foreach (var item in detailRows[0])
                {
                    variables[$"{detail.Name}.{item.Key}"] = PrintDataSourceService.FormatValue(item.Value);
                }
            }
        }

        if (extraVariables is not null)
        {
            foreach (var item in extraVariables) variables[item.Key] = item.Value ?? string.Empty;
        }

        var tableBindingName = string.IsNullOrWhiteSpace(layout.TableBinding) ? master.Name : layout.TableBinding.Trim();
        var tableBinding = source.Bindings.FirstOrDefault(x =>
            string.Equals(x.Name, tableBindingName, StringComparison.OrdinalIgnoreCase))
            ?? throw new BusinessException($"明细表格绑定的数据源不存在：{tableBindingName}");
        var tableRows = tableBinding.IsMaster
            ? masterRows
            : (detailRowsByBinding.TryGetValue(tableBinding.Name, out var bindingRows) ? bindingRows : []);

        return new PrintStructuredDocument
        {
            Layout = layout,
            MenuName = source.MenuName,
            Rows = tableRows,
            Variables = variables,
            PrintTime = DateTime.Now
        };
    }

    /// <summary>规范化布局配置：限制纸张、方向、边距与对齐方式，去除字段名/标签首尾空白并过滤空字段。</summary>
    private static PrintLayoutConfig NormalizeLayout(PrintLayoutConfig input)
    {
        var paper = (input.PaperSize ?? "A4").Trim().ToUpperInvariant();
        if (paper is not ("A4" or "A5" or "LETTER")) paper = "A4";
        var orientation = string.Equals(input.Orientation?.Trim(), "landscape", StringComparison.OrdinalIgnoreCase)
            ? "landscape"
            : "portrait";
        return new PrintLayoutConfig
        {
            PaperSize = paper,
            Orientation = orientation,
            MarginMm = Math.Clamp(input.MarginMm, 5m, 40m),
            Title = string.IsNullOrWhiteSpace(input.Title) ? null : input.Title.Trim(),
            InfoFields = (input.InfoFields ?? [])
                .Where(x => !string.IsNullOrWhiteSpace(x.Field))
                .Select(x => new PrintLayoutFieldDto
                {
                    Field = x.Field.Trim(),
                    Label = string.IsNullOrWhiteSpace(x.Label) ? null : x.Label.Trim()
                }).ToList(),
            TableColumns = (input.TableColumns ?? [])
                .Where(x => !string.IsNullOrWhiteSpace(x.Field))
                .Select(x => new PrintLayoutTableColumnDto
                {
                    Field = x.Field.Trim(),
                    Label = string.IsNullOrWhiteSpace(x.Label) ? null : x.Label.Trim(),
                    Width = Math.Clamp(x.Width, 1, 100),
                    Align = StructuredPrintRenderer.NormalizeAlign(x.Align)
                }).ToList(),
            TableBinding = string.IsNullOrWhiteSpace(input.TableBinding) ? null : input.TableBinding.Trim(),
            FooterText = string.IsNullOrWhiteSpace(input.FooterText) ? null : input.FooterText.Trim(),
            ShowPrintTime = input.ShowPrintTime,
            ShowPageNumber = input.ShowPageNumber
        };
    }

    /// <summary>读取数据库中的布局 JSON 并转换为布局对象；历史数据异常时抛出业务异常提示重新配置。</summary>
    private static PrintLayoutConfig ParseLayout(string json)
    {
        try
        {
            return NormalizeLayout(JsonSerializer.Deserialize<PrintLayoutConfig>(json, LayoutJsonOptions) ?? new PrintLayoutConfig());
        }
        catch (JsonException)
        {
            throw new BusinessException("打印模板布局配置格式错误，请重新编辑保存");
        }
    }

    /// <summary>查询未删除打印模板实体，不存在时抛出 404 业务异常。</summary>
    private async Task<SysPrintTemplate> FindAsync(long id)
        => await _db.Queryable<SysPrintTemplate>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync()
            ?? throw new BusinessException("打印模板不存在", 404);

    /// <summary>实体映射为 DTO：解析布局 JSON，无法解析时返回 null 保持列表可用。</summary>
    private static PrintTemplateDto ToDto(SysPrintTemplate x)
    {
        PrintLayoutConfig? layout = null;
        if (!string.IsNullOrWhiteSpace(x.LayoutConfig))
        {
            try
            {
                layout = ParseLayout(x.LayoutConfig);
            }
            catch (BusinessException)
            {
                layout = null;
            }
        }

        return new PrintTemplateDto
        {
            Id = x.Id,
            Name = x.Name,
            Code = x.Code,
            Content = x.Content,
            MenuId = x.MenuId,
            LayoutConfig = layout,
            Remark = x.Remark,
            Status = x.Status,
            CreateBy = x.CreateBy,
            CreateTime = x.CreateTime,
            UpdateTime = x.UpdateTime
        };
    }
}
