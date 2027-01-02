// ------------------------------------------------------------
// 文件说明：AuthService.cs 是身份认证应用服务，统一编排本地账号密码登录、验证码校验、
//          登录失败锁定、TOTP 二次验证、Access/Refresh Token 签发与轮换、退出及改密后的令牌撤销、
//          第三方/扫码/LDAP 等外部登录的令牌落地，以及个人资料与菜单树的组装。
// 副作用范围：更新 SysUser/SysRefreshToken、调用在线会话服务、写入登录日志并发布 LoginSucceededEvent。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Application.Common;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Application.Services.Framework.SystemManagement;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Framework.Auth;

/// <summary>
/// 身份认证核心服务。负责账号密码登录全流程（图形验证码校验、失败计数与锁定、TOTP 验证、密码过期判定）、
/// Refresh Token 的一次性轮换与重放防护、退出登录/修改密码后的全量令牌与在线会话撤销，
/// 并为 OAuth、扫码、LDAP 等已确认身份的外部登录统一签发令牌、落登录日志与发布登录成功事件；
/// 同时提供当前用户的资料（角色/权限/水印配置）和租户可见菜单树查询。
/// </summary>
public class AuthService
{
    /// <summary>SqlSugar 数据库访问入口，用于读写 SysUser、SysRefreshToken、SysRole、SysMenu 等认证相关表。</summary>
    private readonly ISqlSugarClient _db;
    /// <summary>密码哈希器，负责在登录/改密时校验明文密码，并在写入新密码时生成哈希。</summary>
    private readonly IPasswordHasher _passwordHasher;
    /// <summary>令牌服务，负责生成 JWT Access Token、生成随机 Refresh Token 及其不可逆哈希。</summary>
    private readonly ITokenService _tokenService;
    /// <summary>权限服务，用于查询用户生效角色、加载权限缓存条目以及判断超级管理员权限来源。</summary>
    private readonly PermissionService _permissionService;
    /// <summary>登录日志服务，记录成功/失败原因、客户端 IP、User-Agent 与 TraceId，供审计和安全排查。</summary>
    private readonly LogService _logService;
    /// <summary>JWT 配置，提供 Refresh Token 有效天数等签发参数。</summary>
    private readonly JwtSettings _jwtSettings;
    /// <summary>图形验证码服务，读取启用开关并完成一次性验证码的生成与核销。</summary>
    private readonly CaptchaService _captchaService;
    /// <summary>安全策略配置，提供登录失败锁定阈值/锁定时长以及密码有效期设置。</summary>
    private readonly SecuritySettings _securitySettings;
    /// <summary>在线会话服务，维护会话状态并在退出/改密时使会话失效。</summary>
    private readonly OnlineSessionService _onlineSessionService;
    /// <summary>事件总线，登录成功后发布 LoginSucceededEvent，供下游模块做审计、统计或通知。</summary>
    private readonly IEventBus _eventBus;
    /// <summary>TOTP 服务，对已开启动态口令的用户校验登录时提交的六位动态验证码。</summary>
    private readonly TotpService _totpService;
    /// <summary>租户菜单范围服务，按租户套餐限制当前租户可访问的菜单及权限集合。</summary>
    private readonly TenantMenuScopeService _tenantMenuScope;
    /// <summary>租户目录：用于校验当前租户状态、查询租户名称并回填登录结果/个人资料中的租户信息。</summary>
    private readonly ITenantDirectory _tenantDirectory;
    /// <summary>账号密码组合全局唯一校验服务：修改密码前确保新密码不与其它租户同名账号重复。</summary>
    private readonly AccountUniquenessService _accountUniqueness;
    /// <summary>密码策略统一服务：修改密码前校验复杂度与密码历史防复用，修改成功后记录历史哈希。</summary>
    private readonly PasswordPolicyService _passwordPolicyService;
    /// <summary>当前登录用户身份：用于识别平台超级管理员，在切换租户后从主库加载其本人账号。</summary>
    private readonly ICurrentUser _currentUser;
    /// <summary>租户品牌配置服务：公开登录页品牌读取与个人资料中水印开关/水印文本来源。</summary>
    private readonly BrandingService _brandingService;

