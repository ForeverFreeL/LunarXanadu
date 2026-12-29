using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Api.Controllers;

[ApiController]
[Route("api/monitor/elasticsearch")]
[Authorize]
public class ElasticsearchController : ControllerBase
{
    private readonly ElasticsearchService _elasticsearch;

    public ElasticsearchController(ElasticsearchService elasticsearch)
    {
        _elasticsearch = elasticsearch;
    }

    [HttpGet("status")]
    [Permission(PermissionCodes.DomainEvent.List)]
    public ApiResult<object?> Status()
        => ApiResult<object?>.Ok(new { enabled = _elasticsearch.Enabled });

    [HttpGet("search")]
    [Permission(PermissionCodes.DomainEvent.List)]
    public async Task<ApiResult<object?>> Search([FromQuery] string? q, [FromQuery] int size = 20)
    {
        var body = await _elasticsearch.SearchAsync(q, size);
        return ApiResult<object?>.Ok(new { raw = body });
    }
}
