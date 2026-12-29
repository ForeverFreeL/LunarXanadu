using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

[ApiController]
[Route("api/system/sensitive-words")]
[Authorize]
public class SensitiveWordsController : ControllerBase
{
    private readonly SensitiveWordService _sensitiveWordService;
    private readonly ICurrentUser _currentUser;

    public SensitiveWordsController(SensitiveWordService sensitiveWordService, ICurrentUser currentUser)
    {
        _sensitiveWordService = sensitiveWordService;
        _currentUser = currentUser;
    }

    [HttpGet]
    [Permission(PermissionCodes.Sensitive.List)]
    public async Task<ApiResult<PageResult<SensitiveWordDto>>> GetPage([FromQuery] SensitiveWordQuery query)
        => ApiResult<PageResult<SensitiveWordDto>>.Ok(await _sensitiveWordService.GetPageAsync(query));

    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.Sensitive.List)]
    public async Task<ApiResult<SensitiveWordDto>> Get(long id)
        => ApiResult<SensitiveWordDto>.Ok(await _sensitiveWordService.GetAsync(id));

    [HttpPost]
    [Permission(PermissionCodes.Sensitive.Create)]
    [OperationLog("敏感词管理", "新增敏感词")]
    public async Task<ApiResult<long>> Create([FromBody] SaveSensitiveWordRequest request)
        => ApiResult<long>.Ok(await _sensitiveWordService.CreateAsync(request, _currentUser.Account), "新增成功");

    [HttpPut("{id:long}")]
    [Permission(PermissionCodes.Sensitive.Update)]
    [OperationLog("敏感词管理", "编辑敏感词")]
    public async Task<ApiResult<object?>> Update(long id, [FromBody] SaveSensitiveWordRequest request)
    {
        await _sensitiveWordService.UpdateAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.Sensitive.Delete)]
    [OperationLog("敏感词管理", "删除敏感词")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _sensitiveWordService.DeleteAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }

    [HttpPost("check")]
    [Permission(PermissionCodes.Sensitive.Check)]
    public async Task<ApiResult<SensitiveCheckResultDto>> Check([FromBody] SensitiveCheckRequest request)
        => ApiResult<SensitiveCheckResultDto>.Ok(await _sensitiveWordService.CheckAsync(request.Text));
}