    /// <summary>
    /// 注入认证流程所需的数据库、密码/令牌/权限/日志/会话/验证码/TOTP/品牌配置等服务与安全配置，
    /// 所有依赖由容器以单例或作用域生命周期统一提供，构造函数本身不访问数据库。
    /// </summary>
    public AuthService(
        ISqlSugarClient db,
        IPasswordHasher passwordHasher,
        ITokenService tokenService,
        PermissionService permissionService,
        LogService logService,
        JwtSettings jwtSettings,
        CaptchaService captchaService,
        SecuritySettings securitySettings,
        OnlineSessionService onlineSessionService,
        IEventBus eventBus,
        TotpService totpService,
        TenantMenuScopeService tenantMenuScope,
        ITenantDirectory tenantDirectory,
        AccountUniquenessService accountUniqueness,
        ICurrentUser currentUser,
        BrandingService brandingService,
        PasswordPolicyService passwordPolicyService)
    {
        _passwordPolicyService = passwordPolicyService;
        _eventBus = eventBus;
        _totpService = totpService;
        _tenantMenuScope = tenantMenuScope;
        _tenantDirectory = tenantDirectory;
        _accountUniqueness = accountUniqueness;
        _currentUser = currentUser;
        _brandingService = brandingService;
        _db = db;
        _passwordHasher = passwordHasher;
        _tokenService = tokenService;
        _permissionService = permissionService;
        _logService = logService;
        _jwtSettings = jwtSettings;
        _captchaService = captchaService;
        _securitySettings = securitySettings;
        _onlineSessionService = onlineSessionService;
    }

    /// <summary>
    /// 按系统配置生成登录图形验证码。若验证码开关关闭则返回 Enabled=false 的空结果；
    /// 开启时清理过期条目、生成 4 位随机码并以 Base64 SVG 形式返回 CaptchaId 与图片，有效期取自安全配置。
    /// </summary>
    public async Task<CaptchaResultDto> GetCaptchaAsync()
        => await _captchaService.CreateResultAsync();

    /// <summary>
    /// 获取当前租户品牌配置，供公开登录页与后台布局渲染 Logo、品牌名称与副标题；
    /// 每个租户唯一一条品牌记录，不存在时由 BrandingService 自动创建默认品牌。
    /// </summary>
    public async Task<BrandingDto> GetBrandingAsync() => await _brandingService.GetCurrentAsync();

    /// <summary>
    /// 获取当前生效的密码策略（公开只读），供登录后修改密码弹窗展示复杂度与历史防复用提示。
    /// 返回运行配置中心实时生效的 Security:Password 配置值。
    /// </summary>
    public PasswordPolicyDto GetPasswordPolicy()
    {
        var policy = _securitySettings.Password;
        return new PasswordPolicyDto
        {
            MinLength = Math.Max(1, policy.MinLength),
            RequireUppercase = policy.RequireUppercase,
            RequireLowercase = policy.RequireLowercase,
            RequireDigit = policy.RequireDigit,
            RequireSpecialChar = policy.RequireSpecialChar,
            HistoryCount = Math.Max(0, policy.HistoryCount),
            ForceChangeOnFirstLogin = policy.ForceChangeOnFirstLogin
        };
    }

