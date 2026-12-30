namespace LunarXanadu.Application.Services;

public static class PiiMasker
{
    public static string? MaskPhone(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value;
        var text = value.Trim();
        if (text.Length <= 4) return new string('*', text.Length);
        if (text.Length <= 7) return text[..2] + new string('*', text.Length - 4) + text[^2..];
        return text[..3] + new string('*', text.Length - 7) + text[^4..];
    }

    public static string? MaskEmail(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value;
        var text = value.Trim();
        var at = text.IndexOf('@');
        if (at <= 0) return text.Length <= 1 ? "*" : text[..1] + "***";
        var domain = text[at..];
        return text[..1] + "***" + domain;
    }

    public static string? MaskIdCard(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value;
        var text = value.Trim();
        if (text.Length <= 8) return text.Length <= 2 ? new string('*', text.Length) : text[..1] + new string('*', text.Length - 2) + text[^1..];
        return text[..4] + new string('*', text.Length - 8) + text[^4..];
    }
}
