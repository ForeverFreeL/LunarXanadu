using System.ComponentModel.DataAnnotations;

namespace LunarXanadu.Core.Dtos;

public class LoginRequest
{
    [Required(ErrorMessage = "账号不能为空")]
    [StringLength(64, ErrorMessage = "账号长度不能超过 64")]
    public string Account { get; set; } = string.Empty;

    [Required(ErrorMessage = "密码不能为空")]
    [StringLength(128, ErrorMessage = "密码长度不能超过 128")]
    public string Password { get; set; } = string.Empty;

    public string? CaptchaId { get; set; }
    public string? CaptchaCode { get; set; }
    public string? TotpCode { get; set; }
}

public class CaptchaResultDto
{
    public bool Enabled { get; set; }
    public string? CaptchaId { get; set; }
    public string? Image { get; set; }
}

public class ChangePasswordRequest
{
    [Required(ErrorMessage = "原密码不能为空")]
    public string OldPassword { get; set; } = string.Empty;

    [Required(ErrorMessage = "新密码不能为空")]
    [StringLength(64, MinimumLength = 8, ErrorMessage = "密码长度需为 8-64 位")]
    public string NewPassword { get; set; } = string.Empty;
}

public class RefreshTokenRequest
{
    [Required(ErrorMessage = "refreshToken 不能为空")]
    public string RefreshToken { get; set; } = string.Empty;
}

public class LoginResult
{
    public string AccessToken { get; set; } = string.Empty;
    public string RefreshToken { get; set; } = string.Empty;
    public int ExpiresIn { get; set; }
    public string TokenType { get; set; } = "Bearer";
    public bool PasswordExpired { get; set; }
}

public class QrLoginCreateDto
{
    public string Ticket { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public int ExpireInSeconds { get; set; }
}

public class QrLoginStatusDto
{
    public string Status { get; set; } = "pending";
    public LoginResult? Tokens { get; set; }
}

public class RoleSimpleDto
{
    public long Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
}

public class UserProfileDto
{
    public long Id { get; set; }
    public string Account { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Avatar { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public long? OrgId { get; set; }
    public string? OrgName { get; set; }
    public bool IsSuperAdmin { get; set; }
    public List<RoleSimpleDto> Roles { get; set; } = [];
    public List<string> Permissions { get; set; } = [];
    public bool WatermarkEnabled { get; set; }
    public string? WatermarkText { get; set; }
}
