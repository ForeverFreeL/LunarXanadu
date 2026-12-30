// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/PasswordPolicyService.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using LunarXanadu.Core.Common;

namespace LunarXanadu.Application.Services;

/// <summary>
/// PasswordPolicyService：应用服务/处理器（src/backend/LunarXanadu.Application/Services/PasswordPolicyService.cs）
/// </summary>
public class PasswordPolicyService
{
    private readonly PasswordSecurityOptions _options;

    /// <summary>
    /// 构造函数：初始化 PasswordPolicyService 实例及其依赖
    /// </summary>
    public PasswordPolicyService(SecuritySettings settings)
    {
        _options = settings.Password;
    }

    /// <summary>
    /// 校验 Or Throw（PasswordPolicyService.ValidateOrThrow）
    /// </summary>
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