    /// <summary>
    /// 本地账号密码登录。按顺序执行：账号去空白、图形验证码校验、用户查找、锁定过期重置与锁定拦截、
    /// 密码校验（失败累加计数并在达到阈值时锁定指定分钟数）、账号状态校验、TOTP 动态码校验；
    /// 全部通过后签发 Access/Refresh Token，重置失败计数并记录最后登录时间/IP，写成功登录日志并发布登录成功事件。
    /// 任一环节失败都会写入对应失败原因的登录日志并抛出 BusinessException（423 表示锁定，403 表示禁用，401 表示动态码错误）。
    /// </summary>
    public async Task<LoginResult> LoginAsync(LoginRequest request, string? ip, string? userAgent, string? traceId)
    {
        var account = request.Account.Trim();

        // 验证码启用时必须先通过一次性校验，即使后续账号不存在也消耗掉该验证码，避免被反复探测。
        if (await _captchaService.IsEnabledAsync() && !_captchaService.Validate(request.CaptchaId, request.CaptchaCode))
        {
            await _logService.WriteLoginAsync(account, null, ip, userAgent, false, "验证码错误或已过期", traceId);
            throw new BusinessException("验证码错误或已过期");
        }

        // 登录租户由账号+密码在中间件解析得到并写入 TenantContext；这里再校验租户存在、启用且未过期，
        // 防止已停用/过期/已删除租户的账号在旧令牌或显式租户请求头下继续登录。
        var loginTenantId = TenantContext.CurrentTenantId;
        var tenant = await _tenantDirectory.GetTenantAsync(loginTenantId);
        if (tenant is null || tenant.Status != 1 || (tenant.ExpireTime.HasValue && tenant.ExpireTime.Value <= DateTime.Now))
        {
            await _logService.WriteLoginAsync(account, null, ip, userAgent, false, "账号所属租户不可用", traceId);
            throw new BusinessException("账号所属租户不存在、已停用或已过期", 403);
        }

        var user = await _db.Queryable<SysUser>()
            .Where(x => x.Account == account && !x.IsDeleted)
            .FirstAsync();

        if (user is null)
        {
            await _logService.WriteLoginAsync(account, null, ip, userAgent, false, "账号或密码错误", traceId);
            throw new BusinessException("账号或密码错误");
        }

        // 锁定已到期时仅清理内存中的锁定状态，待本次登录结果确定后再随用户更新一起落库，避免额外的写入。
        if (user.LockoutEndTime.HasValue && user.LockoutEndTime.Value <= DateTime.Now)
        {
            user.LockoutEndTime = null;
            user.FailedLoginCount = 0;
        }

        // 锁定尚未到期直接拒绝，并换算剩余分钟数提示用户，状态码 423 便于前端区分锁定与密码错误。
        if (user.LockoutEndTime.HasValue && user.LockoutEndTime.Value > DateTime.Now)
        {
            var remainingMinutes = Math.Max(1, (int)Math.Ceiling((user.LockoutEndTime.Value - DateTime.Now).TotalMinutes));
            await _logService.WriteLoginAsync(account, user.Name, ip, userAgent, false, "账号已锁定", traceId);
            throw new BusinessException($"账号已锁定，请 {remainingMinutes} 分钟后重试", 423);
        }

        // 密码错误时递增失败次数并立即持久化；达到配置阈值即写入锁定截止时间，防止被持续暴力尝试。
        if (!_passwordHasher.Verify(request.Password, user.PasswordHash))
        {
            user.FailedLoginCount++;
            var maxAttempts = Math.Max(1, _securitySettings.Login.MaxFailedAttempts);
            var message = "账号或密码错误";
            var isLocked = user.FailedLoginCount >= maxAttempts;
            if (isLocked)
            {
                user.LockoutEndTime = DateTime.Now.AddMinutes(Math.Max(1, _securitySettings.Login.LockoutMinutes));
                message = $"密码错误次数过多，账号已锁定 {_securitySettings.Login.LockoutMinutes} 分钟";
            }

            await _db.Updateable(user).ExecuteCommandAsync();
            await _logService.WriteLoginAsync(account, user.Name, ip, userAgent, false, message, traceId);
            throw new BusinessException(message, isLocked ? 423 : 400);
        }

        if (user.Status != 1)
        {
            await _logService.WriteLoginAsync(account, user.Name, ip, userAgent, false, "账号已被禁用", traceId);
            throw new BusinessException("账号已被禁用", 403);
        }

        // TOTP 校验放在密码通过之后，避免未持有正确密码的请求消耗或探测动态码状态。
        if (!await _totpService.VerifyUserCodeAsync(user.Id, request.TotpCode))
        {
            await _logService.WriteLoginAsync(account, user.Name, ip, userAgent, false, "动态验证码错误", traceId);
            throw new BusinessException("动态验证码错误或已过期", 401);
        }

        var result = await IssueTokensAsync(user, ip, userAgent, null);
        result.PasswordExpired = IsPasswordExpired(user);

        // 登录成功后统一清零失败计数与锁定时间，并记录最近一次成功登录的时间与来源 IP。
        user.FailedLoginCount = 0;
        user.LockoutEndTime = null;
        user.LastLoginTime = DateTime.Now;
        user.LastLoginIp = ip;
        await _db.Updateable(user).ExecuteCommandAsync();

        await _logService.WriteLoginAsync(account, user.Name, ip, userAgent, true, "登录成功", traceId);
        await _eventBus.PublishAsync(new LoginSucceededEvent
        {
            UserId = user.Id,
            Account = user.Account,
            Ip = ip,
            LoginTime = DateTime.Now
        });
        return result;
    }

