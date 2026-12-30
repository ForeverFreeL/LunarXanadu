// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/PluginMarketController.cs（Web API 控制器、中间件、过滤器与后台服务）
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
/// PluginMarketController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/PluginMarketController.cs）
/// </summary>
[ApiController]
[Route("api/system/plugin-market")]
[Authorize]
public class PluginMarketController : ControllerBase
{
    private readonly PluginMarketService _marketService;
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：初始化 PluginMarketController 实例及其依赖
    /// </summary>
    public PluginMarketController(PluginMarketService marketService, ICurrentUser currentUser)
    {
        _marketService = marketService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 获取列表（PluginMarketController.GetList）
    /// </summary>
    [HttpGet]
    [Permission(PermissionCodes.Extension.PluginList)]
    public async Task<ApiResult<PageResult<PluginMarketItemDto>>> GetList([FromQuery] PluginMarketQuery query)
        => ApiResult<PageResult<PluginMarketItemDto>>.Ok(await _marketService.GetListAsync(query));

    /// <summary>
    /// 处理 Versions 相关业务逻辑（PluginMarketController.Versions）
    /// </summary>
    [HttpGet("{code}/versions")]
    [Permission(PermissionCodes.Extension.PluginList)]
    public async Task<ApiResult<List<PluginVersionDto>>> Versions(string code)
        => ApiResult<List<PluginVersionDto>>.Ok(await _marketService.GetVersionsAsync(code));

    /// <summary>
    /// 安装（PluginMarketController.Install）
    /// </summary>
    [HttpPost("{code}/install")]
    [Permission(PermissionCodes.Extension.PluginUpdate)]
    [OperationLog("插件市场", "安装插件")]
    public async Task<ApiResult<PluginMarketItemDto>> Install(string code)
        => ApiResult<PluginMarketItemDto>.Ok(await _marketService.InstallAsync(code, _currentUser.Account), "安装成功");

    /// <summary>
    /// 处理 Upgrade 相关业务逻辑（PluginMarketController.Upgrade）
    /// </summary>
    [HttpPost("{code}/upgrade")]
    [Permission(PermissionCodes.Extension.PluginUpdate)]
    [OperationLog("插件市场", "升级插件")]
    public async Task<ApiResult<PluginMarketItemDto>> Upgrade(string code)
        => ApiResult<PluginMarketItemDto>.Ok(await _marketService.UpgradeAsync(code, _currentUser.Account), "升级成功");

    /// <summary>
    /// 卸载（PluginMarketController.Uninstall）
    /// </summary>
    [HttpDelete("{code}")]
    [Permission(PermissionCodes.Extension.PluginUpdate)]
    [OperationLog("插件市场", "卸载插件")]
    public async Task<ApiResult<object?>> Uninstall(string code)
    {
        await _marketService.UninstallAsync(code, _currentUser.Account);
        return ApiResult.Ok(null, "卸载成功");
    }
}
