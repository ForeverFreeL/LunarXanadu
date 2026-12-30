// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/PrintTemplatesController.cs（Web API 控制器、中间件、过滤器与后台服务）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

/// <summary>
/// PrintTemplatesController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/PrintTemplatesController.cs）
/// </summary>
[ApiController]
[Route("api/system/print-templates")]
[Authorize]
public class PrintTemplatesController : ControllerBase
{
    private readonly PrintTemplateService _service;
    private readonly PdfService _pdfService;
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：初始化 PrintTemplatesController 实例及其依赖
    /// </summary>
    public PrintTemplatesController(PrintTemplateService service, PdfService pdfService, ICurrentUser currentUser)
    {
        _service = service;
        _pdfService = pdfService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 渲染 PDF（PrintTemplatesController.RenderPdf）
    /// </summary>
    [HttpPost("render-pdf")]
    [Permission(PermissionCodes.PrintTemplate.Render)]
    public async Task<IActionResult> RenderPdf([FromBody] PrintRenderRequest request)
    {
        var (fileName, content) = await _pdfService.RenderTemplatePdfAsync(request);
        return File(content, "application/pdf", fileName);
    }

    /// <summary>
    /// 分页查询（PrintTemplatesController.GetPage）
    /// </summary>
    [HttpGet]
    [Permission(PermissionCodes.PrintTemplate.List)]
    public async Task<ApiResult<PageResult<PrintTemplateDto>>> GetPage([FromQuery] PrintTemplateQuery query)
        => ApiResult<PageResult<PrintTemplateDto>>.Ok(await _service.GetPageAsync(query));

    /// <summary>
    /// 获取（PrintTemplatesController.Get）
    /// </summary>
    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.PrintTemplate.List)]
    public async Task<ApiResult<PrintTemplateDto>> Get(long id)
        => ApiResult<PrintTemplateDto>.Ok(await _service.GetAsync(id));

    /// <summary>
    /// 创建（PrintTemplatesController.Create）
    /// </summary>
    [HttpPost]
    [Permission(PermissionCodes.PrintTemplate.Create)]
    [OperationLog("打印模板", "新增模板")]
    public async Task<ApiResult<long>> Create([FromBody] SavePrintTemplateRequest request)
        => ApiResult<long>.Ok(await _service.CreateAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 更新（PrintTemplatesController.Update）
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
    /// 删除（PrintTemplatesController.Delete）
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
    /// 渲染（PrintTemplatesController.Render）
    /// </summary>
    [HttpPost("render")]
    [Permission(PermissionCodes.PrintTemplate.Render)]
    public async Task<ApiResult<PrintRenderResultDto>> Render([FromBody] PrintRenderRequest request)
        => ApiResult<PrintRenderResultDto>.Ok(await _service.RenderAsync(request));
}
