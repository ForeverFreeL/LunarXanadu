using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using LunarXanadu.Api.Common;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

[ApiController]
[Route("api/auth")]
[Authorize]
public class AuthController : ControllerBase
{
    private readonly AuthService _authService;
    private readonly ICurrentUser _currentUser;
    private readonly TotpService _totpService;
    private readonly OAuthService _oauthService;
    private readonly WechatService _wechatService;
    private readonly LoginQrService _qrLoginService;
    private readonly LdapService _ldapService;

    public AuthController(AuthService authService, ICurrentUser currentUser, TotpService totpService, OAuthService oauthService, WechatService wechatService, LoginQrService qrLoginService, LdapService ldapService)
    {
        _authService = authService;
        _currentUser = currentUser;
        _totpService = totpService;
        _oauthService = oauthService;
        _wechatService = wechatService;
        _qrLoginService = qrLoginService;
        _ldapService = ldapService;
    }

    [HttpGet("ldap/config")]
    [AllowAnonymous]
    public ApiResult<LdapConfigDto> LdapConfig() => ApiResult<LdapConfigDto>.Ok(new LdapConfigDto { Enabled = _ldapService.Enabled });

    [HttpPost("ldap/login")]
    [AllowAnonymous]
    [EnableRateLimiting("LoginRateLimit")]
    public async Task<ApiResult<LoginResult>> LdapLogin([FromBody] LdapLoginRequest request)
        => ApiResult<LoginResult>.Ok(await _ldapService.LoginAsync(
            request.Username, request.Password, HttpContext.GetClientIp(), Request.Headers.UserAgent.ToString(), HttpContext.TraceIdentifier), "登录成功");

    [HttpPost("qr")]
    [AllowAnonymous]
    [EnableRateLimiting("LoginRateLimit")]
    public async Task<ApiResult<QrLoginCreateDto>> QrCreate()
        => ApiResult<QrLoginCreateDto>.Ok(await _qrLoginService.CreateAsync());

    [HttpGet("qr/{ticket}/status")]
    [AllowAnonymous]
    public async Task<ApiResult<QrLoginStatusDto>> QrStatus(string ticket)
        => ApiResult<QrLoginStatusDto>.Ok(await _qrLoginService.GetStatusAsync(
            ticket, HttpContext.GetClientIp(), Request.Headers.UserAgent.ToString(), HttpContext.TraceIdentifier));

    [HttpPost("qr/{ticket}/confirm")]
    public async Task<ApiResult<object?>> QrConfirm(string ticket)
    {
        await _qrLoginService.ConfirmAsync(ticket, _currentUser.RequireUserId());
        return ApiResult.Ok(null, "已确认登录");
    }

    [HttpGet("wechat/config")]
    [AllowAnonymous]
    public ApiResult<WeChatConfigDto> WechatConfig()
        => ApiResult<WeChatConfigDto>.Ok(_wechatService.GetConfig());

    [HttpPost("wechat/login")]
    [AllowAnonymous]
    [EnableRateLimiting("LoginRateLimit")]
    public async Task<ApiResult<LoginResult>> WechatLogin([FromBody] WeChatLoginRequest request)
        => ApiResult<LoginResult>.Ok(await _wechatService.LoginAsync(
            request, HttpContext.GetClientIp(), Request.Headers.UserAgent.ToString(), HttpContext.TraceIdentifier), "登录成功");

    [HttpGet("wechat/verify")]
    [AllowAnonymous]
    public IActionResult WechatVerify([FromQuery] string? signature, [FromQuery] string? timestamp, [FromQuery] string? nonce, [FromQuery] string? echostr)
    {
        if (!_wechatService.VerifyServerSignature(signature, timestamp, nonce)) return BadRequest("invalid signature");
        return Content(echostr ?? string.Empty, "text/plain");
    }

    [HttpGet("oauth/providers")]
    [AllowAnonymous]
    public ApiResult<List<OAuthProviderDto>> OAuthProviders()
        => ApiResult<List<OAuthProviderDto>>.Ok(_oauthService.GetProviders());

    [HttpGet("oauth/{provider}/authorize-url")]
    [AllowAnonymous]
    [EnableRateLimiting("LoginRateLimit")]
    public async Task<ApiResult<OAuthUrlDto>> OAuthAuthorizeUrl(string provider)
        => ApiResult<OAuthUrlDto>.Ok(await _oauthService.BuildAuthorizeUrlAsync(provider));

    [HttpGet("oauth/{provider}/callback")]
    [AllowAnonymous]
    [EnableRateLimiting("LoginRateLimit")]
    public async Task<ApiResult<LoginResult>> OAuthCallback(string provider, [FromQuery] string code, [FromQuery] string state)
        => ApiResult<LoginResult>.Ok(await _oauthService.CallbackAsync(
            provider, code, state, HttpContext.GetClientIp(), Request.Headers.UserAgent.ToString(), HttpContext.TraceIdentifier), "登录成功");

    [HttpGet("captcha")]
    [AllowAnonymous]
    [EnableRateLimiting("LoginRateLimit")]
    public async Task<ApiResult<CaptchaResultDto>> Captcha()
        => ApiResult<CaptchaResultDto>.Ok(await _authService.GetCaptchaAsync());

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("LoginRateLimit")]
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
        await _authService.LogoutAsync(_currentUser.RequireUserId(), _currentUser.SessionId);
        return ApiResult.Ok(null, "退出成功");
    }

    [HttpGet("profile")]
    public async Task<ApiResult<UserProfileDto>> Profile()
        => ApiResult<UserProfileDto>.Ok(await _authService.GetProfileAsync(_currentUser.RequireUserId()));

    [HttpGet("menus")]
    public async Task<ApiResult<List<MenuDto>>> Menus()
        => ApiResult<List<MenuDto>>.Ok(await _authService.GetMenusAsync(_currentUser.RequireUserId()));

    [HttpPost("change-password")]
    [OperationLog("认证", "修改密码")]
    public async Task<ApiResult<object?>> ChangePassword([FromBody] ChangePasswordRequest request)
    {
        await _authService.ChangePasswordAsync(_currentUser.RequireUserId(), request);
        return ApiResult.Ok(null, "密码修改成功，请重新登录");
    }

    [HttpPost("totp/setup")]
    public async Task<ApiResult<TotpSetupDto>> TotpSetup()
        => ApiResult<TotpSetupDto>.Ok(await _totpService.SetupAsync(_currentUser.RequireUserId(), _currentUser.Account));

    [HttpPost("totp/enable")]
    public async Task<ApiResult<object?>> TotpEnable([FromBody] TotpCodeRequest request)
    {
        await _totpService.EnableAsync(_currentUser.RequireUserId(), request.Code, _currentUser.Account);
        return ApiResult.Ok(null, "已启用两步验证");
    }

    [HttpPost("totp/disable")]
    public async Task<ApiResult<object?>> TotpDisable([FromBody] TotpCodeRequest request)
    {
        await _totpService.DisableAsync(_currentUser.RequireUserId(), request.Code, _currentUser.Account);
        return ApiResult.Ok(null, "已关闭两步验证");
    }
}
