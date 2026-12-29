using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyAdmin.Api.Common;
using MyAdmin.Application.Services;
using MyAdmin.Core.Abstractions;
using MyAdmin.Core.Common;
using MyAdmin.Core.Dtos;

namespace MyAdmin.Api.Controllers;

[ApiController]
[Route("api/auth")]
[Authorize]
public class AuthController : ControllerBase
{
    private readonly AuthService _authService;
    private readonly ICurrentUser _currentUser;

    public AuthController(AuthService authService, ICurrentUser currentUser)
    {
        _authService = authService;
        _currentUser = currentUser;
    }

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<ApiResult<LoginResult>> Login([FromBody] LoginRequest request)
    {
        var result = await _authService.LoginAsync(
            request,
            HttpContext.GetClientIp(),
            Request.Headers.UserAgent.ToString(),
            HttpContext.TraceIdentifier);
        return ApiResult<LoginResult>.Ok(result, "登录成功");
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    public async Task<ApiResult<LoginResult>> Refresh([FromBody] RefreshTokenRequest request)
        => ApiResult<LoginResult>.Ok(await _authService.RefreshAsync(request), "刷新成功");

    [HttpPost("logout")]
    public async Task<ApiResult<object?>> Logout()
    {
        await _authService.LogoutAsync(_currentUser.RequireUserId());
        return ApiResult.Ok(null, "退出成功");
    }

    [HttpGet("profile")]
    public async Task<ApiResult<UserProfileDto>> Profile()
        => ApiResult<UserProfileDto>.Ok(await _authService.GetProfileAsync(_currentUser.RequireUserId()));

    [HttpGet("menus")]
    public async Task<ApiResult<List<MenuDto>>> Menus()
        => ApiResult<List<MenuDto>>.Ok(await _authService.GetMenusAsync(_currentUser.RequireUserId()));
}
