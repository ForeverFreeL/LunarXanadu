using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

[ApiController]
[Route("api/screen")]
[Authorize]
public class ScreenController : ControllerBase
{
    private readonly ScreenService _screenService;

    public ScreenController(ScreenService screenService) => _screenService = screenService;

    [HttpGet("overview")]
    [Permission(PermissionCodes.Screen.View)]
    public async Task<ApiResult<ScreenOverviewDto>> Overview()
        => ApiResult<ScreenOverviewDto>.Ok(await _screenService.GetOverviewAsync());
}
