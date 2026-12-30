// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/DashboardController.cs（Web API 控制器、中间件、过滤器与后台服务）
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
/// DashboardController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/DashboardController.cs）
/// </summary>
[ApiController]
[Route("api/dashboard")]
[Authorize]
public class DashboardController : ControllerBase
{
    private readonly DashboardService _dashboardService;

    /// <summary>
    /// 构造函数：初始化 DashboardController 实例及其依赖
    /// </summary>
    public DashboardController(DashboardService dashboardService)
    {
        _dashboardService = dashboardService;
    }

    /// <summary>
    /// 获取汇总（DashboardController.GetSummary）
    /// </summary>
    [HttpGet("summary")]
    [Permission(PermissionCodes.DashboardView)]
    public async Task<ApiResult<DashboardSummaryDto>> GetSummary()
        => ApiResult<DashboardSummaryDto>.Ok(await _dashboardService.GetSummaryAsync());
}
