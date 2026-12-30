// 邮件发送与记录控制器：提供邮件配置查看、邮件发送日志分页与详情查询、直接发送邮件以及基于模板渲染后发送邮件的接口。
// 发送动作会写入 SysEmailLog 记录并发布邮件已发送领域事件，在 SMTP 模式下真正投递失败时仍保留失败日志后抛出业务异常。
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

/// <summary>
/// 邮件控制器，挂载在 <c>api/system/emails</c> 路由下，属于系统管理模块的邮件子系统。
/// 负责读取当前邮件发送配置（模式、SMTP 主机端口、发件人、超时等）、查询邮件发送日志、发送纯文本/HTML 邮件，
/// 以及按模板编码加载启用中的邮件模板、替换占位变量后投递邮件；发送类操作记录“邮件发送”操作日志并校验邮件发送权限。
/// </summary>
[ApiController]
[Route("api/system/emails")]
[Authorize]
public class EmailsController : ControllerBase
{
    // 邮件核心服务：读取配置、分页与按编号查询发送日志，并执行邮件格式校验、日志落库、SMTP 投递与领域事件发布。
    private readonly EmailService _emailService;
    // 邮件模板服务：在按模板发送时根据模板编码加载模板内容，并替换主题与正文中的 {{变量}} 占位符。
    private readonly EmailTemplateService _templateService;
    // 当前登录用户访问器：提供操作人账号，用于写入邮件日志的创建/更新人以及操作审计字段。
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 注入邮件控制器依赖：<paramref name="emailService"/> 负责配置读取与邮件发送全流程，<paramref name="templateService"/> 负责模板查找与变量渲染，
    /// <paramref name="currentUser"/> 用于获取当前操作人账号并记录到邮件日志与模板校验流程中。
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
    /// 查看当前生效的邮件发送配置：返回发送模式（Smtp 或 Log）、SMTP 主机、端口、是否启用 SSL、发件人地址与名称及超时秒数。
    /// 该配置来自应用启动时绑定的 EmailSettings，仅做只读展示，不包含邮箱密码等敏感凭据。
    /// </summary>
    [HttpGet("config")]
    [Permission(PermissionCodes.Email.List)]
    public ApiResult<EmailConfigDto> GetConfig()
        => ApiResult<EmailConfigDto>.Ok(_emailService.GetConfig());

    /// <summary>
    /// 分页查询邮件发送日志：<paramref name="query"/> 支持按发送状态筛选（1 成功、0 失败）以及按关键字模糊匹配收件人、主题或正文，
    /// 按编号倒序返回未删除的邮件记录及其总数、页码和每页条数。
    /// </summary>
    [HttpGet]
    [Permission(PermissionCodes.Email.List)]
    public async Task<ApiResult<PageResult<EmailLogDto>>> GetPage([FromQuery] EmailLogQuery query)
        => ApiResult<PageResult<EmailLogDto>>.Ok(await _emailService.GetPageAsync(query));

    /// <summary>
    /// 查询单条邮件发送日志详情：根据 <paramref name="id"/> 返回收件人、主题、正文、是否 HTML、发送状态、失败原因、发送模式与实际发送时间；
    /// 记录不存在或已被软删除时抛出 404 业务异常。
    /// </summary>
    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.Email.List)]
    public async Task<ApiResult<EmailLogDto>> Get(long id)
        => ApiResult<EmailLogDto>.Ok(await _emailService.GetAsync(id));

    /// <summary>
    /// 直接发送一封邮件：<paramref name="request"/> 指定收件人邮箱、主题、正文以及是否为 HTML 内容。
    /// 服务会校验收件人格式并先落库发送日志，Log 模式仅记录不实际投递，Smtp 模式通过配置的 SMTP 服务器发送；
    /// 成功后返回对应邮件日志并提示“发送成功”，投递失败时会先记录错误再抛出业务异常。该操作需要邮件发送权限并记录操作日志。
    /// </summary>
    [HttpPost("send")]
    [Permission(PermissionCodes.Email.Send)]
    [OperationLog("邮件发送", "发送邮件")]
    public async Task<ApiResult<EmailLogDto>> Send([FromBody] SendEmailRequest request)
        => ApiResult<EmailLogDto>.Ok(await _emailService.SendAsync(request, _currentUser.Account), "发送成功");

    /// <summary>
    /// 按邮件模板发送邮件：<paramref name="request"/> 提供模板编码、收件人邮箱与变量字典。
    /// 控制器先按模板编码（去除首尾空白）加载模板，模板被禁用时拒绝发送；随后用变量渲染主题与正文中的 {{占位符}}，
    /// 继承模板的 HTML 标记调用邮件服务投递并返回发送日志。模板不存在、已禁用或投递失败均返回业务异常，
    /// 该操作需要邮件发送权限并记录操作日志。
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
