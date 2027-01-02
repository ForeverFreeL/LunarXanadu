// 认证与登录控制器：提供账号密码登录、图形验证码、JWT 刷新、退出、个人资料与菜单、修改密码，以及 LDAP、扫码、微信/OAuth 第三方登录和 TOTP 两步验证等认证接口。
// 控制器负责按接口开放匿名或登录态访问、应用登录限流、采集客户端 IP/User-Agent/TraceId 审计信息，具体认证、令牌签发与安全策略委托给对应服务。
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using LunarXanadu.Api.Common;
using LunarXanadu.Api.Filters;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers.Framework.Auth;

/// <summary>
/// 认证与登录控制器，挂载在 <c>api/auth</c> 路由下，除标注 <c>AllowAnonymous</c> 的登录入口外均要求已登录。
/// 覆盖统一身份认证能力：本地账号登录与图形验证码、令牌刷新、退出登录、当前用户资料与权限菜单、修改密码、TOTP 绑定与启停、
/// LDAP 目录登录、扫码登录（生成、轮询、确认）、微信登录与服务器验签，以及 OAuth 第三方授权与回调。
/// </summary>
[ApiController]
[Route("api/auth")]
[Authorize]
public class AuthController : ControllerBase
{
    // 核心认证服务：处理图形验证码、账号密码校验与失败锁定、登录令牌签发与刷新、退出、个人资料/权限菜单查询和修改密码。
    private readonly AuthService _authService;
    // 当前登录用户上下文：为需要登录的扫码确认、退出、资料、菜单、改密和 TOTP 接口提供用户编号、账号与会话编号。
    private readonly ICurrentUser _currentUser;
    // TOTP 两步验证服务：生成 Base32 密钥与 otpauth 绑定 URI，校验动态码并启用或关闭用户的两步验证。
    private readonly TotpService _totpService;
    // OAuth 第三方登录服务：列出已配置提供方、生成带 state 缓存的授权链接，并在回调中换取令牌和用户信息、绑定本地用户完成登录。
    private readonly OAuthService _oauthService;
    // 微信登录服务：返回微信登录配置，按 Mock/Real 模式换取 openid 并复用第三方登录流程，同时校验微信公众号服务器签名。
    private readonly WechatService _wechatService;
    // 登录二维码服务：在缓存中创建带过期时间的扫码票据、保存确认用户，并在确认后消费票据签发登录令牌。
    private readonly LoginQrService _qrLoginService;
    // LDAP 目录服务：判断 LDAP 登录是否启用，按 BindDn 或 UserDnTemplate 绑定校验目录账号密码，并按配置自动创建本地映射用户后签发令牌。
    private readonly LdapService _ldapService;

    /// <summary>
    /// 注入认证控制器所需的各认证渠道服务与当前用户上下文：AuthService 负责本地登录、令牌、资料与改密等核心能力，
    /// 其余服务分别承载 TOTP、OAuth、微信、扫码与 LDAP 等扩展登录方式，ICurrentUser 提供登录态下的操作主体。
    /// </summary>
    /// <param name="authService">本地账号认证、令牌签发与用户资料/菜单应用服务。</param>
    /// <param name="currentUser">当前登录用户上下文，提供用户编号、账号与会话编号。</param>
    /// <param name="totpService">TOTP 两步验证设置、启停与动态码校验服务。</param>
    /// <param name="oauthService">OAuth 第三方登录授权与回调服务。</param>
    /// <param name="wechatService">微信授权登录与公众号服务器验签服务。</param>
    /// <param name="qrLoginService">扫码登录票据创建、确认与状态查询服务。</param>
    /// <param name="ldapService">LDAP 目录绑定认证与本地用户映射服务。</param>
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

    /// <summary>
    /// 查询 LDAP 登录是否启用：匿名公开接口，只返回 LDAP 集成开关状态，供登录页决定是否展示目录账号登录入口；
    /// 不暴露目录服务器地址、绑定账号或凭据信息。
    /// </summary>
    /// <returns>LDAP 配置开关信息，包含 Enabled 标记。</returns>
    [HttpGet("ldap/config")]
    [AllowAnonymous]
    public ApiResult<LdapConfigDto> LdapConfig() => ApiResult<LdapConfigDto>.Ok(new LdapConfigDto { Enabled = _ldapService.Enabled });

