// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/PiiMasker.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
namespace LunarXanadu.Application.Services;

/// <summary>
/// PiiMasker：类型定义（src/backend/LunarXanadu.Application/Services/PiiMasker.cs）
/// </summary>
public static class PiiMasker
{
    /// <summary>
    /// 脱敏电话（PiiMasker.MaskPhone）
    /// </summary>
    public static string? MaskPhone(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value;
        var text = value.Trim();
        if (text.Length <= 4) return new string('*', text.Length);
        if (text.Length <= 7) return text[..2] + new string('*', text.Length - 4) + text[^2..];
        return text[..3] + new string('*', text.Length - 7) + text[^4..];
    }

    /// <summary>
    /// 脱敏邮件（PiiMasker.MaskEmail）
    /// </summary>
    public static string? MaskEmail(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value;
        var text = value.Trim();
        var at = text.IndexOf('@');
        if (at <= 0) return text.Length <= 1 ? "*" : text[..1] + "***";
        var domain = text[at..];
        return text[..1] + "***" + domain;
    }

    /// <summary>
    /// 脱敏编号 Card（PiiMasker.MaskIdCard）
    /// </summary>
    public static string? MaskIdCard(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value;
        var text = value.Trim();
        if (text.Length <= 8) return text.Length <= 2 ? new string('*', text.Length) : text[..1] + new string('*', text.Length - 2) + text[^1..];
        return text[..4] + new string('*', text.Length - 8) + text[^4..];
    }
}