    /// <summary>
    /// 使用 Refresh Token 换取新的令牌对。先按哈希查找未撤销且未过期的令牌，再校验对应用户未被删除/禁用、
    /// 在线会话仍有效；随后以带条件的原子更新把旧令牌标记为已撤销，更新影响行数为 0 时视为并发重放并拒绝，
    /// 确保同一 Refresh Token 只能被消费一次。成功后沿用原 SessionId 签发新令牌。
    /// </summary>
    public async Task<LoginResult> RefreshAsync(RefreshTokenRequest request)
    {
        var rawToken = request.RefreshToken.Trim();
        if (string.IsNullOrWhiteSpace(rawToken))
        {
            throw new BusinessException("refreshToken 不能为空", 401);
        }

        var hash = _tokenService.HashRefreshToken(rawToken);
        var token = await _db.Queryable<SysRefreshToken>()
            .Where(x => x.TokenHash == hash)
            .FirstAsync();

        if (token is null || token.IsRevoked || token.ExpiresAt <= DateTime.Now)
        {
            throw new BusinessException("登录已过期，请重新登录", 401);
        }

        var user = await _db.Queryable<SysUser>()
            .Where(x => x.Id == token.UserId && !x.IsDeleted)
            .FirstAsync();

        // 账号已删除或被禁用时主动撤销该 Refresh Token，避免禁用账号凭旧令牌继续刷新。
        if (user is null || user.Status != 1)
        {
            await RevokeTokenAsync(token);
            throw new BusinessException("账号已被禁用或不存在", 401);
        }

        // 在线会话被踢下线或已撤销时，同步撤销 Refresh Token，保证会话失效与令牌失效一致。
        var session = await _db.Queryable<SysOnlineSession>()
            .Where(x => x.RefreshTokenHash == hash)
            .FirstAsync();
        if (session is null || await _onlineSessionService.IsRevokedAsync(session.SessionId))
        {
            await RevokeTokenAsync(token);
            throw new BusinessException("登录已失效，请重新登录", 401);
        }

        // 条件更新保证并发刷新时只有一个请求能成功，避免 Refresh Token 重放。
        var affected = await _db.Updateable<SysRefreshToken>()
            .SetColumns(x => new SysRefreshToken { IsRevoked = true, RevokedAt = DateTime.Now })
            .Where(x => x.Id == token.Id && !x.IsRevoked)
            .ExecuteCommandAsync();

        if (affected == 0)
        {
            throw new BusinessException("登录已过期，请重新登录", 401);
        }

        return await IssueTokensAsync(user, null, null, session.SessionId);
    }

    /// <summary>
    /// 为已完成 OAuth 第三方身份确认的用户签发登录令牌。校验用户存在且处于启用状态后签发令牌、
    /// 标注密码是否过期，写入“第三方登录成功”登录日志并发布登录成功事件；不校验本地密码与 TOTP。
    /// </summary>
    public async Task<LoginResult> LoginByOAuthAsync(long userId, string? ip, string? userAgent, string? traceId)
    {
        var user = await _db.Queryable<SysUser>().Where(x => x.Id == userId && !x.IsDeleted).FirstAsync();
        if (user is null || user.Status != 1) throw new BusinessException("账号已被禁用或不存在", 401);
        var result = await IssueTokensAsync(user, ip, userAgent, null);
        result.PasswordExpired = IsPasswordExpired(user);
        await _logService.WriteLoginAsync(user.Account, user.Name, ip, userAgent, true, "第三方登录成功", traceId);
        await _eventBus.PublishAsync(new LoginSucceededEvent { UserId = user.Id, Account = user.Account, Ip = ip, LoginTime = DateTime.Now });
        return result;
    }

    /// <summary>
    /// 为已通过扫码确认身份的用户签发登录令牌。校验用户存在且启用后签发 Access/Refresh Token、
    /// 标注密码是否过期，写入“扫码登录成功”登录日志并发布登录成功事件，供 LoginQrService 在状态查询时调用。
    /// </summary>
    public async Task<LoginResult> LoginByScanAsync(long userId, string? ip, string? userAgent, string? traceId)
    {
        var user = await _db.Queryable<SysUser>().Where(x => x.Id == userId && !x.IsDeleted).FirstAsync();
        if (user is null || user.Status != 1) throw new BusinessException("账号已被禁用或不存在", 401);
        var result = await IssueTokensAsync(user, ip, userAgent, null);
        result.PasswordExpired = IsPasswordExpired(user);
        await _logService.WriteLoginAsync(user.Account, user.Name, ip, userAgent, true, "扫码登录成功", traceId);
        await _eventBus.PublishAsync(new LoginSucceededEvent { UserId = user.Id, Account = user.Account, Ip = ip, LoginTime = DateTime.Now });
        return result;
    }

