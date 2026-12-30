// 邮件模板管理控制器：提供邮件模板的分页与详情查询、新增、编辑、软删除以及占位变量渲染预览接口。
// 模板编码全局唯一且支持 {{变量名}} 占位符，预览接口直接渲染传入的主题与正文而不持久化。
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

/// <summary>
/// 邮件模板控制器，挂载在 <c>api/system/email-templates</c> 路由下，属于系统管理模块的邮件子系统。
/// 负责维护用于自动或手动发送邮件的可复用模板（编码、名称、主题、正文、是否 HTML、启停状态与备注），
/// 支持按关键字与状态检索、校验模板编码唯一性、记录创建/更新人，并提供一个不落库的模板占位符渲染预览能力。
/// </summary>
[ApiController]
[Route("api/system/email-templates")]
[Authorize]
public class EmailTemplatesController : ControllerBase
{
    // 邮件模板领域服务：负责模板分页检索、唯一编码校验、新增/更新/软删除的持久化，以及占位符替换渲染。
    private readonly EmailTemplateService _templateService;
    // 当前登录用户访问器：为新增、更新、删除操作提供操作人账号，写入模板的 CreateBy/UpdateBy 审计字段。
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 注入模板控制器依赖：<paramref name="templateService"/> 承担模板的查询、增删改与渲染业务，
    /// <paramref name="currentUser"/> 提供当前登录账号用于记录模板变更审计信息。
    /// </summary>
    public EmailTemplatesController(EmailTemplateService templateService, ICurrentUser currentUser)
    {
        _templateService = templateService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 分页查询邮件模板：<paramref name="query"/> 可按状态筛选（0 禁用、1 启用），并支持关键字模糊匹配模板编码、名称或主题，
    /// 按编号倒序返回未删除模板及其总数、分页信息。
    /// </summary>
    [HttpGet]
    [Permission(PermissionCodes.EmailTemplate.List)]
    public async Task<ApiResult<PageResult<EmailTemplateDto>>> GetPage([FromQuery] EmailTemplateQuery query)
        => ApiResult<PageResult<EmailTemplateDto>>.Ok(await _templateService.GetPageAsync(query));

    /// <summary>
    /// 查询单个邮件模板详情：根据 <paramref name="id"/> 返回编码、名称、主题、正文、HTML 标记、启停状态、备注及创建/更新时间；
    /// 模板不存在或已被软删除时抛出 404 业务异常。
    /// </summary>
    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.EmailTemplate.List)]
    public async Task<ApiResult<EmailTemplateDto>> Get(long id)
        => ApiResult<EmailTemplateDto>.Ok(await _templateService.GetAsync(id));

    /// <summary>
    /// 新增邮件模板：由 <paramref name="request"/> 提供模板编码、名称、主题、正文、是否 HTML、初始状态与备注。
    /// 服务会裁剪文本并校验模板编码在未删除模板中唯一，成功后以当前登录账号记录创建人并返回新模板编号。
    /// 该操作需要模板新增权限并记录“邮件模板/新增模板”操作日志。
    /// </summary>
    [HttpPost]
    [Permission(PermissionCodes.EmailTemplate.Create)]
    [OperationLog("邮件模板", "新增模板")]
    public async Task<ApiResult<long>> Create([FromBody] SaveEmailTemplateRequest request)
        => ApiResult<long>.Ok(await _templateService.CreateAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 编辑既有邮件模板：根据路径参数 <paramref name="id"/> 定位未删除模板，并使用 <paramref name="request"/> 覆盖编码、名称、主题、正文、
    /// 是否 HTML、状态与备注；更新时会排除自身校验编码唯一性，并记录更新人与更新时间。
    /// 该操作需要模板编辑权限并记录“邮件模板/编辑模板”操作日志。
    /// </summary>
    [HttpPut("{id:long}")]
    [Permission(PermissionCodes.EmailTemplate.Update)]
    [OperationLog("邮件模板", "编辑模板")]
    public async Task<ApiResult<object?>> Update(long id, [FromBody] SaveEmailTemplateRequest request)
    {
        await _templateService.UpdateAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    /// <summary>
    /// 软删除邮件模板：根据 <paramref name="id"/> 校验模板存在后将其标记为已删除并记录删除操作人，不物理移除数据。
    /// 该操作需要模板删除权限并记录“邮件模板/删除模板”操作日志。
    /// </summary>
    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.EmailTemplate.Delete)]
    [OperationLog("邮件模板", "删除模板")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _templateService.DeleteAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }

    /// <summary>
    /// 预览模板渲染效果：使用 <paramref name="request"/> 中传入的主题、正文与变量字典，将形如 <c>{{变量名}}</c> 的占位符
    /// 替换为变量值（未提供的变量保持原样），返回渲染后的主题与正文。该接口不读取或修改任何模板数据。
    /// </summary>
    [HttpPost("preview")]
    [Permission(PermissionCodes.EmailTemplate.List)]
    public ApiResult<EmailTemplateRenderDto> Preview([FromBody] EmailTemplatePreviewRequest request)
        => ApiResult<EmailTemplateRenderDto>.Ok(_templateService.Render(request));
}
