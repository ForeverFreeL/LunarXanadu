using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

[ApiController]
[Route("api/system/plugin-market")]
[Authorize]
public class PluginMarketController : ControllerBase
{
    private readonly PluginMarketService _marketService;
    private readonly ICurrentUser _currentUser;

    public PluginMarketController(PluginMarketService marketService, ICurrentUser currentUser)
    {
        _marketService = marketService;
        _currentUser = currentUser;
    }

    [HttpGet]
    [Permission(PermissionCodes.Extension.PluginList)]
    public async Task<ApiResult<PageResult<PluginMarketItemDto>>> GetList([FromQuery] PluginMarketQuery query)
        => ApiResult<PageResult<PluginMarketItemDto>>.Ok(await _marketService.GetListAsync(query));

    [HttpGet("{code}/versions")]
    [Permission(PermissionCodes.Extension.PluginList)]
    public async Task<ApiResult<List<PluginVersionDto>>> Versions(string code)
        => ApiResult<List<PluginVersionDto>>.Ok(await _marketService.GetVersionsAsync(code));

    [HttpPost("{code}/install")]
    [Permission(PermissionCodes.Extension.PluginUpdate)]
    [OperationLog("插件市场", "安装插件")]
    public async Task<ApiResult<PluginMarketItemDto>> Install(string code)
        => ApiResult<PluginMarketItemDto>.Ok(await _marketService.InstallAsync(code, _currentUser.Account), "安装成功");

    [HttpPost("{code}/upgrade")]
    [Permission(PermissionCodes.Extension.PluginUpdate)]
    [OperationLog("插件市场", "升级插件")]
    public async Task<ApiResult<PluginMarketItemDto>> Upgrade(string code)
        => ApiResult<PluginMarketItemDto>.Ok(await _marketService.UpgradeAsync(code, _currentUser.Account), "升级成功");

    [HttpDelete("{code}")]
    [Permission(PermissionCodes.Extension.PluginUpdate)]
    [OperationLog("插件市场", "卸载插件")]
    public async Task<ApiResult<object?>> Uninstall(string code)
    {
        await _marketService.UninstallAsync(code, _currentUser.Account);
        return ApiResult.Ok(null, "卸载成功");
    }
}