    /// <summary>
    /// 使用 LDAP 目录账号登录：匿名接口并受登录限流保护，接收用户名和密码，由 LdapService 执行目录绑定认证；
    /// 认证通过后匹配本地同账号用户（配置允许时可按目录属性自动创建），再为本地用户签发访问令牌与刷新令牌，
    /// 同时记录客户端 IP、User-Agent 与 TraceId 用于登录审计。
    /// </summary>
    /// <param name="request">LDAP 登录凭据，包含目录用户名和密码。</param>
    /// <returns>登录结果，包含访问令牌、刷新令牌、过期秒数、令牌类型及密码是否过期标记。</returns>
    [HttpPost("ldap/login")]
    [AllowAnonymous]
    [EnableRateLimiting("LoginRateLimit")]
    public async Task<ApiResult<LoginResult>> LdapLogin([FromBody] LdapLoginRequest request)
        => ApiResult<LoginResult>.Ok(await _ldapService.LoginAsync(
            request.Username, request.Password, HttpContext.GetClientIp(), Request.Headers.UserAgent.ToString(), HttpContext.TraceIdentifier), "登录成功");

    /// <summary>
    /// 获取当前租户品牌配置：匿名公开接口，供登录页渲染 Logo、品牌名称与副标题；
    /// 每个租户唯一一条品牌记录，未配置时返回默认品牌（LunarXanadu / 文字标记 L），
    /// 可通过 X-Tenant-Id 请求头指定租户（默认使用平台默认租户）。
    /// </summary>
    /// <returns>当前租户品牌配置，包含品牌名称、副标题、Logo 图片/文字标记与水印配置。</returns>
    [HttpGet("branding")]
    [AllowAnonymous]
    public async Task<ApiResult<BrandingDto>> Branding()
        => ApiResult<BrandingDto>.Ok(await _authService.GetBrandingAsync());

    /// <summary>
    /// 创建登录二维码：匿名接口并受登录限流保护，在缓存中生成带有效期的随机票据，
    /// 返回票据编号、供扫码确认的完整 URL 以及二维码有效秒数。
    /// </summary>
    /// <returns>二维码创建结果，包含 ticket、确认链接内容和过期时间（秒）。</returns>
    [HttpPost("qr")]
    [AllowAnonymous]
    [EnableRateLimiting("LoginRateLimit")]
    public async Task<ApiResult<QrLoginCreateDto>> QrCreate()
        => ApiResult<QrLoginCreateDto>.Ok(await _qrLoginService.CreateAsync());

    /// <summary>
    /// 轮询登录二维码状态：匿名接口根据票据查询缓存，返回 pending（待确认）、expired（已过期）或 confirmed（已确认）；
    /// 首次确认后会消费该票据并为确认用户签发登录令牌，随结果返回访问令牌与刷新令牌，同时提交 IP、User-Agent、TraceId 做登录审计。
    /// </summary>
    /// <param name="ticket">二维码创建接口返回的登录票据。</param>
    /// <returns>二维码状态；状态为 confirmed 时携带登录令牌信息。</returns>
    [HttpGet("qr/{ticket}/status")]
    [AllowAnonymous]
    public async Task<ApiResult<QrLoginStatusDto>> QrStatus(string ticket)
        => ApiResult<QrLoginStatusDto>.Ok(await _qrLoginService.GetStatusAsync(
            ticket, HttpContext.GetClientIp(), Request.Headers.UserAgent.ToString(), HttpContext.TraceIdentifier));

    /// <summary>
    /// 确认扫码登录：要求当前请求已登录，将当前用户编号写入票据对应的缓存状态，表示该用户同意授权该二维码登录；
    /// 票据不存在、已过期或已确认时服务返回业务异常，确认后由登录页轮询状态接口领取令牌。
    /// </summary>
    /// <param name="ticket">扫码获得的登录票据。</param>
    /// <returns>统一成功响应，无返回数据。</returns>
    [HttpPost("qr/{ticket}/confirm")]
    public async Task<ApiResult<object?>> QrConfirm(string ticket)
    {
        await _qrLoginService.ConfirmAsync(ticket, _currentUser.RequireUserId());
        return ApiResult.Ok(null, "已确认登录");
    }

    /// <summary>
    /// 查询微信登录配置概况：匿名公开接口，返回微信登录是否启用、当前运行模式（Mock 或 Real）以及 AppId 与 AppSecret 是否已配置，
    /// 不返回任何密钥明文，供前端判断是否展示微信登录按钮。
    /// </summary>
    /// <returns>微信登录配置状态。</returns>
    [HttpGet("wechat/config")]
    [AllowAnonymous]
    public ApiResult<WeChatConfigDto> WechatConfig()
        => ApiResult<WeChatConfigDto>.Ok(_wechatService.GetConfig());

