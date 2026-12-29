using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

[ApiController]
[Route("api/system/configs")]
[Authorize]
public class ConfigsController : ControllerBase
{
    private readonly ConfigService _configService;
    private readonly ICurrentUser _currentUser;

    public ConfigsController(ConfigService configService, ICurrentUser currentUser)
    {
        _configService = configService;
        _currentUser = currentUser;
    }

    [HttpGet]
    [Permission(PermissionCodes.Config.List)]
    public async Task<ApiResult<PageResult<ConfigDto>>> GetPage([FromQuery] ConfigQuery query)
        => ApiResult<PageResult<ConfigDto>>.Ok(await _configService.GetPageAsync(query));

    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.Config.List)]
    public async Task<ApiResult<ConfigDto>> Get(long id)
        => ApiResult<ConfigDto>.Ok(await _configService.GetAsync(id));

    [HttpPost]
    [Permission(PermissionCodes.Config.Create)]
    [OperationLog("系统配置", "新增配置")]
    public async Task<ApiResult<long>> Create([FromBody] CreateConfigRequest request)
        => ApiResult<long>.Ok(await _configService.CreateAsync(request, _currentUser.Account), "新增成功");

    [HttpPut("{id:long}")]
    [Permission(PermissionCodes.Config.Update)]
    [OperationLog("系统配置", "编辑配置")]
    public async Task<ApiResult<object?>> Update(long id, [FromBody] UpdateConfigRequest request)
    {
        await _configService.UpdateAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.Config.Delete)]
    [OperationLog("系统配置", "删除配置")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _configService.DeleteAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }
}
