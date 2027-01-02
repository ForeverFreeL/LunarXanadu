// ------------------------------------------------------------
// 文件说明：Core 层认证与登录相关 DTO 集合，供 AuthController（路由 api/auth）、AuthService、
//           CaptchaService、LoginQrService 以及 LDAP、OAuth、微信等外部登录流程使用。
// 内容分组：
//   1. 本地账号登录、图形验证码、令牌刷新、修改密码的请求/响应（LoginRequest、LoginResult、
//      CaptchaResultDto、RefreshTokenRequest、ChangePasswordRequest）；
//   2. 扫码登录票据创建与状态轮询（QrLoginCreateDto、QrLoginStatusDto）；
//   3. 当前登录用户资料、生效角色与权限上下文（UserProfileDto、RoleSimpleDto）。
// ------------------------------------------------------------
using System.ComponentModel.DataAnnotations;

namespace LunarXanadu.Core.Dtos;

/// <summary>
/// 本地账号密码登录请求体，对应 <c>POST api/auth/login</c>（匿名接口、受登录限流保护）。
/// 由 AuthService.LoginAsync 依次执行图形验证码校验（启用时）、账号查找、锁定状态检查、
/// 密码哈希校验、账号启用状态检查与 TOTP 动态码校验；任一步失败会累计失败次数并写入登录日志，
/// 达到阈值会临时锁定账号。
/// </summary>
public class LoginRequest
{
    /// <summary>
    /// 登录账号，必填，不做格式与长度限制；服务端会去除首尾空白后按未删除用户精确匹配 SysUser.Account。
    /// </summary>
    [Required(ErrorMessage = "账号不能为空")]
    public string Account { get; set; } = string.Empty;

    /// <summary>
    /// 明文登录密码，必填，不做长度与复杂度限制；仅用于服务端与用户密码哈希比对，不会落库或写入日志。
    /// 密码连续错误达到 Security:Login:MaxFailedAttempts 次后账号将被锁定 LockoutMinutes 分钟。
    /// </summary>
    [Required(ErrorMessage = "密码不能为空")]
    public string Password { get; set; } = string.Empty;

    /// <summary>
    /// 图形验证码编号（可选）；仅当系统配置 system.login.captcha.enabled 为 true 时必填，
    /// 取值为 GET api/auth/captcha 返回的 CaptchaId。验证码一次性有效，校验后立即销毁（无论成败）。
    /// </summary>
    public string? CaptchaId { get; set; }
    /// <summary>
    /// 用户输入的图形验证码文本（可选）；开启验证码时与 CaptchaId 配套提交，
    /// 服务端去除首尾空白并忽略大小写比较（4 位大写字母数字，已剔除 I/O/0/1 等易混淆字符）。
    /// </summary>
    public string? CaptchaCode { get; set; }
    /// <summary>
    /// TOTP 两步验证动态码（可选）；仅当该用户已在系统内启用 TOTP 时必填，为 6 位时间动态口令。
    /// 仅在密码校验通过后由 TotpService 校验，缺失或错误返回 401。
    /// </summary>
    public string? TotpCode { get; set; }
}

/// <summary>
/// 获取登录图形验证码的响应，对应 <c>GET api/auth/captcha</c>（匿名接口、受登录限流保护）。
/// 服务端根据系统配置决定是否启用验证码；启用时同时返回本次验证码编号与可直接展示的 SVG 图片数据 URI。
/// </summary>
public class CaptchaResultDto
{
    /// <summary>
    /// 是否启用登录图形验证码：由系统配置 system.login.captcha.enabled 忽略大小写等于 "true" 决定；
    /// 为 false 时验证码功能关闭，CaptchaId 与 Image 均为空，登录请求可不传验证码字段。
    /// </summary>
    public bool Enabled { get; set; }
    /// <summary>
    /// 本次验证码的唯一编号（GUID 的 32 位十六进制无连字符格式）；启用时返回，
    /// 登录时需原样回传 LoginRequest.CaptchaId。服务端在进程内按此编号保存明文与 UTC 过期时间，
    /// 有效期为 Security:Login:CaptchaExpireSeconds（默认 300 秒），校验一次即删除。
    /// </summary>
    public string? CaptchaId { get; set; }
    /// <summary>
    /// 验证码图片，格式为 <c>data:image/svg+xml;base64,</c> 前缀的 Base64 SVG（120x40 像素，
    /// 含随机干扰线、噪点与旋转字符），可直接赋给前端 img 的 src；未启用验证码时为 null。
    /// </summary>
    public string? Image { get; set; }
}

