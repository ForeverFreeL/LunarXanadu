// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/Security/PiiMasker.cs
// 主要职责：提供手机号、邮箱、身份证号等个人敏感信息（PII）的静态脱敏规则，
//           供用户列表查询与导出等场景在启用安全脱敏配置（Masking.Enabled）时统一调用。
// ------------------------------------------------------------
namespace LunarXanadu.Application.Services.Framework.Security;

/// <summary>
/// PII 脱敏工具类：以静态纯函数实现手机号、邮箱、身份证号（编号）的掩码文本生成。
/// 所有方法均对空白输入原样返回（null/空串不做改造），对非空输入先 Trim 再按长度分段保留首尾、
/// 中间以星号替换；本类不访问数据库、不修改原始数据，仅生成用于展示或导出的脱敏文本。
/// </summary>
public static class PiiMasker
{
    /// <summary>
    /// 手机号/电话号码脱敏：空白输入原样返回；不超过 4 位时全部替换为星号（避免任何位泄露）；
    /// 5 至 7 位保留前 2 位与后 2 位、中间以星号替换；8 位及以上（如 11 位手机号）保留前 3 位与后 4 位，
    /// 中间以星号替换，典型结果形如 138****5678。
    /// </summary>
    public static string? MaskPhone(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value;
        var text = value.Trim();
        // 过短号码无法同时保留首尾而不暴露主体，因此整串掩码
        if (text.Length <= 4) return new string('*', text.Length);
        // 5-7 位（如座机短号）只保留首尾各 2 位
        if (text.Length <= 7) return text[..2] + new string('*', text.Length - 4) + text[^2..];
        // 8 位及以上按手机号规则保留前 3 后 4
        return text[..3] + new string('*', text.Length - 7) + text[^4..];
    }

    /// <summary>
    /// 邮箱脱敏：空白输入原样返回；不含有效用户名（未找到 @ 或 @ 位于首位）时仅保留首字符并以 *** 遮蔽
    /// （长度不超过 1 时直接返回单个星号）；有效邮箱保留本地部分首字符和完整域名，
    /// 中间以 *** 替换，形如 a***@example.com，既保留域名可读性又隐藏用户名主体。
    /// </summary>
    public static string? MaskEmail(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value;
        var text = value.Trim();
        var at = text.IndexOf('@');
        // 非法或缺失 @ 的文本无法按邮箱拆分，退化为只保留首字符
        if (at <= 0) return text.Length <= 1 ? "*" : text[..1] + "***";
        var domain = text[at..];
        // 使用 @ 及之后（含域名）的完整片段，仅遮蔽 @ 前的本地部分
        return text[..1] + "***" + domain;
    }

    /// <summary>
    /// 身份证号/证件编号脱敏：空白输入原样返回；长度不超过 8 位时，若不超过 2 位则全部掩码，
    /// 否则仅保留首尾各 1 位、中间以星号替换；长度超过 8 位时保留前 4 位与后 4 位，
    /// 中间以星号替换（如 1101**********1234），隐藏出生日期与顺序码等敏感段。
    /// </summary>
    public static string? MaskIdCard(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value;
        var text = value.Trim();
        // 短证件号避免保留过多字符，超过 2 位时仅保留首位与末位
        if (text.Length <= 8) return text.Length <= 2 ? new string('*', text.Length) : text[..1] + new string('*', text.Length - 2) + text[^1..];
        // 标准 15/18 位证件号保留前 4 后 4，中间全部掩码
        return text[..4] + new string('*', text.Length - 8) + text[^4..];
    }
}