    /// <summary>
    /// 使用微信授权码登录：匿名接口并受登录限流保护，接收微信授权 code 及可选昵称、头像；
    /// Mock 模式根据 code 派生模拟标识，Real 模式调用微信 jscode2session 换取 openid，再绑定或创建本地第三方用户并签发令牌，
    /// 同时记录 IP、User-Agent、TraceId。
    /// </summary>
    /// <param name="request">微信登录参数，包含授权 code、可选昵称和头像 URL。</param>
    /// <returns>登录结果，包含访问令牌、刷新令牌及过期信息。</returns>
    [HttpPost("wechat/login")]
    [AllowAnonymous]
    [EnableRateLimiting("LoginRateLimit")]
    public async Task<ApiResult<LoginResult>> WechatLogin([FromBody] WeChatLoginRequest request)
        => ApiResult<LoginResult>.Ok(await _wechatService.LoginAsync(
            request, HttpContext.GetClientIp(), Request.Headers.UserAgent.ToString(), HttpContext.TraceIdentifier), "登录成功");

    /// <summary>
    /// 校验微信公众号服务器接入签名：匿名接口，根据微信回调携带的 signature、timestamp、nonce 按排序后的 SHA1 规则验签；
    /// 验签成功时原样返回 echostr 文本供微信服务器确认，验签失败返回 400。
    /// </summary>
    /// <param name="signature">微信服务器签名。</param>
    /// <param name="timestamp">微信服务器时间戳。</param>
    /// <param name="nonce">微信服务器随机数。</param>
    /// <param name="echostr">验签通过后需原样返回的随机字符串。</param>
    /// <returns>验签成功返回纯文本 echostr，失败返回 400 Bad Request。</returns>
    [HttpGet("wechat/verify")]
    [AllowAnonymous]
    public IActionResult WechatVerify([FromQuery] string? signature, [FromQuery] string? timestamp, [FromQuery] string? nonce, [FromQuery] string? echostr)
    {
        if (!_wechatService.VerifyServerSignature(signature, timestamp, nonce)) return BadRequest("invalid signature");
        return Content(echostr ?? string.Empty, "text/plain");
    }

    /// <summary>
    /// 查询已配置的第三方 OAuth 登录提供方列表：匿名公开接口，返回各提供方名称及其是否启用且已配置 ClientId，
    /// 供登录页渲染可用的第三方登录入口。
    /// </summary>
    /// <returns>OAuth 提供方清单，包含名称与启用状态。</returns>
    [HttpGet("oauth/providers")]
    [AllowAnonymous]
    public ApiResult<List<OAuthProviderDto>> OAuthProviders()
        => ApiResult<List<OAuthProviderDto>>.Ok(_oauthService.GetProviders());

    /// <summary>
    /// 生成指定第三方提供方的 OAuth 授权跳转地址：匿名接口并受登录限流保护，校验提供方配置完整后生成带随机 state 的授权 URL，
    /// 并将 state 与提供方映射写入缓存保存 5 分钟，用于回调时校验请求来源。
    /// </summary>
    /// <param name="provider">OAuth 提供方标识，例如 github、gitee 等配置键。</param>
    /// <returns>包含授权 URL 的对象，前端据此跳转到第三方授权页。</returns>
    [HttpGet("oauth/{provider}/authorize-url")]
    [AllowAnonymous]
    [EnableRateLimiting("LoginRateLimit")]
    public async Task<ApiResult<OAuthUrlDto>> OAuthAuthorizeUrl(string provider)
        => ApiResult<OAuthUrlDto>.Ok(await _oauthService.BuildAuthorizeUrlAsync(provider));

    /// <summary>
    /// 处理 OAuth 授权回调：匿名接口并受登录限流保护，校验 state 与缓存中的提供方一致且未过期，使用授权 code 向第三方换取 access_token
    /// 并读取用户标识、昵称、头像；随后按提供方与 openid 绑定或自动创建本地用户，签发系统令牌并记录 IP、User-Agent、TraceId。
    /// </summary>
    /// <param name="provider">OAuth 提供方标识。</param>
    /// <param name="code">第三方回调返回的授权码。</param>
    /// <param name="state">发起授权时生成的防跨站请求伪造状态值。</param>
    /// <returns>登录结果，包含访问令牌、刷新令牌及过期信息。</returns>
    [HttpGet("oauth/{provider}/callback")]
    [AllowAnonymous]
    [EnableRateLimiting("LoginRateLimit")]
    public async Task<ApiResult<LoginResult>> OAuthCallback(string provider, [FromQuery] string code, [FromQuery] string state)
        => ApiResult<LoginResult>.Ok(await _oauthService.CallbackAsync(
            provider, code, state, HttpContext.GetClientIp(), Request.Headers.UserAgent.ToString(), HttpContext.TraceIdentifier), "登录成功");

