using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyAdmin.Api.Filters;
using MyAdmin.Application.Services;
using MyAdmin.Core.Common;
using MyAdmin.Core.Dtos;

namespace MyAdmin.Api.Controllers;

[ApiController]
[Route("api/dashboard")]
[Authorize]
public class DashboardController : ControllerBase
{
    private readonly DashboardService _dashboardService;

    public DashboardController(DashboardService dashboardService)
    {
        _dashboardService = dashboardService;
    }

    [HttpGet("summary")]
    [Permission(PermissionCodes.DashboardView)]
    public async Task<ApiResult<DashboardSummaryDto>> GetSummary()
        => ApiResult<DashboardSummaryDto>.Ok(await _dashboardService.GetSummaryAsync());
}
