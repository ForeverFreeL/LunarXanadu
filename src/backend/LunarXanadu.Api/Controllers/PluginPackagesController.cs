using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

[ApiController]
[Route("api/system/plugin-packages")]
[Authorize]
public class PluginPackagesController : ControllerBase
{
    private readonly PluginRuntimeService _runtime;
    private readonly ICurrentUser _currentUser;

    public PluginPackagesController(PluginRuntimeService runtime, ICurrentUser currentUser)
    {
        _runtime = runtime;
        _currentUser = currentUser;
    }

    [HttpGet("loaded")]
    [Permission(PermissionCodes.Extension.PluginList)]
    public ApiResult<List<LoadedPluginDto>> Loaded() => ApiResult<List<LoadedPluginDto>>.Ok(_runtime.GetLoaded());

    [HttpPost("install")]
    [Permission(PermissionCodes.Extension.PluginUpdate)]
    [OperationLog("插件市场", "安装外部插件包")]
    public async Task<ApiResult<PluginPackageResultDto>> Install([FromBody] InstallPluginPackageRequest request)
        => ApiResult<PluginPackageResultDto>.Ok(await _runtime.InstallPackageAsync(request.PackageBase64, _currentUser.Account), "安装成功");

    [HttpPost("{code}/invoke")]
    [Permission(PermissionCodes.Extension.PluginList)]
    public async Task<ApiResult<PluginPackageResultDto>> Invoke(string code, [FromBody] PluginInvokeRequest request)
        => ApiResult<PluginPackageResultDto>.Ok(await _runtime.InvokeAsync(code, request.Action, request.Payload));

    [HttpDelete("{code}")]
    [Permission(PermissionCodes.Extension.PluginUpdate)]
    [OperationLog("插件市场", "卸载外部插件包")]
    public async Task<ApiResult<object?>> Uninstall(string code)
    {
        await _runtime.UninstallPackageAsync(code, _currentUser.Account);
        return ApiResult.Ok(null, "卸载成功");
    }
}