    /// <summary>
    /// 获取登录图形验证码：匿名接口并受登录限流保护，返回验证码是否启用；启用时同时返回验证码编号与图片内容，
    /// 登录接口会按该编号校验用户输入的验证码。
    /// </summary>
    /// <returns>验证码结果，包含启用状态、验证码编号与图片。</returns>
    [HttpGet("captcha")]
    [AllowAnonymous]
    [EnableRateLimiting("LoginRateLimit")]
    public async Task<ApiResult<CaptchaResultDto>> Captcha()
        => ApiResult<CaptchaResultDto>.Ok(await _authService.GetCaptchaAsync());

    /// <summary>
    /// 使用本地账号密码登录：匿名接口并受登录限流保护，综合校验图形验证码（启用时）、账号是否存在、锁定状态、密码哈希、账号启用状态与 TOTP 动态码；
    /// 失败会累计失败次数并记录登录日志，达到阈值时锁定账号；成功后清零失败计数、更新最后登录时间与 IP，签发访问令牌和刷新令牌并发布登录成功事件。
    /// </summary>
    /// <param name="request">登录凭据，包含账号、密码、可选验证码编号/验证码及 TOTP 动态码。</param>
    /// <returns>登录结果，包含访问令牌、刷新令牌、过期秒数、令牌类型及密码是否过期标记。</returns>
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

    /// <summary>
    /// 刷新登录令牌：匿名接口，使用请求中的 RefreshToken 查找未撤销且未过期的刷新令牌记录，校验用户与在线会话仍有效后，
    /// 以条件更新方式撤销旧刷新令牌（防止并发重放），再为同一会话签发新的访问令牌与刷新令牌。
    /// </summary>
    /// <param name="request">刷新令牌请求，包含当前 refreshToken。</param>
    /// <returns>新的登录令牌结果。</returns>
    [HttpPost("refresh")]
    [AllowAnonymous]
    public async Task<ApiResult<LoginResult>> Refresh([FromBody] RefreshTokenRequest request)
        => ApiResult<LoginResult>.Ok(await _authService.RefreshAsync(request), "刷新成功");

    /// <summary>
    /// 在线心跳：要求已登录，调用时 JWT 校验链会校验会话有效性并节流刷新 LastActiveTime，
    /// 供前端布局每分钟调用一次以维持“当前在线”状态；页面关闭后心跳停止，超过活跃窗口自动判定为离线。
    /// </summary>
    [HttpPost("heartbeat")]
    public ApiResult<object?> Heartbeat() => ApiResult.Ok(null, "ok");

    /// <summary>
    /// 退出当前登录：要求已登录，按当前用户编号撤销其全部刷新令牌，并吊销该用户的所有在线会话（不重复发送下线通知）；
    /// 前端后续请求需重新登录获取令牌。
    /// </summary>
    /// <returns>统一成功响应，无返回数据。</returns>
    [HttpPost("logout")]
    public async Task<ApiResult<object?>> Logout()
    {
        await _authService.LogoutAsync(_currentUser.RequireUserId(), _currentUser.SessionId);
        return ApiResult.Ok(null, "退出成功");
    }

    /// <summary>
    /// 获取当前登录用户的个人资料与权限上下文：返回基础信息、所属机构、启用角色、权限码集合（超级管理员取全部启用菜单权限码）
    /// 以及系统水印开关与文本配置，供前端初始化用户信息与权限控制。
    /// </summary>
    /// <returns>当前用户的个人资料、角色、权限与水印配置。</returns>
    [HttpGet("profile")]
    public async Task<ApiResult<UserProfileDto>> Profile()
        => ApiResult<UserProfileDto>.Ok(await _authService.GetProfileAsync(_currentUser.RequireUserId()));