    /// <summary>
    /// 为已通过外部认证源（如 LDAP）验证身份的用户签发登录令牌。校验用户存在且启用后签发令牌、
    /// 标注密码是否过期，使用调用方提供的 successMessage 写入登录日志并发布登录成功事件。
    /// </summary>
    public async Task<LoginResult> LoginByExternalAsync(long userId, string? ip, string? userAgent, string? traceId, string successMessage)
    {
        var user = await _db.Queryable<SysUser>().Where(x => x.Id == userId && !x.IsDeleted).FirstAsync();
        if (user is null || user.Status != 1) throw new BusinessException("账号已被禁用或不存在", 401);
        var result = await IssueTokensAsync(user, ip, userAgent, null);
        result.PasswordExpired = IsPasswordExpired(user);
        await _logService.WriteLoginAsync(user.Account, user.Name, ip, userAgent, true, successMessage, traceId);
        await _eventBus.PublishAsync(new LoginSucceededEvent { UserId = user.Id, Account = user.Account, Ip = ip, LoginTime = DateTime.Now });
        return result;
    }

    /// <summary>
    /// 判断用户密码是否已超过安全策略配置的有效天数（ExpireDays）。有效期小于等于 0 表示永不过期；
    /// 否则以最近改密时间 PasswordChangedTime 为准，缺失时退回账号创建时间，超期返回 true 供前端引导改密。
    /// </summary>
    private bool IsPasswordExpired(SysUser user)
    {
        // 首次登录/管理员重置密码后强制改密：仅当安全策略开启 ForceChangeOnFirstLogin 时生效
        if (_securitySettings.Password.ForceChangeOnFirstLogin && user.MustChangePassword)
        {
            return true;
        }
        var expireDays = _securitySettings.Password.ExpireDays;
        if (expireDays <= 0) return false;
        var changedAt = user.PasswordChangedTime ?? user.CreateTime;
        return changedAt.AddDays(expireDays) < DateTime.Now;
    }

    /// <summary>
    /// 主动退出登录：撤销该用户全部未撤销的 Refresh Token，并批量撤销其所有在线会话（不向前端推送下线通知），
    /// 使后续刷新令牌与访问会话立即失效；当前 Access Token 则依赖其较短有效期自然过期。
    /// </summary>
    public async Task LogoutAsync(long userId, string? sessionId)
    {
        await RevokeAllRefreshTokensAsync(userId);
        await _onlineSessionService.RevokeUserSessionsAsync(userId, "您已退出登录", notify: false);
    }

    /// <summary>
    /// 修改当前用户密码。校验用户存在且启用、原密码正确、新密码必填且不与原密码相同，不做长度与复杂度限制；
    /// 随后写入新的密码哈希与改密时间、清空登录失败计数和锁定状态，并撤销该用户全部 Refresh Token 与在线会话，
    /// 强制所有已登录终端重新登录。
    /// </summary>
    public async Task ChangePasswordAsync(long userId, ChangePasswordRequest request)
    {
        var user = await _db.Queryable<SysUser>()
            .Where(x => x.Id == userId && !x.IsDeleted)
            .FirstAsync();

        if (user is null)
        {
            throw new BusinessException("用户不存在或已删除", 401);
        }

        if (user.Status != 1)
        {
            throw new BusinessException("账号已被禁用", 403);
        }

        if (!_passwordHasher.Verify(request.OldPassword, user.PasswordHash))
        {
            throw new BusinessException("原密码错误");
        }

        if (string.IsNullOrWhiteSpace(request.NewPassword))
        {
            throw new BusinessException("新密码不能为空");
        }
        if (_passwordHasher.Verify(request.NewPassword, user.PasswordHash))
        {
            throw new BusinessException("新密码不能与原密码相同");
        }
        // 按安全策略校验新密码复杂度与历史防复用（当前密码或最近 HistoryCount 次历史密码均不可复用）
        _passwordPolicyService.ValidatePassword(request.NewPassword);
        await _passwordPolicyService.EnsureNotReusedAsync(user.Id, user.PasswordHash, request.NewPassword);

        // 账号可跨租户重复，但“账号+密码”组合必须全租户唯一，改密前需排除自身后校验其他租户同名账号。
        await _accountUniqueness.EnsureUniqueAsync(user.Account, request.NewPassword, user.TenantId, user.Id);

        var newPasswordHash = _passwordHasher.Hash(request.NewPassword);
        user.PasswordHash = newPasswordHash;
        user.PasswordChangedTime = DateTime.Now;
        // 修改成功后清除首次登录/管理员重置密码产生的强制改密标记
        user.MustChangePassword = false;
        user.FailedLoginCount = 0;
        user.LockoutEndTime = null;
        user.UpdateBy = user.Account;
        user.UpdateTime = DateTime.Now;
        await _db.ExecuteInTransactionAsync(async () =>
        {
            await _db.Updateable(user).ExecuteCommandAsync();
            await _passwordPolicyService.RecordHistoryAsync(user.Id, newPasswordHash, user.Account);
        });

        // 修改密码后撤销全部刷新令牌与在线会话，要求重新登录。
        await RevokeAllRefreshTokensAsync(userId);
        await _onlineSessionService.RevokeUserSessionsAsync(userId, "密码已修改，请重新登录", notify: false);
    }

