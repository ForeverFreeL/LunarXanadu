// ------------------------------------------------------------
// 文件说明：PasswordPolicyService.cs 实现可配置的密码复杂度策略校验：长度区间、禁止空白字符，
//          以及按安全配置开关要求的大写字母、小写字母、数字与特殊字符。
// 使用方：AuthService.ChangePasswordAsync 等修改或设置密码的流程，校验不通过时抛出 BusinessException 中止操作。
// ------------------------------------------------------------
using LunarXanadu.Core.Common;

namespace LunarXanadu.Application.Services.Framework.Auth;

/// <summary>
/// 可配置密码安全策略校验器。读取 SecuritySettings.Password 选项，对明文密码依次检查非空、
/// 最小/最大长度、是否包含空白字符，并按开关校验至少包含一个大写字母、小写字母、数字和特殊字符；
/// 任一条不满足即抛出带明确提示的 BusinessException。本服务只做校验，不负责哈希、存储或历史密码比对。
/// </summary>
public class PasswordPolicyService
{
    /// <summary>来自安全配置的密码策略选项：长度上下限及各类字符要求开关。</summary>
    private readonly PasswordSecurityOptions _options;

    /// <summary>
    /// 从全局安全配置中提取密码策略部分并缓存为只读选项；构造时不校验任何密码。
    /// </summary>
    public PasswordPolicyService(SecuritySettings settings)
    {
        _options = settings.Password;
    }

    /// <summary>
    /// 按配置的复杂度规则校验明文密码，校验失败抛出 BusinessException 且不产生任何副作用。
    /// 规则顺序为：非空 -&gt; 长度在 MinLength 与 MaxLength 之间 -&gt; 不允许空白字符 -&gt;
    /// RequireUppercase 开启时须含大写字母 -&gt; RequireLowercase 开启时须含小写字母 -&gt;
    /// RequireDigit 开启时须含数字 -&gt; RequireSpecialCharacter 开启时须含非字母数字且非空白的特殊字符。
    /// </summary>
    public void ValidateOrThrow(string password)
    {
        if (string.IsNullOrEmpty(password))
        {
            throw new BusinessException("密码不能为空");
        }

        // 长度同时受最小值和最大值约束，避免过短易猜测或过长超出存储/哈希预期。
        if (password.Length < _options.MinLength || password.Length > _options.MaxLength)
        {
            throw new BusinessException($"密码长度需为 {_options.MinLength}-{_options.MaxLength} 位");
        }

        // 禁止任何空白字符（含空格、制表符、换行等），避免首尾空白造成输入混淆及策略绕过。
        if (password.Any(char.IsWhiteSpace))
        {
            throw new BusinessException("密码不能包含空白字符");
        }

        // 以下字符类别要求均由配置开关控制，未开启时不作限制。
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

        // 特殊字符定义为既不是字母也不是数字且非空白的字符（如 !@#$%_ 等）。
        if (_options.RequireSpecialCharacter && !password.Any(c => !char.IsLetterOrDigit(c) && !char.IsWhiteSpace(c)))
        {
            throw new BusinessException("密码必须包含特殊字符");
        }
    }
}
