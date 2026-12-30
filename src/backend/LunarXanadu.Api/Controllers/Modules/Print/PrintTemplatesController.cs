// 打印模板控制器：管理可复用的打印模板（名称、编码、HTML 内容、状态等），
// 支持使用变量字典对模板中的 {{占位符}} 做 HTML 转义渲染，以及把渲染结果在服务端转换为可下载的 A4 PDF。
// 路由前缀：api/system/print-templates
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers.Modules.Print;

/// <summary>
/// 系统管理模块下的打印模板控制器，提供模板的维护、HTML 预览渲染和服务端 PDF 导出能力。
/// 业务范围覆盖：POST render-pdf（将模板渲染为 PDF 文件流下载）、GET 分页查询模板、
/// GET {id} 查看模板详情、POST 新增模板、PUT {id} 编辑模板、DELETE {id} 软删除模板、
/// POST render（按模板编号和变量字典渲染出 HTML 预览结果）。
/// </summary>
[ApiController]
[Route("api/system/print-templates")]
[Authorize]
public class PrintTemplatesController : ControllerBase
{
    /// <summary>
    /// 打印模板业务服务，负责模板的增删改查、编码唯一性校验，
    /// 以及把模板 HTML 中的 {{变量名}} 占位符替换为经过 HTML 编码的变量值并返回渲染结果。
    /// </summary>
    private readonly PrintTemplateService _service;

    /// <summary>
    /// PDF 生成服务，先调用模板服务完成 HTML 渲染，再提取纯文本并排版生成支持中文的 A4 PDF，
    /// 供 RenderPdf 接口直接以文件流形式返回。
    /// </summary>
    private readonly PdfService _pdfService;

    /// <summary>
    /// 当前登录用户上下文，用于在新增、编辑、删除模板时提供操作人账号，
    /// 写入模板记录的创建人、更新人审计字段。
    /// </summary>
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 打印数据源服务：为模板设计器提供可绑定菜单清单与菜单绑定数据源的字段/样例数据。
    /// </summary>
    private readonly PrintDataSourceService _dataSources;

    /// <summary>
    /// 注入打印模板服务、PDF 服务、当前用户上下文与打印数据源服务。
    /// </summary>
    public PrintTemplatesController(
        PrintTemplateService service,
        PdfService pdfService,
        ICurrentUser currentUser,
        PrintDataSourceService dataSources)
    {
        _service = service;
        _pdfService = pdfService;
        _currentUser = currentUser;
        _dataSources = dataSources;
    }

    /// <summary>
    /// 查询已绑定数据表或数据库视图的页面菜单清单，供打印模板设计器选择绑定菜单。
    /// </summary>
    [HttpGet("printable-menus")]
    [Permission(PermissionCodes.PrintTemplate.List)]
    public async Task<ApiResult<List<PrintableMenuDto>>> GetPrintableMenus()
        => ApiResult<List<PrintableMenuDto>>.Ok(await _dataSources.GetPrintableMenusAsync());

    /// <summary>
    /// 按菜单主键查询其绑定数据源的字段元数据与最多 3 条样例数据，供设计器生成字段面板与实时预览。
    /// </summary>
    [HttpGet("menu-source/{menuId:long}")]
    [Permission(PermissionCodes.PrintTemplate.List)]
    public async Task<ApiResult<PrintMenuDataSourceDto>> GetMenuSource(long menuId)
        => ApiResult<PrintMenuDataSourceDto>.Ok(await _dataSources.GetMenuDataSourceAsync(menuId));

    /// <summary>
    /// 设计器即时预览：不保存模板，按请求中的菜单与布局配置查询数据源并渲染 HTML 片段。
    /// </summary>
    [HttpPost("design-preview")]
    [Permission(PermissionCodes.PrintTemplate.Render)]
    public async Task<ApiResult<PrintRenderResultDto>> DesignPreview([FromBody] PrintDesignPreviewRequest request)
        => ApiResult<PrintRenderResultDto>.Ok(await _service.PreviewDesignAsync(request));

    /// <summary>
    /// 将指定打印模板在服务端导出为 PDF 文件。请求体包含模板编号 TemplateId 和变量字典 Variables，
    /// 服务先渲染模板 HTML 中的占位符，再去除样式、脚本和 HTML 标签并按 A4 页面分页排版生成 PDF，
    /// 最终以 application/pdf 附件流返回，文件名格式为“模板编码_时间戳.pdf”。模板不存在时返回 404。
    /// </summary>
    [HttpPost("render-pdf")]
    [Permission(PermissionCodes.PrintTemplate.Render)]
    public async Task<IActionResult> RenderPdf([FromBody] PrintRenderRequest request)
    {
        var (fileName, content) = await _pdfService.RenderTemplatePdfAsync(request);
        return File(content, "application/pdf", fileName);
    }

