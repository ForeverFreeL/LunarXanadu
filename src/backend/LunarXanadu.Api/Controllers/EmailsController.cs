using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

[ApiController]
[Route("api/system/emails")]
[Authorize]
public class EmailsController : ControllerBase
{
    private readonly EmailService _emailService;
    private readonly EmailTemplateService _templateService;
    private readonly ICurrentUser _currentUser;

    public EmailsController(
        EmailService emailService,
        EmailTemplateService templateService,
        ICurrentUser currentUser)
    {
        _emailService = emailService;
        _templateService = templateService;
        _currentUser = currentUser;
    }

    [HttpGet("config")]
    [Permission(PermissionCodes.Email.List)]
    public ApiResult<EmailConfigDto> GetConfig()
        => ApiResult<EmailConfigDto>.Ok(_emailService.GetConfig());

    [HttpGet]
    [Permission(PermissionCodes.Email.List)]
    public async Task<ApiResult<PageResult<EmailLogDto>>> GetPage([FromQuery] EmailLogQuery query)
        => ApiResult<PageResult<EmailLogDto>>.Ok(await _emailService.GetPageAsync(query));

    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.Email.List)]
    public async Task<ApiResult<EmailLogDto>> Get(long id)
        => ApiResult<EmailLogDto>.Ok(await _emailService.GetAsync(id));

    [HttpPost("send")]
    [Permission(PermissionCodes.Email.Send)]
    [OperationLog("邮件发送", "发送邮件")]
    public async Task<ApiResult<EmailLogDto>> Send([FromBody] SendEmailRequest request)
        => ApiResult<EmailLogDto>.Ok(await _emailService.SendAsync(request, _currentUser.Account), "发送成功");

    [HttpPost("send-template")]
    [Permission(PermissionCodes.Email.Send)]
    [OperationLog("邮件发送", "按模板发送邮件")]
    public async Task<ApiResult<EmailLogDto>> SendTemplate([FromBody] SendTemplateEmailRequest request)
    {
        var template = await _templateService.GetByCodeAsync(request.TemplateCode.Trim());
        if (template.Status != 1)
        {
            throw new BusinessException("邮件模板已禁用");
        }

        var rendered = _templateService.RenderTemplate(template, request.Variables);
        var result = await _emailService.SendAsync(
            new SendEmailRequest
            {
                To = request.To,
                Subject = rendered.Subject,
                Body = rendered.Body,
                IsHtml = template.IsHtml
            },
            _currentUser.Account);
        return ApiResult<EmailLogDto>.Ok(result, "发送成功");
    }
}
