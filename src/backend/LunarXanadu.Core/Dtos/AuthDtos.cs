// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Dtos/AuthDtos.cs（核心领域模型、DTO、通用配置与抽象接口）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.ComponentModel.DataAnnotations;

namespace LunarXanadu.Core.Dtos;

/// <summary>
/// LoginRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/AuthDtos.cs）
/// </summary>
public class LoginRequest
{
    /// <summary>
    /// Account 属性：账号
    /// </summary>
    [Required(ErrorMessage = "账号不能为空")]
    [StringLength(64, ErrorMessage = "账号长度不能超过 64")]
    public string Account { get; set; } = string.Empty;

    /// <summary>
    /// Password 属性：密码
    /// </summary>
    [Required(ErrorMessage = "密码不能为空")]
    [StringLength(128, ErrorMessage = "密码长度不能超过 128")]
    public string Password { get; set; } = string.Empty;

    /// <summary>
    /// CaptchaId 属性：验证码编号
    /// </summary>
    public string? CaptchaId { get; set; }
    /// <summary>
    /// CaptchaCode 属性：验证码编码
    /// </summary>
    public string? CaptchaCode { get; set; }
    /// <summary>
    /// TotpCode 属性：Totp 编码
    /// </summary>
    public string? TotpCode { get; set; }
}

/// <summary>
/// CaptchaResultDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/AuthDtos.cs）
/// </summary>
public class CaptchaResultDto
{
    /// <summary>
    /// Enabled 属性：已启用
    /// </summary>
    public bool Enabled { get; set; }
    /// <summary>
    /// CaptchaId 属性：验证码编号
    /// </summary>
    public string? CaptchaId { get; set; }
    /// <summary>
    /// Image 属性：图片
    /// </summary>
    public string? Image { get; set; }
}

/// <summary>
/// ChangePasswordRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/AuthDtos.cs）
/// </summary>
public class ChangePasswordRequest
{
    /// <summary>
    /// OldPassword 属性：Old 密码
    /// </summary>
    [Required(ErrorMessage = "原密码不能为空")]
    public string OldPassword { get; set; } = string.Empty;

    /// <summary>
    /// NewPassword 属性：New 密码
    /// </summary>
    [Required(ErrorMessage = "新密码不能为空")]
    [StringLength(64, MinimumLength = 8, ErrorMessage = "密码长度需为 8-64 位")]
    public string NewPassword { get; set; } = string.Empty;
}

/// <summary>
/// RefreshTokenRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/AuthDtos.cs）
/// </summary>
public class RefreshTokenRequest
{
    /// <summary>
    /// RefreshToken 属性：刷新令牌
    /// </summary>
    [Required(ErrorMessage = "refreshToken 不能为空")]
    public string RefreshToken { get; set; } = string.Empty;
}

/// <summary>
/// LoginResult：数据传输对象（src/backend/LunarXanadu.Core/Dtos/AuthDtos.cs）
/// </summary>
public class LoginResult
{
    /// <summary>
    /// AccessToken 属性：Access 令牌
    /// </summary>
    public string AccessToken { get; set; } = string.Empty;
    /// <summary>
    /// RefreshToken 属性：刷新令牌
    /// </summary>
    public string RefreshToken { get; set; } = string.Empty;
    /// <summary>
    /// ExpiresIn 属性：Expires 内
    /// </summary>
    public int ExpiresIn { get; set; }
    /// <summary>
    /// TokenType 属性：令牌类型
    /// </summary>
    public string TokenType { get; set; } = "Bearer";
    /// <summary>
    /// PasswordExpired 属性：密码 Expired
    /// </summary>
    public bool PasswordExpired { get; set; }
}

/// <summary>
/// QrLoginCreateDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/AuthDtos.cs）
/// </summary>
public class QrLoginCreateDto
{
    /// <summary>
    /// Ticket 属性：Ticket
    /// </summary>
    public string Ticket { get; set; } = string.Empty;
    /// <summary>
    /// Content 属性：内容
    /// </summary>
    public string Content { get; set; } = string.Empty;
    /// <summary>
    /// ExpireInSeconds 属性：过期内 Seconds
    /// </summary>
    public int ExpireInSeconds { get; set; }
}

/// <summary>
/// QrLoginStatusDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/AuthDtos.cs）
/// </summary>
public class QrLoginStatusDto
{
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public string Status { get; set; } = "pending";
    /// <summary>
    /// Tokens 属性：Tokens
    /// </summary>
    public LoginResult? Tokens { get; set; }
}

/// <summary>
/// RoleSimpleDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/AuthDtos.cs）
/// </summary>
public class RoleSimpleDto
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// Code 属性：编码
    /// </summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    public string Name { get; set; } = string.Empty;
}

/// <summary>
/// UserProfileDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/AuthDtos.cs）
/// </summary>
public class UserProfileDto
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// Account 属性：账号
    /// </summary>
    public string Account { get; set; } = string.Empty;
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>
    /// Avatar 属性：头像
    /// </summary>
    public string? Avatar { get; set; }
    /// <summary>
    /// Email 属性：邮件
    /// </summary>
    public string? Email { get; set; }
    /// <summary>
    /// Phone 属性：电话
    /// </summary>
    public string? Phone { get; set; }
    /// <summary>
    /// OrgId 属性：机构编号
    /// </summary>
    public long? OrgId { get; set; }
    /// <summary>
    /// OrgName 属性：机构名称
    /// </summary>
    public string? OrgName { get; set; }
    /// <summary>
    /// IsSuperAdmin 属性：Is Super 管理员
    /// </summary>
    public bool IsSuperAdmin { get; set; }
    /// <summary>
    /// Roles 属性：角色
    /// </summary>
    public List<RoleSimpleDto> Roles { get; set; } = [];
    /// <summary>
    /// Permissions 属性：权限
    /// </summary>
    public List<string> Permissions { get; set; } = [];
    /// <summary>
    /// WatermarkEnabled 属性：Watermark 已启用
    /// </summary>
    public bool WatermarkEnabled { get; set; }
    /// <summary>
    /// WatermarkText 属性：WatermarkText
    /// </summary>
    public string? WatermarkText { get; set; }
}