    /// <summary>
    /// 加载当前登录用户实体：普通用户从当前请求租户上下文对应的数据库按用户 Id + 全局租户过滤查询；
    /// 平台超级管理员（JWT super=true）切换租户后，其账号仍保存在主库（默认/共享库）中，因此显式通过
    /// ITenantDirectory 创建默认主库客户端并 ClearFilter 按 Id 查找超管账号，避免目标租户数据库或租户过滤导致“用户不存在”。
    /// 返回的 MainClient 仅在超级管理员分支非空，调用方必须在 finally 中释放。
    /// </summary>
    private async Task<(SysUser? User, ISqlSugarClient? MainClient)> LoadCurrentUserAsync(long userId)
    {
        if (!_currentUser.IsSuperAdmin)
        {
            var normalUser = await _db.Queryable<SysUser>()
                .Where(x => x.Id == userId && !x.IsDeleted)
                .FirstAsync();
            return (normalUser, null);
        }

        var mainClient = await _tenantDirectory.CreateClientAsync(1);
        var superUser = await mainClient.Queryable<SysUser>()
            .ClearFilter()
            .Where(x => x.Id == userId && x.IsSuperAdmin && !x.IsDeleted)
            .FirstAsync();
        if (superUser is null)
        {
            mainClient.Dispose();
            return (null, null);
        }
        return (superUser, mainClient);
    }

