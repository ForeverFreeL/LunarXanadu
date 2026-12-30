// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/Monitor/TaskHandlerSupport.cs
// 主要职责：提供配置化任务处理器运行所需的公共支撑能力：读取任务安全开关配置、
//           解析 {{secret.xxx}} 密钥占位符、递归脱敏任务参数摘要、JSON 读取辅助方法、
//           以及 HTTP 请求的内网地址访问校验。
// 使用范围：http-request、sql、workflow、plugin 等处理器与 JobService 执行日志共用。
// ------------------------------------------------------------
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Framework.Monitor;

/// <summary>
/// 任务安全开关配置服务：从 sys_config 按配置键读取布尔开关，缺省时返回各开关的默认值。
/// 当前支持“是否允许 SQL 写操作”“是否允许 SQL DDL”“是否允许访问内网 HTTP 地址”三个开关，
/// 配置管理员可在系统配置页面修改，修改后下一次任务执行即时生效。
/// </summary>
public class JobSecuritySettingsService
{
    /// <summary>允许 SQL 写操作（INSERT/UPDATE/DELETE/REPLACE）的配置键，缺省为 true（内部系统默认开放）。</summary>
    public const string SqlWriteKey = "job.security.allow-sql-write";
    /// <summary>允许 SQL DDL（CREATE/ALTER/DROP）的配置键，缺省为 true。</summary>
    public const string SqlDdlKey = "job.security.allow-sql-ddl";
    /// <summary>允许 HTTP 请求访问回环/内网地址的配置键，缺省为 true，便于调用本系统或内网服务。</summary>
    public const string PrivateNetworkKey = "job.security.allow-private-network";
    /// <summary>允许本地命令任务（shell-command）执行外部进程与脚本的配置键，缺省为 true。</summary>
    public const string ShellCommandKey = "job.security.allow-shell-command";

    /// <summary>SqlSugar 数据库客户端，用于读取 sys_config 配置表。</summary>
    private readonly ISqlSugarClient _db;

    /// <summary>
    /// 注入数据库客户端；构造阶段不访问数据库，开关在每次任务执行时按需读取，确保配置修改即时生效。
    /// </summary>
    public JobSecuritySettingsService(ISqlSugarClient db)
    {
        _db = db;
    }

    /// <summary>判断系统是否允许 SQL 写操作，配置缺失或非法时按默认 true 处理。</summary>
    public Task<bool> IsSqlWriteAllowedAsync() => GetBoolAsync(SqlWriteKey, true);

    /// <summary>判断系统是否允许 SQL DDL 操作，配置缺失或非法时按默认 true 处理。</summary>
    public Task<bool> IsSqlDdlAllowedAsync() => GetBoolAsync(SqlDdlKey, true);

    /// <summary>判断 HTTP 任务是否允许访问回环与内网地址，配置缺失或非法时按默认 true 处理。</summary>
    public Task<bool> IsPrivateNetworkAllowedAsync() => GetBoolAsync(PrivateNetworkKey, true);

    /// <summary>判断本地命令任务是否允许执行外部进程与脚本，配置缺失或非法时按默认 true 处理。</summary>
    public Task<bool> IsShellCommandAllowedAsync() => GetBoolAsync(ShellCommandKey, true);

    /// <summary>
    /// 读取指定布尔配置键：查询未删除的 sys_config 记录并把 "true"/"1" 视为真，"false"/"0" 视为假，
    /// 其他值或配置不存在时回退默认值，保证配置异常不会阻断任务执行。
    /// </summary>
    private async Task<bool> GetBoolAsync(string key, bool defaultValue)
    {
        var value = await _db.Queryable<SysConfig>()
            .Where(x => x.ConfigKey == key && !x.IsDeleted)
            .Select(x => x.ConfigValue)
            .FirstAsync();
        if (string.IsNullOrWhiteSpace(value))
        {
            return defaultValue;
        }

        var normalized = value.Trim();
        if (string.Equals(normalized, "true", StringComparison.OrdinalIgnoreCase) || normalized == "1")
        {
            return true;
        }

        if (string.Equals(normalized, "false", StringComparison.OrdinalIgnoreCase) || normalized == "0")
        {
            return false;
        }

        return defaultValue;
    }
}

