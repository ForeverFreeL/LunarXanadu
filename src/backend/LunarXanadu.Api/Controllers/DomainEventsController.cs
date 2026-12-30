using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

[ApiController]
[Route("api/monitor/events")]
[Authorize]
public class DomainEventsController : ControllerBase
{
    private readonly DomainEventService _domainEventService;

    public DomainEventsController(DomainEventService domainEventService)
    {
        _domainEventService = domainEventService;
    }

    [HttpGet]
    [Permission(PermissionCodes.DomainEvent.List)]
    public async Task<ApiResult<PageResult<DomainEventDto>>> GetPage([FromQuery] DomainEventQuery query)
        => ApiResult<PageResult<DomainEventDto>>.Ok(await _domainEventService.GetPageAsync(query));

    [HttpGet("sharding")]
    [Permission(PermissionCodes.DomainEvent.List)]
    public async Task<ApiResult<DomainEventShardingStatusDto>> GetShardingStatus()
        => ApiResult<DomainEventShardingStatusDto>.Ok(await _domainEventService.GetShardingStatusAsync());
}
