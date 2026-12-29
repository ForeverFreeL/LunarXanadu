namespace LunarXanadu.Core.Common;

public class SecuritySettings
{
    public PasswordSecurityOptions Password { get; set; } = new();
    public LoginSecurityOptions Login { get; set; } = new();
    public RateLimitSecurityOptions RateLimit { get; set; } = new();
}

public class PasswordSecurityOptions
{
    public int MinLength { get; set; } = 8;
    public int MaxLength { get; set; } = 64;
    public bool RequireUppercase { get; set; } = true;
    public bool RequireLowercase { get; set; } = true;
    public bool RequireDigit { get; set; } = true;
    public bool RequireSpecialCharacter { get; set; } = true;
}

public class LoginSecurityOptions
{
    public int MaxFailedAttempts { get; set; } = 5;
    public int LockoutMinutes { get; set; } = 15;
    public int CaptchaExpireSeconds { get; set; } = 300;
}

public class RateLimitSecurityOptions
{
    public int LoginPermitLimit { get; set; } = 20;
    public int WindowSeconds { get; set; } = 60;
}