/// <summary>
/// 任务密钥解析服务：把任务参数中的 {{secret.键名}} 占位符解析为真实密钥，避免在定时任务参数与页面中明文保存凭据。
/// 密钥来源优先读取 sys_config 中配置键为 job.secret.{键名} 的记录，其次读取环境变量 LUNARXANADU_JOB_SECRET_{大写键名}；
/// 键名仅允许字母、数字、下划线、短横线与点号，缺失时抛出业务异常提示配置密钥。
/// </summary>
public class TaskSecretService
{
    /// <summary>密钥占位符正则：匹配 {{secret.xxx}}，允许花括号内两侧存在空白。</summary>
    private static readonly Regex PlaceholderRegex = new(@"\{\{\s*secret\.([A-Za-z0-9_.-]+)\s*\}\}", RegexOptions.Compiled);
    /// <summary>密钥键名合法性正则：只允许字母数字、下划线、短横线与点号，防止注入异常配置键。</summary>
    private static readonly Regex KeyRegex = new(@"^[A-Za-z0-9_.-]+$", RegexOptions.Compiled);

    /// <summary>SqlSugar 数据库客户端，用于读取 sys_config 中保存的密钥配置。</summary>
    private readonly ISqlSugarClient _db;

    /// <summary>注入数据库客户端；构造阶段不读取任何密钥。</summary>
    public TaskSecretService(ISqlSugarClient db)
    {
        _db = db;
    }

    /// <summary>
    /// 替换文本中的全部 {{secret.xxx}} 占位符：依次解析每个占位符对应的密钥并替换为真实值；
    /// 若文本中不含占位符则原样返回。解析到一个缺失密钥时抛出业务异常，避免把占位符原样发给外部接口。
    /// </summary>
    public async Task<string> ResolveAsync(string text)
    {
        if (string.IsNullOrEmpty(text) || !PlaceholderRegex.IsMatch(text))
        {
            return text;
        }

        // 同一文本可能包含多个不同密钥，逐个解析并缓存本次调用内的解析结果，避免重复查询数据库。
        var resolved = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match match in PlaceholderRegex.Matches(text))
        {
            var key = match.Groups[1].Value;
            if (!resolved.ContainsKey(key))
            {
                resolved[key] = await ResolveKeyAsync(key);
            }
        }

        return PlaceholderRegex.Replace(text, match => resolved[match.Groups[1].Value]);
    }

    /// <summary>
    /// 按密钥键解析具体值：校验键名格式后先查询 sys_config 的 job.secret.{key}，未配置时读取环境变量，
    /// 两者均不存在时抛出业务异常并给出配置方式提示。
    /// </summary>
    private async Task<string> ResolveKeyAsync(string key)
    {
        if (!KeyRegex.IsMatch(key))
        {
            throw new BusinessException($"密钥键名格式不正确：{key}");
        }

        var configKey = $"job.secret.{key}";
        var configured = await _db.Queryable<SysConfig>()
            .Where(x => x.ConfigKey == configKey && !x.IsDeleted)
            .Select(x => x.ConfigValue)
            .FirstAsync();
        if (!string.IsNullOrEmpty(configured))
        {
            return configured;
        }

        // 环境变量名把短横线与点号统一替换为下划线，便于在操作系统环境变量中配置。
        var envName = "LUNARXANADU_JOB_SECRET_" + Regex.Replace(key, @"[^A-Za-z0-9]", "_").ToUpperInvariant();
        var envValue = Environment.GetEnvironmentVariable(envName);
        if (!string.IsNullOrEmpty(envValue))
        {
            return envValue;
        }

        throw new BusinessException($"未找到密钥 {key}，请在系统配置中新增配置键 {configKey} 或设置环境变量 {envName}");
    }
}

/// <summary>
/// 任务参数摘要脱敏工具：把任务 Payload 解析为 JSON 后递归遍历对象与数组，把密码、令牌、授权头等敏感字段
/// 替换为 ***，再截断到指定长度写入执行日志，既便于排查配置又不泄露真实凭据。
/// </summary>
public static class TaskPayloadSanitizer
{
    /// <summary>敏感字段名关键字：字段名（忽略大小写）包含任意一个即视为敏感并替换值。</summary>
    private static readonly string[] SensitiveMarkers =
    {
        "password", "secret", "token", "authorization", "cookie", "apikey", "api_key", "accesskey", "access_key", "credential"
    };

