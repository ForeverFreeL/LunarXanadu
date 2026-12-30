// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/PluginPackagesController.cs（Web API 控制器、中间件、过滤器与后台服务）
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
/// PluginPackagesController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/PluginPackagesController.cs）
/// </summary>
[ApiController]
[Route("api/system/plugin-packages")]
[Authorize]
public class PluginPackagesController : ControllerBase
{
    private readonly PluginRuntimeService _runtime;
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：初始化 PluginPackagesController 实例及其依赖
    /// </summary>
    public PluginPackagesController(PluginRuntimeService runtime, ICurrentUser currentUser)
    {
        _runtime = runtime;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 处理 Loaded 相关业务逻辑（PluginPackagesController.Loaded）
    /// </summary>
    [HttpGet("loaded")]
    [Permission(PermissionCodes.Extension.PluginList)]
    public ApiResult<List<LoadedPluginDto>> Loaded() => ApiResult<List<LoadedPluginDto>>.Ok(_runtime.GetLoaded());

    /// <summary>
    /// 安装（PluginPackagesController.Install）
    /// </summary>
    [HttpPost("install")]
    [Permission(PermissionCodes.Extension.PluginUpdate)]
    [OperationLog("插件市场", "安装外部插件包")]
    public async Task<ApiResult<PluginPackageResultDto>> Install([FromBody] InstallPluginPackageRequest request)
        => ApiResult<PluginPackageResultDto>.Ok(await _runtime.InstallPackageAsync(request.PackageBase64, _currentUser.Account), "安装成功");

    /// <summary>
    /// 调用（PluginPackagesController.Invoke）
    /// </summary>
    [HttpPost("{code}/invoke")]
    [Permission(PermissionCodes.Extension.PluginList)]
    public async Task<ApiResult<PluginPackageResultDto>> Invoke(string code, [FromBody] PluginInvokeRequest request)
        => ApiResult<PluginPackageResultDto>.Ok(await _runtime.InvokeAsync(code, request.Action, request.Payload));

    /// <summary>
    /// 卸载（PluginPackagesController.Uninstall）
    /// </summary>
    [HttpDelete("{code}")]
    [Permission(PermissionCodes.Extension.PluginUpdate)]
    [OperationLog("插件市场", "卸载外部插件包")]
    public async Task<ApiResult<object?>> Uninstall(string code)
    {
        await _runtime.UninstallPackageAsync(code, _currentUser.Account);
        return ApiResult.Ok(null, "卸载成功");
    }
}
