using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

[ApiController]
[Route("api/monitor/server")]
[Authorize]
public class ServerMonitorController : ControllerBase
{
    private readonly ServerMonitorService _serverMonitorService;

    public ServerMonitorController(ServerMonitorService serverMonitorService)
    {
        _serverMonitorService = serverMonitorService;
    }

    [HttpGet]
    [Permission(PermissionCodes.Server.View)]
    public async Task<ApiResult<ServerMonitorDto>> Get(CancellationToken cancellationToken)
        => ApiResult<ServerMonitorDto>.Ok(await _serverMonitorService.GetAsync(cancellationToken));
}
