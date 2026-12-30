// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/EmailTemplatesController.cs（Web API 控制器、中间件、过滤器与后台服务）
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
/// EmailTemplatesController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/EmailTemplatesController.cs）
/// </summary>
[ApiController]
[Route("api/system/email-templates")]
[Authorize]
public class EmailTemplatesController : ControllerBase
{
    private readonly EmailTemplateService _templateService;
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：初始化 EmailTemplatesController 实例及其依赖
    /// </summary>
    public EmailTemplatesController(EmailTemplateService templateService, ICurrentUser currentUser)
    {
        _templateService = templateService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 分页查询（EmailTemplatesController.GetPage）
    /// </summary>
    [HttpGet]
    [Permission(PermissionCodes.EmailTemplate.List)]
    public async Task<ApiResult<PageResult<EmailTemplateDto>>> GetPage([FromQuery] EmailTemplateQuery query)
        => ApiResult<PageResult<EmailTemplateDto>>.Ok(await _templateService.GetPageAsync(query));

    /// <summary>
    /// 获取（EmailTemplatesController.Get）
    /// </summary>
    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.EmailTemplate.List)]
    public async Task<ApiResult<EmailTemplateDto>> Get(long id)
        => ApiResult<EmailTemplateDto>.Ok(await _templateService.GetAsync(id));

    /// <summary>
    /// 创建（EmailTemplatesController.Create）
    /// </summary>
    [HttpPost]
    [Permission(PermissionCodes.EmailTemplate.Create)]
    [OperationLog("邮件模板", "新增模板")]
    public async Task<ApiResult<long>> Create([FromBody] SaveEmailTemplateRequest request)
        => ApiResult<long>.Ok(await _templateService.CreateAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 更新（EmailTemplatesController.Update）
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
    /// 删除（EmailTemplatesController.Delete）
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
    /// 预览（EmailTemplatesController.Preview）
    /// </summary>
    [HttpPost("preview")]
    [Permission(PermissionCodes.EmailTemplate.List)]
    public ApiResult<EmailTemplateRenderDto> Preview([FromBody] EmailTemplatePreviewRequest request)
        => ApiResult<EmailTemplateRenderDto>.Ok(_templateService.Render(request));
}