    /// <summary>
    /// 生成脱敏后的参数摘要：合法 JSON 递归脱敏后重新序列化，非法文本按原样截断；
    /// 结果超过 maxLength 时截取前 maxLength 字符，空参数返回 null。
    /// </summary>
    public static string? Summarize(string? payload, int maxLength = 1000)
    {
        if (string.IsNullOrWhiteSpace(payload))
        {
            return null;
        }

        var trimmed = payload.Trim();
        string summary;
        try
        {
            var node = JsonNode.Parse(trimmed);
            if (node is not null)
            {
                SanitizeNode(node);
                summary = node.ToJsonString(new JsonSerializerOptions
                {
                    // 保留中文与常见符号原文，避免摘要出现大量 Unicode 转义影响排查。
                    Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                });
            }
            else
            {
                summary = "null";
            }
        }
        catch (JsonException)
        {
            // 非 JSON 文本（如 noop 的普通字符串参数）直接使用原文并截断。
            summary = trimmed;
        }

        return summary.Length <= maxLength ? summary : summary[..maxLength];
    }

    /// <summary>
    /// 递归脱敏 JSON 节点：对象逐属性检查敏感关键字并替换值，数组逐元素继续处理，
    /// 其他值类型保持原样；直接修改传入的 JsonNode 节点树。
    /// </summary>
    private static void SanitizeNode(JsonNode node)
    {
        if (node is JsonObject obj)
        {
            foreach (var property in obj.ToList())
            {
                if (IsSensitiveKey(property.Key))
                {
                    obj[property.Key] = "***";
                    continue;
                }

                if (property.Value is not null)
                {
                    SanitizeNode(property.Value);
                }
            }
        }
        else if (node is JsonArray array)
        {
            foreach (var item in array)
            {
                if (item is not null)
                {
                    SanitizeNode(item);
                }
            }
        }
    }

    /// <summary>判断字段名是否命中敏感关键字列表（忽略大小写包含匹配）。</summary>
    private static bool IsSensitiveKey(string key)
    {
        var lower = key.ToLowerInvariant();
        return SensitiveMarkers.Any(marker => lower.Contains(marker, StringComparison.Ordinal));
    }
}

/// <summary>
/// 任务参数 JSON 读取辅助方法：统一处理字符串、数字、布尔、对象与字符串键值对的宽松读取，
/// 减少各配置化处理器重复编写 JsonElement 类型判断代码。
/// </summary>
public static class TaskPayloadJson
{
    /// <summary>解析必需的任务参数 JSON 并校验根节点为对象；参数为空或 JSON 非法时抛出业务异常。</summary>
    public static JsonDocument ParseObject(string? payload, string handlerName)
    {
        if (string.IsNullOrWhiteSpace(payload))
        {
            throw new BusinessException($"{handlerName} 缺少参数 JSON");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(payload);
        }
        catch (JsonException ex)
        {
            throw new BusinessException($"{handlerName} 参数不是合法 JSON：{ex.Message}");
        }

        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            document.Dispose();
            throw new BusinessException($"{handlerName} 参数必须是 JSON 对象");
        }