/// <summary>
/// 当前登录用户修改密码请求体，对应 <c>POST api/auth/change-password</c>（需登录）。
/// AuthService 仅校验原密码正确、新旧密码不能相同与必填非空；修改成功后撤销该用户全部
/// 刷新令牌与在线会话，强制所有终端重新登录。
/// </summary>
public class ChangePasswordRequest
{
    /// <summary>
    /// 当前使用的原密码明文，必填；服务端与本账号已保存的密码哈希比对，错误时抛出“原密码错误”业务异常。
    /// </summary>
    [Required(ErrorMessage = "原密码不能为空")]
    public string OldPassword { get; set; } = string.Empty;

    /// <summary>
    /// 新密码明文，必填，不做长度与复杂度限制；不能与当前密码相同。
    /// </summary>
    [Required(ErrorMessage = "新密码不能为空")]
    public string NewPassword { get; set; } = string.Empty;
}

/// <summary>
/// 当前生效的密码策略（公开只读）：供登录后修改密码弹窗展示复杂度与历史防复用提示，
/// 让用户在提交前了解规则，减少因不符合策略导致的失败；不包含任何敏感配置。
/// </summary>
public class PasswordPolicyDto
{
    /// <summary>密码最小长度。</summary>
    public int MinLength { get; set; }
    /// <summary>是否要求包含大写字母。</summary>
    public bool RequireUppercase { get; set; }
    /// <summary>是否要求包含小写字母。</summary>
    public bool RequireLowercase { get; set; }
    /// <summary>是否要求包含数字。</summary>
    public bool RequireDigit { get; set; }
    /// <summary>是否要求包含特殊字符。</summary>
    public bool RequireSpecialChar { get; set; }
    /// <summary>密码历史防重复次数（包含当前密码，0 表示关闭）。</summary>
    public int HistoryCount { get; set; }
    /// <summary>新建用户/重置密码后是否强制首次登录修改密码。</summary>
    public bool ForceChangeOnFirstLogin { get; set; }
}

/// <summary>
/// 刷新登录令牌请求体，对应 <c>POST api/auth/refresh</c>（匿名接口）。
/// 服务端按哈希查找未撤销且未过期的刷新令牌，校验用户启用且对应在线会话未撤销后，
/// 以条件更新原子撤销旧令牌（防止并发重放），再沿用原会话签发新的访问令牌与刷新令牌。
/// </summary>
public class RefreshTokenRequest
{
    /// <summary>
    /// 上次登录或刷新接口返回的明文 RefreshToken，必填；服务端会 Trim 后计算哈希匹配
    /// SysRefreshToken.TokenHash（数据库中只保存不可逆哈希）。旧令牌消费一次即作废。
    /// </summary>
    [Required(ErrorMessage = "refreshToken 不能为空")]
    public string RefreshToken { get; set; } = string.Empty;
}

