// ------------------------------------------------------------
// 文件说明：审批条件比较器（ApprovalConditionEvaluator.cs）
// 主要职责：统一实现审批边条件与单据发起条件的字段比较逻辑，覆盖 eq/ne/gt/gte/lt/lte/contains/in 运算符，
//           并将数据库行字段值转换为可比对的 JSON 元素，供图流程路由与单据流程服务共同复用。
// ------------------------------------------------------------
using System.Globalization;
using System.Text.Json;

namespace LunarXanadu.Application.Services.Modules.Workflow;

/// <summary>
/// 审批条件比较器：与流程节点条件、单据流程发起条件共用同一套比较口径。
/// 支持数值按十进制比较、布尔忽略大小写比较、contains 字符串包含或数组成员匹配、in 目标数组包含判断。
/// </summary>
internal static class ApprovalConditionEvaluator
{
    /// <summary>
    /// 允许的审批条件运算符白名单：eq/ne 相等与不等，gt/gte/lt/lte 数值比较，contains 文本或数组包含，in 数组成员判断。
    /// </summary>
    public static readonly HashSet<string> Operators = ["eq", "ne", "gt", "gte", "lt", "lte", "contains", "in"];

    /// <summary>
    /// 判断单条条件是否满足：未配置字段视为无条件直接通过；变量中缺少字段或未配置比较值返回 false；
    /// 其他情况按运算符执行比较，未知运算符返回 false，防止错误放行。
    /// </summary>
    /// <param name="field">条件字段名（忽略大小写从变量字典取值）。</param>
    /// <param name="operatorText">比较运算符。</param>
    /// <param name="expected">比较目标值。</param>
    /// <param name="variables">申请变量字典（键忽略大小写）。</param>
    /// <returns>条件满足返回 true，否则 false。</returns>
    public static bool IsSatisfied(string? field, string? operatorText, JsonElement? expected, IReadOnlyDictionary<string, JsonElement> variables)
    {
        if (string.IsNullOrWhiteSpace(field)) return true;
        if (!variables.TryGetValue(field, out var actual)) return false;
        if (expected is null) return false;
        var op = (operatorText ?? "eq").Trim().ToLowerInvariant();
        var target = expected.Value;
        return op switch
        {
            "eq" => CompareEqual(actual, target),
            "ne" => !CompareEqual(actual, target),
            "gt" => CompareDecimal(actual, target, out var a1, out var b1) && a1 > b1,
            "gte" => CompareDecimal(actual, target, out var a2, out var b2) && a2 >= b2,
            "lt" => CompareDecimal(actual, target, out var a3, out var b3) && a3 < b3,
            "lte" => CompareDecimal(actual, target, out var a4, out var b4) && a4 <= b4,
            "contains" => Contains(actual, target),
            "in" => target.ValueKind == JsonValueKind.Array && target.EnumerateArray().Any(item => CompareEqual(actual, item)),
            _ => false
        };
    }

    /// <summary>
    /// 比较两个 JSON 标量是否相等：双方均为数字时按十进制数值比较；任一方为布尔值时忽略大小写比较原文；
    /// 其余情况转为统一文本后区分大小写比较。
    /// </summary>
    public static bool CompareEqual(JsonElement left, JsonElement right)
    {
        if (left.ValueKind == JsonValueKind.Number && right.ValueKind == JsonValueKind.Number)
            return left.GetDecimal() == right.GetDecimal();
        if (left.ValueKind is JsonValueKind.True or JsonValueKind.False || right.ValueKind is JsonValueKind.True or JsonValueKind.False)
            return left.GetRawText().Trim('"').Equals(right.GetRawText().Trim('"'), StringComparison.OrdinalIgnoreCase);
        return ScalarText(left) == ScalarText(right);
    }

    /// <summary>
    /// 将两个 JSON 标量都转换为十进制数，均成功时返回 true 并输出数值，否则返回 false。
    /// </summary>
    public static bool CompareDecimal(JsonElement left, JsonElement right, out decimal a, out decimal b)
    {
        a = 0;
        b = 0;
        return TryDecimal(left, out a) && TryDecimal(right, out b);
    }

    /// <summary>
    /// 尝试将 JSON 元素转换为十进制数：数字直接转换，字符串按不变区域解析，其他类型返回 false。
    /// </summary>
    public static bool TryDecimal(JsonElement element, out decimal value)
    {
        value = 0;
        if (element.ValueKind == JsonValueKind.Number) return element.TryGetDecimal(out value);
        return element.ValueKind == JsonValueKind.String && decimal.TryParse(element.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out value);
    }

    /// <summary>
    /// 将 JSON 标量转为统一文本：字符串取内容，数字取原始文本，布尔输出小写 true/false，其他类型输出原始 JSON。
    /// </summary>
    public static string ScalarText(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.String => element.GetString() ?? string.Empty,
        JsonValueKind.Number => element.GetRawText(),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        JsonValueKind.Null or JsonValueKind.Undefined => string.Empty,
        _ => element.GetRawText()
    };

    /// <summary>
    /// 判断实际值是否包含期望值：字符串按忽略大小写子串判断，数组判断是否存在相等成员，其他类型返回 false。
    /// </summary>
    public static bool Contains(JsonElement actual, JsonElement expected)
    {
        if (actual.ValueKind == JsonValueKind.String)
            return actual.GetString()?.Contains(ScalarText(expected), StringComparison.OrdinalIgnoreCase) == true;
        if (actual.ValueKind == JsonValueKind.Array)
            return actual.EnumerateArray().Any(item => CompareEqual(item, expected));
        return false;
    }

    /// <summary>
    /// 将数据库行字段的 .NET 值（DataTable/DataReader 读取的 object）转换为 JsonElement：
    /// 空值转为 JSON null，布尔/数字/字符串/日期与字节数组按对应 JSON 类型序列化，供条件比较器使用。
    /// </summary>
    public static JsonElement FromObject(object? value)
    {
        if (value is null || value is DBNull) return JsonSerializer.SerializeToElement<object?>(null);
        return value switch
        {
            JsonElement element => element.Clone(),
            bool b => JsonSerializer.SerializeToElement(b),
            byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal
                => JsonSerializer.SerializeToElement(Convert.ToDecimal(value, CultureInfo.InvariantCulture)),
            DateTime dt => JsonSerializer.SerializeToElement(dt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)),
            _ => JsonSerializer.SerializeToElement(Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty)
        };
    }
}
