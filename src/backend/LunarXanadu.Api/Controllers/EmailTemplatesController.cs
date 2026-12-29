using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

[ApiController]
[Route("api/system/email-templates")]
[Authorize]
public class EmailTemplatesController : ControllerBase
{
    private readonly EmailTemplateService _templateService;
    private readonly ICurrentUser _currentUser;

    public EmailTemplatesController(EmailTemplateService templateService, ICurrentUser currentUser)
    {
        _templateService = templateService;
        _currentUser = currentUser;
    }

    [HttpGet]
    [Permission(PermissionCodes.EmailTemplate.List)]
    public async Task<ApiResult<PageResult<EmailTemplateDto>>> GetPage([FromQuery] EmailTemplateQuery query)
        => ApiResult<PageResult<EmailTemplateDto>>.Ok(await _templateService.GetPageAsync(query));

    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.EmailTemplate.List)]
    public async Task<ApiResult<EmailTemplateDto>> Get(long id)
        => ApiResult<EmailTemplateDto>.Ok(await _templateService.GetAsync(id));

    [HttpPost]
    [Permission(PermissionCodes.EmailTemplate.Create)]
    [OperationLog("邮件模板", "新增模板")]
    public async Task<ApiResult<long>> Create([FromBody] SaveEmailTemplateRequest request)
        => ApiResult<long>.Ok(await _templateService.CreateAsync(request, _currentUser.Account), "新增成功");

    [HttpPut("{id:long}")]
    [Permission(PermissionCodes.EmailTemplate.Update)]
    [OperationLog("邮件模板", "编辑模板")]
    public async Task<ApiResult<object?>> Update(long id, [FromBody] SaveEmailTemplateRequest request)
    {
        await _templateService.UpdateAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.EmailTemplate.Delete)]
    [OperationLog("邮件模板", "删除模板")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _templateService.DeleteAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }

    [HttpPost("preview")]
    [Permission(PermissionCodes.EmailTemplate.List)]
    public ApiResult<EmailTemplateRenderDto> Preview([FromBody] EmailTemplatePreviewRequest request)
        => ApiResult<EmailTemplateRenderDto>.Ok(_templateService.Render(request));
}