        return document;
    }

    /// <summary>读取指定属性并转换为字符串；属性缺失、为 null 或非字符串时回退默认值。</summary>
    public static string GetString(this JsonElement root, string name, string fallback = "")
    {
        if (!root.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
        {
            return fallback;
        }

        return value.GetString() ?? fallback;
    }

    /// <summary>读取字符串属性并在缺失时返回 null，用于区分“未填写”与“空字符串”。</summary>
    public static string? GetNullableString(this JsonElement root, string name)
        => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>读取整数属性：支持数字类型以及可解析为整数的字符串，非法或越界时回退默认值。</summary>
    public static int GetInt(this JsonElement root, string name, int fallback)
    {
        if (!root.TryGetProperty(name, out var value))
        {
            return fallback;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number))
        {
            return number;
        }

        if (value.ValueKind == JsonValueKind.String && int.TryParse(value.GetString(), out var parsed))
        {
            return parsed;
        }

        return fallback;
    }

    /// <summary>读取布尔属性：支持 true/false 字面量以及字符串 "true"/"false"/"1"/"0"。</summary>
    public static bool GetBool(this JsonElement root, string name, bool fallback)
    {
        if (!root.TryGetProperty(name, out var value))
        {
            return fallback;
        }

        if (value.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            return value.GetBoolean();
        }

        if (value.ValueKind == JsonValueKind.String)
        {
            var text = value.GetString()?.Trim();
            if (string.Equals(text, "true", StringComparison.OrdinalIgnoreCase) || text == "1")
            {
                return true;
            }

            if (string.Equals(text, "false", StringComparison.OrdinalIgnoreCase) || text == "0")
            {
                return false;
            }
        }

        return fallback;
    }

    /// <summary>
    /// 读取字符串键值对对象（如 headers、query、variables）：属性值为字符串、数字、布尔时统一转字符串，
    /// null 转为空字符串，嵌套对象或数组转为紧凑 JSON 文本，非对象属性返回空字典。
    /// </summary>
    public static Dictionary<string, string> GetStringMap(this JsonElement root, string name)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!root.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Object)
        {
            return result;
        }

        foreach (var property in value.EnumerateObject())
        {
            result[property.Name] = property.Value.ValueKind switch
            {
                JsonValueKind.String => property.Value.GetString() ?? string.Empty,
                JsonValueKind.Null or JsonValueKind.Undefined => string.Empty,
                JsonValueKind.Object or JsonValueKind.Array => property.Value.GetRawText(),
                _ => property.Value.GetRawText()
            };
        }

        return result;
    }

    /// <summary>
    /// 把可能为字符串或结构化 JSON 的值统一转换为文本：字符串直接返回内容，
    /// 对象/数组返回紧凑 JSON 原文，null/缺失返回 null；用于 HTTP body、步骤 payload 等宽松入参。
    /// </summary>
    public static string? GetRawOrString(this JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var value) || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return null;
        }

        return value.ValueKind == JsonValueKind.String ? value.GetString() : value.GetRawText();
    }
}

/// <summary>
/// 任务网络访问安全工具：校验 HTTP 目标协议与主机地址，在关闭内网访问开关时拒绝回环、私有、链路本地等地址，
/// 防止任务被配置为访问本机管理端口或云元数据地址；默认开关允许访问内网以满足调用内部接口的常见诉求。
/// </summary>
public static class TaskNetworkGuard
{
    /// <summary>
    /// 校验目标 URI 是否允许访问：仅允许 http/https 协议；当 allowPrivate 为 false 时解析域名与 IP 字面量，
    /// 发现任意私有/回环/链路本地地址立即抛出业务异常；DNS 解析失败时抛出业务异常提示地址不可解析。
    /// </summary>
    public static async Task EnsureAllowedAsync(Uri uri, bool allowPrivate)
    {
        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessException($"仅支持 http/https 协议，当前协议：{uri.Scheme}");
        }

        if (allowPrivate)
        {
            return;
        }

        if (string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessException("已禁止访问 localhost，请开启 job.security.allow-private-network 或改用公网地址");
        }

        IPAddress[] addresses;
        if (IPAddress.TryParse(uri.Host, out var literal))
        {
            addresses = new[] { literal };
        }
        else
        {
            try
            {
                addresses = await Dns.GetHostAddressesAsync(uri.Host);
            }
            catch (SocketException ex)
            {
                throw new BusinessException($"无法解析目标主机 {uri.Host}：{ex.Message}");
            }
        }

        if (addresses.Length == 0 || addresses.Any(IsPrivateAddress))
        {
            throw new BusinessException($"已禁止访问内网或回环地址：{uri.Host}；如确需访问请在系统配置开启 job.security.allow-private-network");
        }
    }

    /// <summary>
    /// 判断 IP 地址是否属于回环、私有、链路本地或未指定地址段：
    /// IPv4 涵盖 127/8、10/8、172.16/12、192.168/16、169.254/16、0/8 与广播地址；
    /// IPv6 涵盖 ::1、fc00::/7 唯一本地地址、fe80::/10 链路本地地址与 :: 未指定地址，IPv4 映射地址先转换再判断。
    /// </summary>
    public static bool IsPrivateAddress(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address) || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any))
        {
            return true;
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = address.GetAddressBytes();
            return b[0] == 0
                || b[0] == 10
                || (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
                || (b[0] == 192 && b[1] == 168)
                || (b[0] == 169 && b[1] == 254)
                || b[0] >= 224;
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            var b = address.GetAddressBytes();
            var uniqueLocal = (b[0] & 0xFE) == 0xFC;
            var linkLocal = b[0] == 0xFE && (b[1] & 0xC0) == 0x80;
            return address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || uniqueLocal || linkLocal;
        }

        return false;
    }
}
