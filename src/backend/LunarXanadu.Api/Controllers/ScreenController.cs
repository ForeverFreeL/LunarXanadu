// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/ScreenController.cs（Web API 控制器、中间件、过滤器与后台服务）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

/// <summary>
/// ScreenController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/ScreenController.cs）
/// </summary>
[ApiController]
[Route("api/screen")]
[Authorize]
public class ScreenController : ControllerBase
{
    private readonly ScreenService _screenService;

    /// <summary>
    /// 构造函数：初始化 ScreenController 实例及其依赖
    /// </summary>
    public ScreenController(ScreenService screenService) => _screenService = screenService;

    /// <summary>
    /// 概览（ScreenController.Overview）
    /// </summary>
    [HttpGet("overview")]
    [Permission(PermissionCodes.Screen.View)]
    public async Task<ApiResult<ScreenOverviewDto>> Overview()
        => ApiResult<ScreenOverviewDto>.Ok(await _screenService.GetOverviewAsync());
}
