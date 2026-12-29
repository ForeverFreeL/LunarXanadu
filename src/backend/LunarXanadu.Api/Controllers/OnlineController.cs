using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

[ApiController]
[Route("api/system/online")]
[Authorize]
public class OnlineController : ControllerBase
{
    private readonly OnlineSessionService _onlineSessionService;
    private readonly ICurrentUser _currentUser;

    public OnlineController(OnlineSessionService onlineSessionService, ICurrentUser currentUser)
    {
        _onlineSessionService = onlineSessionService;
        _currentUser = currentUser;
    }

    [HttpGet]
    [Permission(PermissionCodes.Online.List)]
    public async Task<ApiResult<PageResult<OnlineSessionDto>>> GetPage([FromQuery] OnlineQuery query)
        => ApiResult<PageResult<OnlineSessionDto>>.Ok(await _onlineSessionService.GetPageAsync(query));

    [HttpDelete("{sessionId}")]
    [Permission(PermissionCodes.Online.ForceLogout)]
    [OperationLog("在线用户", "强制下线")]
    public async Task<ApiResult<object?>> ForceLogout(string sessionId)
    {
        await _onlineSessionService.ForceLogoutAsync(sessionId, _currentUser.Account);
        return ApiResult.Ok(null, "强制下线成功");
    }
}