    /// <summary>
    /// 获取当前登录用户的个人资料与前端初始化所需上下文：基础信息、所属组织名称、生效角色列表、
    /// 权限码集合（超级管理员取全部启用菜单的权限码，普通用户取权限缓存条目中的权限）以及水印开关与文案配置。
    /// 超级管理员切换租户后仍从主库读取本人账号、所属机构与角色，保证切换租户后前端刷新用户上下文不报“用户不存在或已删除”；
    /// 菜单/水印等租户视角数据仍从当前租户上下文查询。用户不存在或被禁用时抛出 401 业务异常。
    /// </summary>
    public async Task<UserProfileDto> GetProfileAsync(long userId)
    {
        var (user, mainClient) = await LoadCurrentUserAsync(userId);
        try
        {
            if (user is null)
            {
                throw new BusinessException("用户不存在或已删除", 401);
            }

            if (user.Status != 1)
            {
                throw new BusinessException("账号已被禁用", 401);
            }

            // 超级管理员本人数据位于主库时使用主库客户端并显式限定其所属租户；普通用户使用当前请求客户端。
            var userDb = mainClient ?? _db;
            string? orgName = null;
            if (user.OrgId.HasValue)
            {
                var org = await userDb.Queryable<SysOrg>()
                    .ClearFilter()
                    .Where(x => x.Id == user.OrgId.Value && x.TenantId == user.TenantId && !x.IsDeleted)
                    .FirstAsync();
                orgName = org?.Name;
            }

            List<SysRole> roles;
            if (user.IsSuperAdmin)
            {
                // 超级管理员切换租户后其角色位于本人所属租户（主库），按主库显式租户条件读取，避免误读目标租户同名角色。
                var roleIds = await userDb.Queryable<SysUserRole>()
                    .Where(x => x.UserId == user.Id)
                    .Select(x => x.RoleId)
                    .ToListAsync();
                roles = roleIds.Count == 0
                    ? []
                    : await userDb.Queryable<SysRole>()
                        .ClearFilter()
                        .Where(x => roleIds.Contains(x.Id) && x.TenantId == user.TenantId && !x.IsDeleted)
                        .OrderBy(x => x.Sort)
                        .OrderBy(x => x.Id)
                        .ToListAsync();
            }
            else
            {
                var activeRoleIds = await _permissionService.GetActiveRoleIdsAsync(user.Id);
                roles = activeRoleIds.Count == 0
                    ? []
                    : await _db.Queryable<SysRole>()
                        .Where(x => activeRoleIds.Contains(x.Id))
                        .OrderBy(x => x.Sort)
                        .OrderBy(x => x.Id)
                        .ToListAsync();
            }

            string[] permissionArray;
            // 超级管理员直接汇总全部启用菜单的权限码（去空白、忽略大小写去重），不依赖角色授权缓存。
            if (user.IsSuperAdmin)
            {
                var allPermissions = await _db.Queryable<SysMenu>()
                    .Where(x => !x.IsDeleted && x.Status == 1 && x.PermissionCode != null && x.PermissionCode != "")
                    .Select(x => x.PermissionCode!)
                    .ToListAsync();
                permissionArray = allPermissions
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Select(x => x.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray();
            }
            else
            {
                var entry = await _permissionService.GetAuthEntryAsync(user.Id);
                permissionArray = entry.IsValid ? entry.Permissions : [];
            }

            // 水印开关与文本统一来源于当前租户唯一品牌配置，替代原先分散的 system.watermark.* 多条系统配置。
            var branding = await _brandingService.GetCurrentAsync();
            var watermarkEnabled = branding.WatermarkEnabled;
            var watermarkText = string.IsNullOrWhiteSpace(branding.WatermarkText) ? branding.BrandName : branding.WatermarkText;
            var tenantInfo = await _tenantDirectory.GetTenantAsync(user.TenantId);

            return new UserProfileDto
            {
                Id = user.Id,
                Account = user.Account,
                Name = user.Name,
                Avatar = user.Avatar,
                Email = user.Email,
                Phone = user.Phone,
                OrgId = user.OrgId,
                OrgName = orgName,
                IsSuperAdmin = user.IsSuperAdmin,
                Roles = roles.Select(r => new RoleSimpleDto { Id = r.Id, Code = r.Code, Name = r.Name }).ToList(),
                Permissions = permissionArray.ToList(),
                WatermarkEnabled = watermarkEnabled,
                WatermarkText = string.IsNullOrWhiteSpace(watermarkText) ? "LunarXanadu" : watermarkText,
                TenantId = user.TenantId,
                TenantName = tenantInfo?.Name ?? string.Empty
            };
        }
        finally
        {
            mainClient?.Dispose();
        }
    }

    /// <summary>
    /// 获取当前用户可见的导航菜单树。超级管理员不参与菜单权限与租户套餐限制，切换租户后从主库读取超管本人账号，
    /// 直接返回当前目标租户数据库中的全部启用且可见的非按钮菜单；
    /// 普通用户按“生效角色 -> 角色菜单 -> 租户套餐允许菜单”逐级求交集，再过滤启用/可见/非按钮菜单；
    /// 最终结果按 Sort、Id 排序后构建树形结构返回。
    /// </summary>
    public async Task<List<MenuDto>> GetMenusAsync(long userId)
    {
        var (user, mainClient) = await LoadCurrentUserAsync(userId);
        try
        {
            if (user is null || user.Status != 1)
            {
                throw new BusinessException("用户不存在或已被禁用", 401);
            }

            List<SysMenu> menus;
            if (user.IsSuperAdmin)
            {
                // 超级管理员不参与菜单权限授权与租户套餐限制，直接加载目标租户数据库全部启用且可见的非按钮菜单。
                menus = await _db.Queryable<SysMenu>()
                    .Where(x => !x.IsDeleted && x.Status == 1 && x.Visible && x.Type != 3)
                    .OrderBy(x => x.Sort)
                    .OrderBy(x => x.Id)
                    .ToListAsync();
            }
            else
            {
                var activeRoleIds = await _permissionService.GetActiveRoleIdsAsync(user.Id);
                if (activeRoleIds.Count == 0)
                {
                    return [];
                }

                var menuIds = await _db.Queryable<SysRoleMenu>()
                    .Where(x => activeRoleIds.Contains(x.RoleId))
                    .Select(x => x.MenuId)
                    .Distinct()
                    .ToListAsync();

                if (menuIds.Count == 0)
                {
                    return [];
                }

                // 普通用户菜单先与租户套餐允许的菜单取交集，避免套餐外菜单通过角色授权泄露。
                var allowedMenuIds = await _tenantMenuScope.GetAllowedMenuIdsAsync();
                if (allowedMenuIds is not null)
                {
                    menuIds = menuIds.Where(allowedMenuIds.Contains).ToList();
                    if (menuIds.Count == 0) return [];
                }

                menus = await _db.Queryable<SysMenu>()
                    .Where(x => menuIds.Contains(x.Id) && !x.IsDeleted && x.Status == 1 && x.Visible && x.Type != 3)
                    .OrderBy(x => x.Sort)
                    .OrderBy(x => x.Id)
                    .ToListAsync();
            }

            // 仅普通用户在进入此分支前已按租户套餐允许菜单过滤；超级管理员不受租户套餐菜单权限限制。
            return TreeBuilder.BuildMenuTree(menus);
        }
        finally
        {
            mainClient?.Dispose();
        }
    }

    /// <summary>
    /// 签发一套登录令牌并登记服务端状态。新登录时创建新的 SessionId，刷新令牌时复用 existingSessionId；
    /// 生成 JWT Access Token 与随机 Refresh Token，将 Refresh Token 哈希保存到在线会话并持久化到 SysRefreshToken 表，
    /// 返回包含令牌、过期秒数与 Bearer 类型的登录结果。数据库仅保存哈希，明文 Refresh Token 只在响应中返回一次。
    /// </summary>
    private async Task<LoginResult> IssueTokensAsync(SysUser user, string? ip, string? userAgent, string? existingSessionId)
    {
        var now = DateTime.Now;
        var createNewSession = string.IsNullOrWhiteSpace(existingSessionId);
        var sessionId = createNewSession ? Guid.NewGuid().ToString("N") : existingSessionId!;
        var (accessToken, expiresInSeconds) = _tokenService.CreateAccessToken(user, sessionId);
        var refreshToken = _tokenService.CreateRefreshToken();
        var refreshTokenHash = _tokenService.HashRefreshToken(refreshToken);
        var refreshExpiresAt = now.AddDays(_jwtSettings.RefreshTokenDays);

        await _onlineSessionService.SaveIssuedSessionAsync(
            user,
            sessionId,
            refreshTokenHash,
            createNewSession,
            ip,
            userAgent,
            now,
            refreshExpiresAt);

        await _db.Insertable(new SysRefreshToken
        {
            UserId = user.Id,
            TokenHash = refreshTokenHash,
            ExpiresAt = refreshExpiresAt,
            IsRevoked = false,
            CreatedAt = now
        }).ExecuteCommandAsync();

        // 登录结果回填租户编号与名称，前端据此保存当前租户上下文（独立库刷新令牌需携带 X-Tenant-Id）。
        var tenant = await _tenantDirectory.GetTenantAsync(user.TenantId);
        return new LoginResult
        {
            AccessToken = accessToken,
            RefreshToken = refreshToken,
            ExpiresIn = expiresInSeconds,
            TokenType = "Bearer",
            TenantId = user.TenantId,
            TenantName = tenant?.Name ?? string.Empty
        };
    }

    /// <summary>
    /// 将单条 Refresh Token 记录标记为已撤销并写入撤销时间，用于刷新流程中发现账号禁用或会话失效时立即作废当前令牌。
    /// </summary>
    private async Task RevokeTokenAsync(SysRefreshToken token)
    {
        await _db.Updateable<SysRefreshToken>()
            .SetColumns(x => new SysRefreshToken { IsRevoked = true, RevokedAt = DateTime.Now })
            .Where(x => x.Id == token.Id)
            .ExecuteCommandAsync();
    }

    /// <summary>
    /// 批量撤销指定用户所有尚未撤销的 Refresh Token 并写入撤销时间，仅更新未撤销记录以避免覆盖既有撤销时间。
    /// </summary>
    private async Task RevokeAllRefreshTokensAsync(long userId)
    {
        await _db.Updateable<SysRefreshToken>()
            .SetColumns(x => new SysRefreshToken { IsRevoked = true, RevokedAt = DateTime.Now })
            .Where(x => x.UserId == userId && !x.IsRevoked)
            .ExecuteCommandAsync();
    }
}
