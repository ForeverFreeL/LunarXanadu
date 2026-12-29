using LunarXanadu.Core.Common;

namespace LunarXanadu.Application.Services;

public class PasswordPolicyService
{
    private readonly PasswordSecurityOptions _options;

    public PasswordPolicyService(SecuritySettings settings)
    {
        _options = settings.Password;
    }

    public void ValidateOrThrow(string password)
    {
        if (string.IsNullOrEmpty(password))
        {
            throw new BusinessException("密码不能为空");
        }

        if (password.Length < _options.MinLength || password.Length > _options.MaxLength)
        {
            throw new BusinessException($"密码长度需为 {_options.MinLength}-{_options.MaxLength} 位");
        }

        if (password.Any(char.IsWhiteSpace))
        {
            throw new BusinessException("密码不能包含空白字符");
        }

        if (_options.RequireUppercase && !password.Any(char.IsUpper))
        {
            throw new BusinessException("密码必须包含大写字母");
        }

        if (_options.RequireLowercase && !password.Any(char.IsLower))
        {
            throw new BusinessException("密码必须包含小写字母");
        }

        if (_options.RequireDigit && !password.Any(char.IsDigit))
        {
            throw new BusinessException("密码必须包含数字");
        }

        if (_options.RequireSpecialCharacter && !password.Any(c => !char.IsLetterOrDigit(c) && !char.IsWhiteSpace(c)))
        {
            throw new BusinessException("密码必须包含特殊字符");
        }
    }
}
