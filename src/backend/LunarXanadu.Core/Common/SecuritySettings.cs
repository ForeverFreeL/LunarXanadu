// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Common/SecuritySettings.cs（核心领域模型、DTO、通用配置与抽象接口）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
namespace LunarXanadu.Core.Common;

/// <summary>
/// SecuritySettings：配置项/扩展定义（src/backend/LunarXanadu.Core/Common/SecuritySettings.cs）
/// </summary>
public class SecuritySettings
{
    /// <summary>
    /// Password 属性：密码
    /// </summary>
    public PasswordSecurityOptions Password { get; set; } = new();
    /// <summary>
    /// Login 属性：登录
    /// </summary>
    public LoginSecurityOptions Login { get; set; } = new();
    /// <summary>
    /// RateLimit 属性：RateLimit
    /// </summary>
    public RateLimitSecurityOptions RateLimit { get; set; } = new();
    /// <summary>
    /// Masking 属性：Masking
    /// </summary>
    public MaskingSecurityOptions Masking { get; set; } = new();
}

/// <summary>
/// MaskingSecurityOptions：配置项/扩展定义（src/backend/LunarXanadu.Core/Common/SecuritySettings.cs）
/// </summary>
public class MaskingSecurityOptions
{
    /// <summary>
    /// Enabled 属性：已启用
    /// </summary>
    public bool Enabled { get; set; } = true;
}

/// <summary>
/// PasswordSecurityOptions：配置项/扩展定义（src/backend/LunarXanadu.Core/Common/SecuritySettings.cs）
/// </summary>
public class PasswordSecurityOptions
{
    /// <summary>
    /// MinLength 属性：最小值 Length
    /// </summary>
    public int MinLength { get; set; } = 8;
    /// <summary>
    /// MaxLength 属性：最大值 Length
    /// </summary>
    public int MaxLength { get; set; } = 64;
    /// <summary>
    /// RequireUppercase 属性：RequireUppercase
    /// </summary>
    public bool RequireUppercase { get; set; } = true;
    /// <summary>
    /// RequireLowercase 属性：RequireLowercase
    /// </summary>
    public bool RequireLowercase { get; set; } = true;
    /// <summary>
    /// RequireDigit 属性：RequireDigit
    /// </summary>
    public bool RequireDigit { get; set; } = true;
    /// <summary>
    /// RequireSpecialCharacter 属性：RequireSpecialCharacter
    /// </summary>
    public bool RequireSpecialCharacter { get; set; } = true;

    /// <summary>密码过期天数，0 表示永不过期。</summary>
    public int ExpireDays { get; set; }
}

/// <summary>
/// LoginSecurityOptions：配置项/扩展定义（src/backend/LunarXanadu.Core/Common/SecuritySettings.cs）
/// </summary>
public class LoginSecurityOptions
{
    /// <summary>
    /// MaxFailedAttempts 属性：最大值失败 Attempts
    /// </summary>
    public int MaxFailedAttempts { get; set; } = 5;
    /// <summary>
    /// LockoutMinutes 属性：LockoutMinutes
    /// </summary>
    public int LockoutMinutes { get; set; } = 15;
    /// <summary>
    /// CaptchaExpireSeconds 属性：验证码过期 Seconds
    /// </summary>
    public int CaptchaExpireSeconds { get; set; } = 300;
}

/// <summary>
/// RateLimitSecurityOptions：配置项/扩展定义（src/backend/LunarXanadu.Core/Common/SecuritySettings.cs）
/// </summary>
public class RateLimitSecurityOptions
{
    /// <summary>
    /// LoginPermitLimit 属性：登录 Permit Limit
    /// </summary>
    public int LoginPermitLimit { get; set; } = 20;
    /// <summary>
    /// WindowSeconds 属性：窗口 Seconds
    /// </summary>
    public int WindowSeconds { get; set; } = 60;
}
