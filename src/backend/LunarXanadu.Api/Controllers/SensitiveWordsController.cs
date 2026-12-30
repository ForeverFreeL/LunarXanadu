// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/SensitiveWordsController.cs（Web API 控制器、中间件、过滤器与后台服务）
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
/// SensitiveWordsController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/SensitiveWordsController.cs）
/// </summary>
[ApiController]
[Route("api/system/sensitive-words")]
[Authorize]
public class SensitiveWordsController : ControllerBase
{
    private readonly SensitiveWordService _sensitiveWordService;
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：初始化 SensitiveWordsController 实例及其依赖
    /// </summary>
    public SensitiveWordsController(SensitiveWordService sensitiveWordService, ICurrentUser currentUser)
    {
        _sensitiveWordService = sensitiveWordService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 分页查询（SensitiveWordsController.GetPage）
    /// </summary>
    [HttpGet]
    [Permission(PermissionCodes.Sensitive.List)]
    public async Task<ApiResult<PageResult<SensitiveWordDto>>> GetPage([FromQuery] SensitiveWordQuery query)
        => ApiResult<PageResult<SensitiveWordDto>>.Ok(await _sensitiveWordService.GetPageAsync(query));

    /// <summary>
    /// 获取（SensitiveWordsController.Get）
    /// </summary>
    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.Sensitive.List)]
    public async Task<ApiResult<SensitiveWordDto>> Get(long id)
        => ApiResult<SensitiveWordDto>.Ok(await _sensitiveWordService.GetAsync(id));

    /// <summary>
    /// 创建（SensitiveWordsController.Create）
    /// </summary>
    [HttpPost]
    [Permission(PermissionCodes.Sensitive.Create)]
    [OperationLog("敏感词管理", "新增敏感词")]
    public async Task<ApiResult<long>> Create([FromBody] SaveSensitiveWordRequest request)
        => ApiResult<long>.Ok(await _sensitiveWordService.CreateAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 更新（SensitiveWordsController.Update）
    /// </summary>
    [HttpPut("{id:long}")]
    [Permission(PermissionCodes.Sensitive.Update)]
    [OperationLog("敏感词管理", "编辑敏感词")]
    public async Task<ApiResult<object?>> Update(long id, [FromBody] SaveSensitiveWordRequest request)
    {
        await _sensitiveWordService.UpdateAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    /// <summary>
    /// 删除（SensitiveWordsController.Delete）
    /// </summary>
    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.Sensitive.Delete)]
    [OperationLog("敏感词管理", "删除敏感词")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _sensitiveWordService.DeleteAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }

    /// <summary>
    /// 检查（SensitiveWordsController.Check）
    /// </summary>
    [HttpPost("check")]
    [Permission(PermissionCodes.Sensitive.Check)]
    public async Task<ApiResult<SensitiveCheckResultDto>> Check([FromBody] SensitiveCheckRequest request)
        => ApiResult<SensitiveCheckResultDto>.Ok(await _sensitiveWordService.CheckAsync(request.Text));
}
