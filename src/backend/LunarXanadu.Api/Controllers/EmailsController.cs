// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/EmailsController.cs（Web API 控制器、中间件、过滤器与后台服务）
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
/// EmailsController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/EmailsController.cs）
/// </summary>
[ApiController]
[Route("api/system/emails")]
[Authorize]
public class EmailsController : ControllerBase
{
    private readonly EmailService _emailService;
    private readonly EmailTemplateService _templateService;
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：初始化 EmailsController 实例及其依赖
    /// </summary>
    public EmailsController(
        EmailService emailService,
        EmailTemplateService templateService,
        ICurrentUser currentUser)
    {
        _emailService = emailService;
        _templateService = templateService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 获取配置（EmailsController.GetConfig）
    /// </summary>
    [HttpGet("config")]
    [Permission(PermissionCodes.Email.List)]
    public ApiResult<EmailConfigDto> GetConfig()
        => ApiResult<EmailConfigDto>.Ok(_emailService.GetConfig());

    /// <summary>
    /// 分页查询（EmailsController.GetPage）
    /// </summary>
    [HttpGet]
    [Permission(PermissionCodes.Email.List)]
    public async Task<ApiResult<PageResult<EmailLogDto>>> GetPage([FromQuery] EmailLogQuery query)
        => ApiResult<PageResult<EmailLogDto>>.Ok(await _emailService.GetPageAsync(query));

    /// <summary>
    /// 获取（EmailsController.Get）
    /// </summary>
    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.Email.List)]
    public async Task<ApiResult<EmailLogDto>> Get(long id)
        => ApiResult<EmailLogDto>.Ok(await _emailService.GetAsync(id));

    /// <summary>
    /// 发送（EmailsController.Send）
    /// </summary>
    [HttpPost("send")]
    [Permission(PermissionCodes.Email.Send)]
    [OperationLog("邮件发送", "发送邮件")]
    public async Task<ApiResult<EmailLogDto>> Send([FromBody] SendEmailRequest request)
        => ApiResult<EmailLogDto>.Ok(await _emailService.SendAsync(request, _currentUser.Account), "发送成功");

    /// <summary>
    /// 发送模板（EmailsController.SendTemplate）
    /// </summary>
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
