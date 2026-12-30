using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

[ApiController]
[Route("api/system/print-templates")]
[Authorize]
public class PrintTemplatesController : ControllerBase
{
    private readonly PrintTemplateService _service;
    private readonly PdfService _pdfService;
    private readonly ICurrentUser _currentUser;

    public PrintTemplatesController(PrintTemplateService service, PdfService pdfService, ICurrentUser currentUser)
    {
        _service = service;
        _pdfService = pdfService;
        _currentUser = currentUser;
    }

    [HttpPost("render-pdf")]
    [Permission(PermissionCodes.PrintTemplate.Render)]
    public async Task<IActionResult> RenderPdf([FromBody] PrintRenderRequest request)
    {
        var (fileName, content) = await _pdfService.RenderTemplatePdfAsync(request);
        return File(content, "application/pdf", fileName);
    }

    [HttpGet]
    [Permission(PermissionCodes.PrintTemplate.List)]
    public async Task<ApiResult<PageResult<PrintTemplateDto>>> GetPage([FromQuery] PrintTemplateQuery query)
        => ApiResult<PageResult<PrintTemplateDto>>.Ok(await _service.GetPageAsync(query));

    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.PrintTemplate.List)]
    public async Task<ApiResult<PrintTemplateDto>> Get(long id)
        => ApiResult<PrintTemplateDto>.Ok(await _service.GetAsync(id));

    [HttpPost]
    [Permission(PermissionCodes.PrintTemplate.Create)]
    [OperationLog("打印模板", "新增模板")]
    public async Task<ApiResult<long>> Create([FromBody] SavePrintTemplateRequest request)
        => ApiResult<long>.Ok(await _service.CreateAsync(request, _currentUser.Account), "新增成功");

    [HttpPut("{id:long}")]
    [Permission(PermissionCodes.PrintTemplate.Update)]
    [OperationLog("打印模板", "编辑模板")]
    public async Task<ApiResult<object?>> Update(long id, [FromBody] SavePrintTemplateRequest request)
    {
        await _service.UpdateAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.PrintTemplate.Delete)]
    [OperationLog("打印模板", "删除模板")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _service.DeleteAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }

    [HttpPost("render")]
    [Permission(PermissionCodes.PrintTemplate.Render)]
    public async Task<ApiResult<PrintRenderResultDto>> Render([FromBody] PrintRenderRequest request)
        => ApiResult<PrintRenderResultDto>.Ok(await _service.RenderAsync(request));
}