/// <summary>
/// 登录成功或令牌刷新成功后的统一令牌响应，由本地账号登录、LDAP 登录、OAuth、微信、
/// 扫码登录及令牌刷新接口返回。
/// </summary>
public class LoginResult
{
    /// <summary>
    /// JWT 访问令牌（Access Token），前端在后续请求的 <c>Authorization: Bearer {AccessToken}</c> 头中携带；
    /// 令牌声明包含用户编号与在线会话 SessionId，受访问令牌有效期与在线会话撤销状态约束。
    /// </summary>
    public string AccessToken { get; set; } = string.Empty;
    /// <summary>
    /// 刷新令牌明文（Refresh Token），仅在本响应中返回一次，服务端只保存其哈希；
    /// 用于调用 POST api/auth/refresh 换取下一组令牌，受 JwtSettings.RefreshTokenDays 有效期限制且一次性轮换。
    /// </summary>
    public string RefreshToken { get; set; } = string.Empty;
    /// <summary>
    /// 访问令牌剩余有效期，单位秒；由令牌服务按 AccessTokenMinutes 计算，前端可据此提前触发刷新。
    /// </summary>
    public int ExpiresIn { get; set; }
    /// <summary>
    /// 认证方案类型，固定为 <c>"Bearer"</c>，与 <c>Authorization</c> 请求头格式配套使用。
    /// </summary>
    public string TokenType { get; set; } = "Bearer";
    /// <summary>
    /// 本次登录命中的租户主键编号：后端按账号（及密码）自动解析账号所属租户后回填，
    /// 前端据此保存租户上下文，独立库租户后续刷新令牌时携带 X-Tenant-Id 请求头。
    /// </summary>
    public long TenantId { get; set; }
    /// <summary>
    /// 本次登录命中租户的显示名称，供前端提示当前所在租户；无法查询到时为空字符串。
    /// </summary>
    public string TenantName { get; set; } = string.Empty;
    /// <summary>
    /// 当前用户密码是否已过期：当 Security:Password:ExpireDays 大于 0，且距最近改密时间
    /// PasswordChangedTime（缺失时取创建时间 CreateTime）超过该天数时为 true；仅作前端提示改密依据，不阻止本次登录。
    /// </summary>
    public bool PasswordExpired { get; set; }
}

/// <summary>
/// 创建扫码登录二维码的响应，对应 <c>POST api/auth/qr</c>（匿名接口、受登录限流保护）。
/// 服务端在缓存中生成一次性待确认票据，返回票据、确认页链接与有效秒数。
/// </summary>
public class QrLoginCreateDto
{
    /// <summary>
    /// 一次性登录票据：16 字节密码学随机数转 32 位小写十六进制字符串，缓存键为 <c>qr:login:{Ticket}</c>；
    /// 用于轮询状态 GET api/auth/qr/{ticket}/status 与已登录端确认 POST api/auth/qr/{ticket}/confirm。
    /// </summary>
    public string Ticket { get; set; } = string.Empty;
    /// <summary>
    /// 供手机扫码打开的登录确认页完整 URL，由 QrLoginSettings.ConfirmBaseUrl 追加 <c>ticket</c> 查询参数生成
    /// （基地址已含 ? 时改用 &amp; 拼接，票据经 URL 转义）；前端将其编码为二维码图片。
    /// </summary>
    public string Content { get; set; } = string.Empty;
    /// <summary>
    /// 二维码有效时间，单位秒；取 QrLoginSettings.ExpireSeconds 并钳制在 30-900 秒之间，
    /// 配置缺失或非正数时默认 180 秒。缓存 TTL 会比该值多保留 30 秒以便轮询端识别 expired 状态。
    /// </summary>
    public int ExpireInSeconds { get; set; }
}

/// <summary>
/// 轮询扫码登录状态的响应，对应 <c>GET api/auth/qr/{ticket}/status</c>（匿名接口）。
/// 登录页轮询直到状态变为 confirmed 或 expired。
/// </summary>
public class QrLoginStatusDto
{
    /// <summary>
    /// 二维码当前状态字符串：<c>pending</c>=待扫码/待确认；<c>confirmed</c>=已由登录用户确认，
    /// 此时 Tokens 携带登录令牌；<c>expired</c>=票据不存在或已超过有效期。
    /// </summary>
    public string Status { get; set; } = "pending";
    /// <summary>
    /// 当 Status 为 <c>confirmed</c> 时返回的确认用户登录令牌结果；其他状态为 null。
    /// 确认后的票据会先从缓存删除再签发令牌，确保同一二维码只能兑换一次登录令牌。
    /// </summary>
    public LoginResult? Tokens { get; set; }
}

