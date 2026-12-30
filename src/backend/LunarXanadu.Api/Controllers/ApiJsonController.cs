using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Api.Controllers;

[ApiController]
[Route("api/apijson")]
[Authorize]
public class ApiJsonController : ControllerBase
{
    private readonly ApiJsonService _service;

    public ApiJsonController(ApiJsonService service) => _service = service;

    [HttpPost]
    public async Task<ApiResult<object?>> Query([FromBody] JsonElement request)
        => ApiResult<object?>.Ok(await _service.ExecuteAsync(request));
}