    /// <summary>
    /// 获取当前登录用户可访问的菜单树：超级管理员读取全部启用、可见的非按钮菜单，普通用户按启用角色关联菜单合并；
    /// 两类用户最终都会应用租户菜单范围限制并组装为树形结构。
    /// </summary>
    /// <returns>当前用户可见的树形菜单列表。</returns>
    [HttpGet("menus")]
    public async Task<ApiResult<List<MenuDto>>> Menus()
        => ApiResult<List<MenuDto>>.Ok(await _authService.GetMenusAsync(_currentUser.RequireUserId()));

    /// <summary>
    /// 修改当前登录用户密码：校验原密码、新密码必填且不能与原密码相同，不做长度与复杂度限制；更新密码哈希与修改时间后，
    /// 撤销该用户全部刷新令牌和在线会话，要求使用新密码重新登录。需要已登录并记录“认证/修改密码”操作日志。
    /// </summary>
    /// <param name="request">改密参数，包含原密码和新密码。</param>
    /// <returns>统一成功响应，提示密码修改成功并需重新登录。</returns>
    [HttpPost("change-password")]
    [OperationLog("认证", "修改密码")]
    public async Task<ApiResult<object?>> ChangePassword([FromBody] ChangePasswordRequest request)
    {
        await _authService.ChangePasswordAsync(_currentUser.RequireUserId(), request);
        return ApiResult.Ok(null, "密码修改成功，请重新登录");
    }

    /// <summary>
    /// 获取当前生效的密码策略（匿名只读）：返回最小长度、大小写字母/数字/特殊字符要求、历史防复用次数与首次登录强制改密开关，
    /// 供修改密码弹窗展示规则提示；不返回任何密文或敏感配置。
    /// </summary>
    /// <returns>当前密码策略 DTO。</returns>
    [HttpGet("password-policy")]
    [AllowAnonymous]
    public ApiResult<PasswordPolicyDto> PasswordPolicy()
        => ApiResult<PasswordPolicyDto>.Ok(_authService.GetPasswordPolicy());

    /// <summary>
    /// 初始化或重新生成 TOTP 两步验证绑定信息：要求已登录，若已启用则拒绝；服务生成 20 字节随机 Base32 密钥并保存为未启用状态，
    /// 返回密钥与 otpauth 协议 URI 供认证器扫码或手动录入，后续需调用启用接口完成验证。
    /// </summary>
    /// <returns>TOTP 绑定信息，包含 Base32 密钥和 otpauth URI。</returns>
    /// <summary>
    /// 查询当前登录用户的两步验证启用状态，供前端个人菜单展示“启用”或“关闭”操作入口。
    /// </summary>
    /// <returns>包含 enabled 布尔值的状态对象。</returns>
    [HttpGet("totp/status")]
    public async Task<ApiResult<TotpStatusDto>> TotpStatus()
        => ApiResult<TotpStatusDto>.Ok(await _totpService.GetStatusAsync(_currentUser.RequireUserId()));

    [HttpPost("totp/setup")]
    public async Task<ApiResult<TotpSetupDto>> TotpSetup()
        => ApiResult<TotpSetupDto>.Ok(await _totpService.SetupAsync(_currentUser.RequireUserId(), _currentUser.Account));

    /// <summary>
    /// 启用 TOTP 两步验证：要求已登录，读取当前用户待绑定的 TOTP 密钥并校验请求中的 6 位动态码，
    /// 验证通过后将绑定记录标记为已启用，之后账号登录必须提供有效动态码，同时记录操作人账号。
    /// </summary>
    /// <param name="request">包含 6 位 TOTP 动态验证码的请求。</param>
    /// <returns>统一成功响应，无返回数据。</returns>
    [HttpPost("totp/enable")]
    public async Task<ApiResult<object?>> TotpEnable([FromBody] TotpCodeRequest request)
    {
        await _totpService.EnableAsync(_currentUser.RequireUserId(), request.Code, _currentUser.Account);
        return ApiResult.Ok(null, "已启用两步验证");
    }

    /// <summary>
    /// 关闭 TOTP 两步验证：要求已登录且当前已启用两步验证，校验请求中的 6 位动态码后关闭启用状态并记录操作人账号；
    /// 关闭后账号登录不再强制校验动态码。
    /// </summary>
    /// <param name="request">包含 6 位 TOTP 动态验证码的请求。</param>
    /// <returns>统一成功响应，无返回数据。</returns>
    [HttpPost("totp/disable")]
    public async Task<ApiResult<object?>> TotpDisable([FromBody] TotpCodeRequest request)
    {
        await _totpService.DisableAsync(_currentUser.RequireUserId(), request.Code, _currentUser.Account);
        return ApiResult.Ok(null, "已关闭两步验证");
    }
}