/// <summary>
/// 用户资料中的精简角色信息，用于前端展示用户所属角色及按角色编码进行界面判断。
/// </summary>
public class RoleSimpleDto
{
    /// <summary>角色主键编号（SysRole.Id）。</summary>
    public long Id { get; set; }
    /// <summary>角色唯一业务编码（如 admin、operator），最长 64 字符；用于权限判断与展示。</summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>角色显示名称，最长 64 字符；用于界面展示。</summary>
    public string Name { get; set; } = string.Empty;
}

/// <summary>
/// 当前登录用户的个人资料与权限上下文响应，对应 <c>GET api/auth/profile</c>（需登录）。
/// 供前端初始化用户信息、动态菜单/按钮权限、水印配置，以及个人中心资料展示。
/// </summary>
public class UserProfileDto
{
    /// <summary>用户主键编号（SysUser.Id）。</summary>
    public long Id { get; set; }
    /// <summary>登录账号（唯一，最长 64 字符）。</summary>
    public string Account { get; set; } = string.Empty;
    /// <summary>用户显示姓名/昵称，最长 64 字符。</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>头像图片地址（相对或绝对 URL），未设置时为 null。</summary>
    public string? Avatar { get; set; }
    /// <summary>绑定邮箱地址，未设置时为 null；接口按当前用户本人返回，敏感输出场景由脱敏配置决定是否掩码。</summary>
    public string? Email { get; set; }
    /// <summary>绑定手机号，未设置时为 null；接口按当前用户本人返回，敏感输出场景由脱敏配置决定是否掩码。</summary>
    public string? Phone { get; set; }
    /// <summary>所属机构编号（SysOrg.Id），未归属任何机构时为 null。</summary>
    public long? OrgId { get; set; }
    /// <summary>所属机构名称；服务端按 OrgId 查询未删除机构后回填，机构不存在或未归属时为 null。</summary>
    public string? OrgName { get; set; }
    /// <summary>
    /// 是否为超级管理员（SysUser.IsSuperAdmin）；为 true 时权限集合直接汇总全部启用且未删除菜单的权限码，
    /// 不完全依赖角色授权缓存。
    /// </summary>
    public bool IsSuperAdmin { get; set; }
    /// <summary>
    /// 当前生效的启用角色列表（按角色 Sort、Id 升序）；停用或已删除角色不会返回，无生效角色时为空列表。
    /// </summary>
    public List<RoleSimpleDto> Roles { get; set; } = [];
    /// <summary>
    /// 用户拥有的权限码集合（如 <c>system:user:list</c>）；超级管理员取全部启用菜单去重权限码，
    /// 普通用户取权限缓存中并受租户套餐菜单范围约束后的有效权限，无权限时为空列表。
    /// </summary>
    public List<string> Permissions { get; set; } = [];
    /// <summary>
    /// 是否开启全局页面水印，来源于当前租户唯一品牌配置（sys_tenant_brand.watermark_enabled）；
    /// 未配置品牌或水印关闭时为 false。
    /// </summary>
    public bool WatermarkEnabled { get; set; }
    /// <summary>当前登录账号所属租户主键编号，供前端显示租户上下文与判断租户字段展示。</summary>
    public long TenantId { get; set; }
    /// <summary>当前登录账号所属租户显示名称，由主库租户目录按 TenantId 查询回填，查询不到时为空字符串。</summary>
    public string TenantName { get; set; } = string.Empty;
    /// <summary>
    /// 页面水印展示文字，来源于当前租户唯一品牌配置（sys_tenant_brand.watermark_text）；
    /// 配置为空或纯空白时服务端回退品牌名称，品牌名称再为空时回退默认产品名 <c>LunarXanadu</c>。
    /// </summary>
    public string? WatermarkText { get; set; }
}