    /// <summary>
    /// 查询当前菜单可用的打印模板下拉选项：仅返回启用且绑定指定菜单的模板摘要，登录即可访问，
    /// 供通用数据表格打印弹窗选择“使用打印模板”；不暴露模板正文内容与管理接口权限。
    /// </summary>
    [HttpGet("by-menu/{menuId:long}")]
    public async Task<ApiResult<List<PrintTemplateOptionDto>>> GetByMenu(long menuId)
        => ApiResult<List<PrintTemplateOptionDto>>.Ok(await _service.GetEnabledByMenuAsync(menuId));

    /// <summary>
    /// 按当前菜单渲染绑定打印模板：登录即可访问但服务层强制校验模板启用且绑定菜单与请求菜单一致，
    /// 用于数据表格打印弹窗选择打印模板后获取最终打印 HTML，不满足绑定条件时返回业务异常。
    /// </summary>
    [HttpPost("render-by-menu/{menuId:long}")]
    public async Task<ApiResult<PrintRenderResultDto>> RenderByMenu(long menuId, [FromBody] PrintRenderRequest request)
        => ApiResult<PrintRenderResultDto>.Ok(await _service.RenderByMenuAsync(menuId, request));

    /// <summary>
    /// 分页查询打印模板。查询条件来自 PrintTemplateQuery：Keyword 模糊匹配模板名称、编码或备注，
    /// Status 按启用状态筛选，分页参数控制页码与每页数量；结果仅包含未删除模板，
    /// 按编号倒序返回当前页数据及总数。
    /// </summary>
    [HttpGet]
    [Permission(PermissionCodes.PrintTemplate.List)]
    public async Task<ApiResult<PageResult<PrintTemplateDto>>> GetPage([FromQuery] PrintTemplateQuery query)
        => ApiResult<PageResult<PrintTemplateDto>>.Ok(await _service.GetPageAsync(query));

    /// <summary>
    /// 按编号读取单个打印模板的完整定义，包括名称、编码、HTML 模板内容、备注、状态及创建/更新时间；
    /// 模板不存在或已删除时由服务层抛出 404 业务异常。
    /// </summary>
    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.PrintTemplate.List)]
    public async Task<ApiResult<PrintTemplateDto>> Get(long id)
        => ApiResult<PrintTemplateDto>.Ok(await _service.GetAsync(id));

    /// <summary>
    /// 新增打印模板。请求体包含模板名称、编码、HTML 内容、备注和状态；服务端校验编码在未删除模板中
    /// 唯一后，使用当前登录账号记录创建人并保存，返回新生成的模板主键编号。
    /// </summary>
    [HttpPost]
    [Permission(PermissionCodes.PrintTemplate.Create)]
    [OperationLog("打印模板", "新增模板")]
    public async Task<ApiResult<long>> Create([FromBody] SavePrintTemplateRequest request)
        => ApiResult<long>.Ok(await _service.CreateAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 编辑指定编号的打印模板。请求体字段与新增相同，服务端确认模板存在并排除自身后校验编码唯一性，
    /// 更新名称、编码、HTML 内容、备注、状态以及更新人和更新时间；成功后返回空数据结果。
    /// </summary>
    [HttpPut("{id:long}")]
    [Permission(PermissionCodes.PrintTemplate.Update)]
    [OperationLog("打印模板", "编辑模板")]
    public async Task<ApiResult<object?>> Update(long id, [FromBody] SavePrintTemplateRequest request)
    {
        await _service.UpdateAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    /// <summary>
    /// 软删除指定编号的打印模板。服务端确认模板存在后标记为已删除，并记录删除操作人与更新时间，
    /// 不物理移除历史数据；成功后返回空数据结果。
    /// </summary>
    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.PrintTemplate.Delete)]
    [OperationLog("打印模板", "删除模板")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _service.DeleteAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }

    /// <summary>
    /// 渲染打印模板的 HTML 预览结果。请求体包含模板编号 TemplateId 和变量字典 Variables，
    /// 服务端将模板内容中匹配 {{变量名}} 的占位符替换为经 HTML 编码后的变量值，
    /// 未提供对应取值的占位符保持原样，返回模板编码、标题和渲染后的 HTML，
    /// 用于前端在线预览或浏览器打印，不生成 PDF 文件。
    /// </summary>
    [HttpPost("render")]
    [Permission(PermissionCodes.PrintTemplate.Render)]
    public async Task<ApiResult<PrintRenderResultDto>> Render([FromBody] PrintRenderRequest request)
        => ApiResult<PrintRenderResultDto>.Ok(await _service.RenderAsync(request));
}
