// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/Monitor/ConfigurableTaskHandlers.cs
// 主要职责：提供配置化通用任务处理器：http-request 发送 HTTP 请求、sql 执行单条 SQL、
//           workflow 按顺序编排多个处理器步骤、plugin 调用已加载插件动作；每个处理器均实现
//           ITaskHandlerSchemaProvider 声明参数字段、风险等级与示例，使管理端无需改代码即可配置任务。
// 安全说明：http 与 sql 处理器会读取系统安全开关并校验高风险权限、参数化绑定、单语句限制与结果截断。
// ------------------------------------------------------------
using System.ComponentModel;
using System.Data;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SqlSugar;
using LunarXanadu.Application.Services.Modules.Plugin;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Application.Services.Framework.Monitor;

/// <summary>
/// HTTP 请求任务处理器（处理器名称 http-request）：根据 JSON 参数配置请求方法、地址、请求头、查询参数、
/// 请求体、超时与期望状态码并发送一次 HTTP 请求，返回状态码与响应体摘要；参数中的 {{secret.键名}} 占位符
/// 会解析为系统配置或环境变量中的密钥；是否允许访问内网地址由系统配置 job.security.allow-private-network 控制。
/// </summary>
public class HttpRequestTaskHandler : ITaskHandler, ITaskHandlerSchemaProvider
{
    /// <summary>HTTP 处理器的字段定义（不可变列表，返回给管理端动态表单使用）。</summary>
    private static readonly IReadOnlyList<TaskHandlerFieldDto> SchemaFields = new List<TaskHandlerFieldDto>
    {
        new()
        {
            Key = "method", Label = "请求方法", Type = "select", Required = true,
            Options = new List<string> { "GET", "POST", "PUT", "PATCH", "DELETE", "HEAD" }, Help = "HTTP 请求方法，默认 GET"
        },
        new() { Key = "url", Label = "请求地址", Type = "string", Required = true, Placeholder = "https://example.com/api/callback" },
        new() { Key = "headers", Label = "请求头", Type = "json", Placeholder = "{\"Authorization\":\"Bearer {{secret.token}}\"}", Help = "JSON 对象；值支持 {{secret.键名}} 密钥占位符" },
        new() { Key = "query", Label = "查询参数", Type = "json", Placeholder = "{\"page\":\"1\"}", Help = "JSON 对象，自动拼接为 URL 查询串" },
        new() { Key = "body", Label = "请求体", Type = "textarea", Placeholder = "{\"source\":\"lunarxanadu\"}", Help = "文本或 JSON 字符串；GET/HEAD 请求不会发送请求体" },
        new() { Key = "contentType", Label = "内容类型", Type = "string", Placeholder = "application/json", Help = "留空时默认 application/json" },
        new() { Key = "timeoutSeconds", Label = "超时（秒）", Type = "number", Placeholder = "15", Help = "1-120 秒，默认 15 秒" },
        new() { Key = "expectStatus", Label = "期望状态码", Type = "string", Placeholder = "200,201 或 200-299", Help = "逗号分隔，支持范围写法；留空表示 2xx 成功" }
    };

    /// <summary>任务安全开关服务：读取是否允许访问内网地址的配置。</summary>
    private readonly JobSecuritySettingsService _settings;
    /// <summary>密钥解析服务：替换参数中的 {{secret.键名}} 占位符。</summary>
    private readonly TaskSecretService _secrets;

    /// <summary>注入安全开关服务与密钥解析服务。</summary>
    public HttpRequestTaskHandler(JobSecuritySettingsService settings, TaskSecretService secrets)
    {
        _settings = settings;
        _secrets = secrets;
    }

    /// <summary>处理器唯一名称：http-request。</summary>
    public string Name => "http-request";
    /// <summary>处理器用途说明。</summary>
    public string Description => "发送 HTTP 请求（支持方法、请求头、查询参数、请求体与密钥占位符 {{secret.key}}）";
    /// <summary>处理器分类：网络。</summary>
    public string Category => "网络";
    /// <summary>风险等级：高，需要 system:job:advanced 权限并在系统安全开关允许范围内执行。</summary>
    public string RiskLevel => "high";
    /// <summary>参数示例 JSON：提供可直接修改使用的 GET 请求模板。</summary>
    public string PayloadExample => "{\"method\":\"GET\",\"url\":\"https://example.com/api\",\"headers\":{},\"query\":{},\"body\":\"\",\"contentType\":\"application/json\",\"timeoutSeconds\":15,\"expectStatus\":\"200\"}";
    /// <summary>动态表单字段定义。</summary>
    public IReadOnlyList<TaskHandlerFieldDto> Fields => SchemaFields;

    /// <summary>
    /// 执行一次 HTTP 请求：解析 JSON 参数并校验方法、地址、期望状态码格式；解析密钥占位符后再次校验目标地址，
    /// 关闭内网开关时拒绝回环/私有/链路本地地址；不自动跟随重定向，响应体最多读取 64KB 并在返回文本中截断到 1500 字符，
    /// 超时、网络异常或状态码不符合期望时抛出业务异常由任务日志记录失败。
    /// </summary>
    public async Task<string?> ExecuteAsync(string? payload, CancellationToken cancellationToken = default)
    {
        using var document = TaskPayloadJson.ParseObject(payload, Name);
        var root = document.RootElement;
        var method = root.GetString("method", "GET").Trim().ToUpperInvariant();
        if (method is not ("GET" or "POST" or "PUT" or "PATCH" or "DELETE" or "HEAD"))
        {
            throw new BusinessException($"http-request 不支持的请求方法：{method}");
        }

        var rawUrl = root.GetString("url").Trim();
        if (string.IsNullOrWhiteSpace(rawUrl))
        {
            throw new BusinessException("http-request 缺少请求地址 url");
        }

        // 先解析地址中的密钥占位符再校验 URI，使 {{secret.xxx}} 可用于域名或路径片段。
        var resolvedRawUrl = await _secrets.ResolveAsync(rawUrl);
        if (!Uri.TryCreate(resolvedRawUrl, UriKind.Absolute, out var uri))
        {
            throw new BusinessException($"http-request 请求地址不合法：{rawUrl}");
        }

        var timeoutSeconds = Math.Clamp(root.GetInt("timeoutSeconds", 15), 1, 120);
        var expectSpec = root.GetString("expectStatus", "").Trim();
        var allowPrivate = await _settings.IsPrivateNetworkAllowedAsync();

        // 拼接查询参数并解析密钥：URL、查询参数与请求头中均允许出现 {{secret.xxx}} 占位符。
        var query = root.GetStringMap("query");
        var builder = new UriBuilder(uri);
        if (query.Count > 0)
        {
            var queryParts = new List<string>();
            var existingQuery = builder.Query.TrimStart('?');
            if (!string.IsNullOrEmpty(existingQuery))
            {
                queryParts.Add(existingQuery);
            }

            foreach (var pair in query)
            {
                queryParts.Add($"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(await _secrets.ResolveAsync(pair.Value))}");
            }

            builder.Query = string.Join("&", queryParts);
        }

        var targetUri = builder.Uri;
        await TaskNetworkGuard.EnsureAllowedAsync(targetUri, allowPrivate);

        var headers = new List<KeyValuePair<string, string>>();
        foreach (var pair in root.GetStringMap("headers"))
        {
            headers.Add(new KeyValuePair<string, string>(
                await _secrets.ResolveAsync(pair.Key),
                await _secrets.ResolveAsync(pair.Value)));
        }

        string? body = null;
        var rawBody = root.GetRawOrString("body");
        if (!string.IsNullOrEmpty(rawBody))
        {
            body = await _secrets.ResolveAsync(rawBody);
        }

        var contentType = root.GetString("contentType", "").Trim();
        if (string.IsNullOrEmpty(contentType))
        {
            contentType = "application/json";
        }

        using var handler = new HttpClientHandler
        {
            // 不自动跟随重定向，避免绕过内网地址校验或跳转到非预期协议。
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
        };
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(timeoutSeconds) };
        using var request = new HttpRequestMessage(new HttpMethod(method), targetUri);
        if (!string.IsNullOrEmpty(body) && method is not ("GET" or "HEAD"))
        {
            try
            {
                var content = new StringContent(body, Encoding.UTF8);
                content.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
                request.Content = content;
            }
            catch (FormatException)
            {
                throw new BusinessException($"http-request 内容类型不合法：{contentType}");
            }
        }

        foreach (var header in headers)
        {
            if (string.IsNullOrWhiteSpace(header.Key))
            {
                continue;
            }

            if (!request.Headers.TryAddWithoutValidation(header.Key, header.Value) && request.Content is not null)
            {
                request.Content.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }
        }

        HttpResponseMessage response;
        try
        {
            response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new BusinessException($"HTTP 请求超时（{timeoutSeconds} 秒）：{targetUri.Host}");
        }
        catch (HttpRequestException ex)
        {
            throw new BusinessException($"HTTP 请求失败：{ex.Message}");
        }

        using (response)
        {
            var responseText = await ReadLimitedTextAsync(response.Content, 64 * 1024, cancellationToken);
            var statusCode = (int)response.StatusCode;
            if (!IsExpectedStatus(statusCode, expectSpec))
            {
                throw new BusinessException($"HTTP 请求返回非预期状态码 {statusCode}：{Truncate(responseText, 300)}");
            }

            var summary = string.IsNullOrWhiteSpace(responseText)
                ? $"HTTP {statusCode}"
                : $"HTTP {statusCode} {Truncate(responseText, 1500)}";
            return summary;
        }
    }

    /// <summary>
    /// 按期望状态码配置判断响应状态是否成功：spec 为空时接受 200-299；否则支持逗号分隔的单个状态码或 “起始-结束” 范围，
    /// 格式非法时抛出业务异常；任意一项匹配即视为成功。
    /// </summary>
    private static bool IsExpectedStatus(int statusCode, string expectSpec)
    {
        if (string.IsNullOrWhiteSpace(expectSpec))
        {
            return statusCode is >= 200 and <= 299;
        }

        foreach (var part in expectSpec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var dashIndex = part.IndexOf('-');
            if (dashIndex > 0)
            {
                if (!int.TryParse(part[..dashIndex], out var min) || !int.TryParse(part[(dashIndex + 1)..], out var max) || min > max)
                {
                    throw new BusinessException($"http-request 期望状态码范围格式不正确：{part}");
                }

                if (statusCode >= min && statusCode <= max)
                {
                    return true;
                }
            }
            else if (int.TryParse(part, out var exact))
            {
                if (statusCode == exact)
                {
                    return true;
                }
            }
            else
            {
                throw new BusinessException($"http-request 期望状态码格式不正确：{part}");
            }
        }

        return false;
    }

    /// <summary>
    /// 限制读取响应体大小：按流分块读取最多 maxBytes 字节后按 UTF-8 转为文本，
    /// 防止超大响应占满内存；读取过程响应取消令牌取消。
    /// </summary>
    private static async Task<string> ReadLimitedTextAsync(HttpContent content, int maxBytes, CancellationToken cancellationToken)
    {
        await using var stream = await content.ReadAsStreamAsync(cancellationToken);
        using var memory = new MemoryStream();
        var buffer = new byte[8192];
        var remaining = maxBytes;
        while (remaining > 0)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(0, Math.Min(buffer.Length, remaining)), cancellationToken);
            if (read <= 0)
            {
                break;
            }

            memory.Write(buffer, 0, read);
            remaining -= read;
        }

        return Encoding.UTF8.GetString(memory.ToArray());
    }

    /// <summary>截断过长文本并附加省略号，用于错误消息与执行结果摘要。</summary>
    private static string Truncate(string value, int maxLength)
        => value.Length <= maxLength ? value : value[..maxLength] + "...";
}

/// <summary>
/// SQL 执行任务处理器（处理器名称 sql）：按 JSON 参数执行单条 SQLite SQL 语句，支持参数化键值绑定、
/// 超时控制与查询结果摘要；默认只读，写语句必须在参数中显式开启 allowWrite，DDL 必须显式开启 allowDdl，
/// 同时受系统配置 job.security.allow-sql-write 与 job.security.allow-sql-ddl 约束；禁止多语句与 ATTACH/DETACH/PRAGMA 等危险语句。
/// </summary>
public class SqlTaskHandler : ITaskHandler, ITaskHandlerSchemaProvider
{
    /// <summary>SQL 处理器的字段定义（不可变列表）。</summary>
    private static readonly IReadOnlyList<TaskHandlerFieldDto> SchemaFields = new List<TaskHandlerFieldDto>
    {
        new() { Key = "sql", Label = "SQL 语句", Type = "textarea", Required = true, Placeholder = "SELECT 1 AS value", Help = "一次只能执行一条语句；使用 @参数名 绑定 parameters 中的参数" },
        new() { Key = "parameters", Label = "SQL 参数", Type = "json", Placeholder = "{\"id\":1}", Help = "JSON 对象，键名对应 SQL 中的 @键名 占位符" },
        new() { Key = "timeoutSeconds", Label = "超时（秒）", Type = "number", Placeholder = "30", Help = "1-120 秒，默认 30 秒" },
        new() { Key = "allowWrite", Label = "允许写操作", Type = "boolean", Help = "开启后才允许 INSERT/UPDATE/DELETE/REPLACE/WITH 语句" },
        new() { Key = "allowDdl", Label = "允许 DDL", Type = "boolean", Help = "开启后才允许 CREATE/DROP/ALTER 语句" }
    };

    /// <summary>SqlSugar 数据库客户端，用于执行 SQL 与读取查询结果。</summary>
    private readonly ISqlSugarClient _db;
    /// <summary>任务安全开关服务，用于读取 SQL 写操作与 DDL 开关。</summary>
    private readonly JobSecuritySettingsService _settings;

    /// <summary>注入数据库客户端与安全开关服务。</summary>
    public SqlTaskHandler(ISqlSugarClient db, JobSecuritySettingsService settings)
    {
        _db = db;
        _settings = settings;
    }

    /// <summary>处理器唯一名称：sql。</summary>
    public string Name => "sql";
    /// <summary>处理器用途说明。</summary>
    public string Description => "执行单条 SQL（参数化绑定，写操作与 DDL 需显式开关）";
    /// <summary>处理器分类：数据库。</summary>
    public string Category => "数据库";
    /// <summary>风险等级：高，需要 system:job:advanced 权限。</summary>
    public string RiskLevel => "high";
    /// <summary>参数示例 JSON：安全的只读查询示例。</summary>
    public string PayloadExample => "{\"sql\":\"SELECT 1 AS value\",\"parameters\":{},\"timeoutSeconds\":30,\"allowWrite\":false,\"allowDdl\":false}";
    /// <summary>动态表单字段定义。</summary>
    public IReadOnlyList<TaskHandlerFieldDto> Fields => SchemaFields;

    /// <summary>
    /// 执行单条 SQL：解析参数并校验语句类型、多语句、系统开关与显式允许标记；把 parameters 对象转换为
    /// SqlSugar 参数化查询参数后执行：只读 SELECT 返回行数与最多 20 行 JSON 摘要，写/DDL 返回影响行数。
    /// 任何权限、语法或执行异常均抛出业务异常并写入任务失败日志。
    /// </summary>
    public async Task<string?> ExecuteAsync(string? payload, CancellationToken cancellationToken = default)
    {
        using var document = TaskPayloadJson.ParseObject(payload, Name);
        var root = document.RootElement;
        var sql = root.GetString("sql").Trim();
        if (string.IsNullOrWhiteSpace(sql))
        {
            throw new BusinessException("sql 任务缺少 sql 语句");
        }

        var timeoutSeconds = Math.Clamp(root.GetInt("timeoutSeconds", 30), 1, 120);
        var allowWrite = root.GetBool("allowWrite", false);
        var allowDdl = root.GetBool("allowDdl", false);

        // SQL 语句分类与多语句检测：先屏蔽字符串与注释内容，避免把字符串中的分号或关键字误判为语句结构。
        var (keyword, multipleStatements) = TaskSqlAnalyzer.Analyze(sql);
        if (multipleStatements)
        {
            throw new BusinessException("sql 任务一次只能执行一条语句");
        }

        var statementKind = TaskSqlAnalyzer.Classify(keyword);
        if (statementKind == SqlStatementKind.Write)
        {
            if (!allowWrite)
            {
                throw new BusinessException("sql 写操作需要在参数中设置 allowWrite=true");
            }

            if (!await _settings.IsSqlWriteAllowedAsync())
            {
                throw new BusinessException("系统配置已禁止 SQL 写操作（job.security.allow-sql-write）");
            }
        }
        else if (statementKind == SqlStatementKind.Ddl)
        {
            if (!allowDdl)
            {
                throw new BusinessException("sql DDL 操作需要在参数中设置 allowDdl=true");
            }

            if (!await _settings.IsSqlDdlAllowedAsync())
            {
                throw new BusinessException("系统配置已禁止 SQL DDL 操作（job.security.allow-sql-ddl）");
            }
        }

        var parameters = BuildParameters(root);
        cancellationToken.ThrowIfCancellationRequested();
        _db.Ado.CommandTimeOut = timeoutSeconds;

        if (statementKind == SqlStatementKind.Read)
        {
            var table = parameters.Count > 0
                ? await _db.Ado.GetDataTableAsync(sql, parameters.ToArray())
                : await _db.Ado.GetDataTableAsync(sql);
            var previewRows = new List<Dictionary<string, object?>>();
            foreach (DataRow row in table.Rows)
            {
                // 仅序列化前 20 行用于摘要展示，避免查询大结果集时占用过多日志与内存。
                if (previewRows.Count >= 20)
                {
                    break;
                }

                var item = new Dictionary<string, object?>();
                foreach (DataColumn column in table.Columns)
                {
                    var value = row[column];
                    item[column.ColumnName] = value is DBNull
                        ? null
                        : value is byte[] bytes
                            ? $"[binary {bytes.Length} bytes]"
                            : value;
                }

                previewRows.Add(item);
            }

            var json = JsonSerializer.Serialize(previewRows, new JsonSerializerOptions
            {
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            });
            return Snippet($"查询成功，返回 {table.Rows.Count} 行：{json}", 1800);
        }

        var affected = parameters.Count > 0
            ? await _db.Ado.ExecuteCommandAsync(sql, parameters.ToArray())
            : await _db.Ado.ExecuteCommandAsync(sql);
        return $"执行成功，影响 {affected} 行";
    }

    /// <summary>
    /// 把 parameters JSON 对象转换为 SqlSugar 参数列表：键名必须符合 SQL 参数命名规则并自动补 @ 前缀；
    /// 支持字符串、数字、布尔与 null 标量值，拒绝对象/数组等复杂值；未提供时返回空列表。
    /// </summary>
    private static List<SugarParameter> BuildParameters(JsonElement root)
    {
        var parameters = new List<SugarParameter>();
        if (!root.TryGetProperty("parameters", out var parametersElement) || parametersElement.ValueKind != JsonValueKind.Object)
        {
            return parameters;
        }

        foreach (var property in parametersElement.EnumerateObject())
        {
            if (!Regex.IsMatch(property.Name, "^[A-Za-z_][A-Za-z0-9_]*$"))
            {
                throw new BusinessException($"SQL 参数名不合法：{property.Name}");
            }

            object value = property.Value.ValueKind switch
            {
                JsonValueKind.String => property.Value.GetString() ?? string.Empty,
                JsonValueKind.Number when property.Value.TryGetInt64(out var longValue) => longValue,
                JsonValueKind.Number => property.Value.GetDouble(),
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                JsonValueKind.Null => DBNull.Value,
                _ => throw new BusinessException($"SQL 参数 {property.Name} 仅支持字符串、数字、布尔或 null")
            };
            parameters.Add(new SugarParameter("@" + property.Name, value));
        }

        return parameters;
    }

    /// <summary>截断过长的 SQL 执行摘要并附加省略号，控制日志结果长度。</summary>
    private static string Snippet(string value, int maxLength)
        => value.Length <= maxLength ? value : value[..maxLength] + "...";
}

/// <summary>SQL 语句分类枚举：只读查询、写操作与 DDL。</summary>
public enum SqlStatementKind
{
    /// <summary>只读查询语句（SELECT），无需写开关。</summary>
    Read,
    /// <summary>写语句（INSERT/UPDATE/DELETE/REPLACE/WITH），需要 allowWrite 且系统允许写操作。</summary>
    Write,
    /// <summary>结构定义语句（CREATE/DROP/ALTER），需要 allowDdl 且系统允许 DDL。</summary>
    Ddl
}

/// <summary>
/// SQL 语句分析工具：屏蔽引号字符串与注释后提取首个关键字、检测多语句并分类语句类型，
/// 防止通过注释、字符串或分号拼接执行多条语句或绕过权限判断。
/// </summary>
public static class TaskSqlAnalyzer
{
    /// <summary>
    /// 分析单条 SQL：逐字符遍历并屏蔽单引号字符串、双引号/反引号/方括号标识符及 -- 与 /* */ 注释内容，
    /// 保留结构字符与分号；按分号拆分后若存在多个非空片段则判定为多语句；返回首片段的首个英文关键字（大写）。
    /// </summary>
    public static (string Keyword, bool MultipleStatements) Analyze(string sql)
    {
        var masked = new StringBuilder(sql.Length);
        var inSingle = false;
        var inDouble = false;
        var inBacktick = false;
        var inBracket = false;
        var inLineComment = false;
        var inBlockComment = false;

        for (var i = 0; i < sql.Length; i++)
        {
            var current = sql[i];
            var next = i + 1 < sql.Length ? sql[i + 1] : '\0';

            if (inLineComment)
            {
                if (current == '\n')
                {
                    inLineComment = false;
                    masked.Append('\n');
                }
                else
                {
                    masked.Append(' ');
                }

                continue;
            }

            if (inBlockComment)
            {
                if (current == '*' && next == '/')
                {
                    inBlockComment = false;
                    masked.Append(' ');
                    masked.Append(' ');
                    i++;
                }
                else
                {
                    masked.Append(' ');
                }

                continue;
            }

            if (inSingle)
            {
                masked.Append(' ');
                if (current == '\'' && next == '\'')
                {
                    // SQLite 使用连续两个单引号表示字符串内的单引号，跳过第二个引号保持字符串状态。
                    masked.Append(' ');
                    i++;
                }
                else if (current == '\'')
                {
                    inSingle = false;
                }

                continue;
            }

            if (inDouble)
            {
                masked.Append(' ');
                if (current == '"')
                {
                    inDouble = false;
                }

                continue;
            }

            if (inBacktick)
            {
                masked.Append(' ');
                if (current == '`')
                {
                    inBacktick = false;
                }

                continue;
            }

            if (inBracket)
            {
                masked.Append(' ');
                if (current == ']')
                {
                    inBracket = false;
                }

                continue;
            }

            // 检测注释起始，注释内容替换为空白避免干扰关键字与分号判断。
            if (current == '-' && next == '-')
            {
                inLineComment = true;
                masked.Append(' ');
                masked.Append(' ');
                i++;
                continue;
            }

            if (current == '/' && next == '*')
            {
                inBlockComment = true;
                masked.Append(' ');
                masked.Append(' ');
                i++;
                continue;
            }

            if (current == '\'')
            {
                inSingle = true;
                masked.Append(' ');
                continue;
            }

            if (current == '"')
            {
                inDouble = true;
                masked.Append(' ');
                continue;
            }

            if (current == '`')
            {
                inBacktick = true;
                masked.Append(' ');
                continue;
            }

            if (current == '[')
            {
                inBracket = true;
                masked.Append(' ');
                continue;
            }

            masked.Append(current);
        }

        var segments = masked.ToString()
            .Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .ToList();
        if (segments.Count == 0)
        {
            throw new BusinessException("sql 任务语句为空");
        }

        var firstSegment = segments[0].TrimStart();
        var match = Regex.Match(firstSegment, "^[A-Za-z]+");
        if (!match.Success)
        {
            throw new BusinessException("无法识别 SQL 语句类型");
        }

        return (match.Value.ToUpperInvariant(), segments.Count > 1);
    }

    /// <summary>
    /// 根据 SQL 首个关键字分类语句：SELECT 归为只读；INSERT/UPDATE/DELETE/REPLACE/WITH 归为写操作
    /// （WITH 保守按写操作处理防止 CTE 绕过写开关）；CREATE/DROP/ALTER 归为 DDL；
    /// 其余语句（PRAGMA/ATTACH/DETACH/VACUUM/事务控制等）直接拒绝以避免绕过安全边界。
    /// </summary>
    public static SqlStatementKind Classify(string keyword) => keyword switch
    {
        "SELECT" => SqlStatementKind.Read,
        "INSERT" or "UPDATE" or "DELETE" or "REPLACE" or "WITH" => SqlStatementKind.Write,
        "CREATE" or "DROP" or "ALTER" => SqlStatementKind.Ddl,
        _ => throw new BusinessException($"不支持的 SQL 语句类型：{keyword}；仅支持 SELECT、INSERT、UPDATE、DELETE、REPLACE、WITH、CREATE、DROP、ALTER")
    };
}

/// <summary>
/// 多步骤编排任务处理器（处理器名称 workflow）：按 JSON 参数中的 steps 顺序调用其他任务处理器，
/// 每一步可配置 when 条件（基于上一步返回文本的包含/不包含/相等判断）、continueOnError 失败继续策略与自定义名称；
/// 禁止嵌套 workflow，步骤数量限制 1-20，任一步失败默认终止整个任务并返回已完成步骤摘要。
/// </summary>
public class WorkflowTaskHandler : ITaskHandler, ITaskHandlerSchemaProvider
{
    /// <summary>
    /// workflow 处理器的字段定义：steps 为步骤数组，stopOnError 控制全局失败策略。
    /// steps 字段的 Options 列出允许作为步骤执行的内置处理器名称（不含 workflow 自身，后端禁止嵌套），
    /// 供管理端步骤编排编辑器渲染处理器下拉选项。
    /// </summary>
    private static readonly IReadOnlyList<TaskHandlerFieldDto> SchemaFields = new List<TaskHandlerFieldDto>
    {
        new()
        {
            Key = "steps", Label = "执行步骤", Type = "json", Required = true,
            Placeholder = "点击下方按钮逐步添加执行步骤",
            Options = new List<string>
            {
                "noop", "cleanup-online-sessions", "cleanup-finished-tasks", "send-email", "send-email-template",
                "simulate-error", "http-request", "sql", "plugin", "shell-command"
            },
            Help = "按顺序添加执行步骤，每步选择处理器并填写参数，可配置执行条件与失败继续策略（最多 20 步）"
        },
        new() { Key = "stopOnError", Label = "遇错停止", Type = "boolean", Help = "默认开启：任一步失败则终止并在日志记录已完成步骤汇总" }
    };

    /// <summary>当前作用域服务提供器，延迟解析 TaskHandlerRegistry 避免构造循环依赖。</summary>
    private readonly IServiceProvider _serviceProvider;
    /// <summary>日志记录器，保留用于输出步骤执行辅助日志。</summary>
    private readonly ILogger<WorkflowTaskHandler> _logger;

    /// <summary>注入当前作用域服务提供器与日志记录器；不直接注入注册表以避免与内置处理器集合循环构造。</summary>
    public WorkflowTaskHandler(IServiceProvider serviceProvider, ILogger<WorkflowTaskHandler> logger)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    /// <summary>处理器唯一名称：workflow。</summary>
    public string Name => "workflow";
    /// <summary>处理器用途说明。</summary>
    public string Description => "按顺序执行多个任务步骤，支持条件判断与失败继续（单次最多 20 步，禁止嵌套 workflow）";
    /// <summary>处理器分类：编排。</summary>
    public string Category => "编排";
    /// <summary>风险等级：高，包含 HTTP/SQL 等高风险步骤时通过创建时递归校验高级权限。</summary>
    public string RiskLevel => "high";
    /// <summary>参数示例 JSON：第一步 noop 输出 hello，第二步仅在上一步结果包含 hello 时执行 SQL 查询。</summary>
    public string PayloadExample => "{\"steps\":[{\"name\":\"准备\",\"handler\":\"noop\",\"payload\":\"hello\"},{\"name\":\"查询\",\"handler\":\"sql\",\"payload\":{\"sql\":\"SELECT 1 AS value\"},\"when\":{\"contains\":\"hello\"}}],\"stopOnError\":true}";
    /// <summary>动态表单字段定义。</summary>
    public IReadOnlyList<TaskHandlerFieldDto> Fields => SchemaFields;

    /// <summary>
    /// 顺序执行 workflow 步骤：解析 steps 数组（1-20 步），禁止步骤处理器为 workflow；
    /// 对每一步根据上一步返回结果判断 when 条件（不满足则跳过并在汇总注明），调用子处理器执行并记录成功/失败摘要；
    /// 步骤失败且未设置 continueOnError 且 stopOnError 为 true 时立即抛出业务异常（包含步骤名、错误与已完成汇总）；
    /// 全部步骤执行结束后返回每步结果汇总文本（截断到 1900 字符以适配执行日志列长度）。
    /// </summary>
    public async Task<string?> ExecuteAsync(string? payload, CancellationToken cancellationToken = default)
    {
        using var document = TaskPayloadJson.ParseObject(payload, Name);
        var root = document.RootElement;
        if (!root.TryGetProperty("steps", out var stepsElement) || stepsElement.ValueKind != JsonValueKind.Array)
        {
            throw new BusinessException("workflow 参数缺少 steps 数组");
        }

        var stepCount = stepsElement.GetArrayLength();
        if (stepCount is < 1 or > 20)
        {
            throw new BusinessException("workflow 步骤数量必须在 1 到 20 之间");
        }

        var stopOnError = root.GetBool("stopOnError", true);
        var registry = _serviceProvider.GetRequiredService<TaskHandlerRegistry>();
        var summary = new StringBuilder();
        string? previousResult = null;
        var index = 0;

        foreach (var step in stepsElement.EnumerateArray())
        {
            index++;
            if (step.ValueKind != JsonValueKind.Object)
            {
                throw new BusinessException($"workflow 第 {index} 步必须是 JSON 对象");
            }

            var stepName = step.GetString("name", $"步骤 {index}").Trim();
            if (string.IsNullOrEmpty(stepName))
            {
                stepName = $"步骤 {index}";
            }

            var handlerName = step.GetString("handler").Trim();
            if (string.IsNullOrEmpty(handlerName))
            {
                throw new BusinessException($"workflow 第 {index} 步缺少 handler");
            }

            if (string.Equals(handlerName, "workflow", StringComparison.OrdinalIgnoreCase))
            {
                throw new BusinessException("workflow 不允许嵌套调用 workflow");
            }

            if (!EvaluateWhen(step, previousResult))
            {
                summary.Append($"[跳过] {stepName}（{handlerName}）：条件不满足或缺少上一步结果\n");
                continue;
            }

            var handler = registry.Resolve(handlerName)
                ?? throw new BusinessException($"workflow 第 {index} 步未找到处理器：{handlerName}");
            var stepPayload = step.GetRawOrString("payload");
            var continueOnError = step.GetBool("continueOnError", false);

            try
            {
                var result = await handler.ExecuteAsync(stepPayload, cancellationToken);
                previousResult = result ?? string.Empty;
                summary.Append($"[成功] {stepName}（{handlerName}）：{previousResult}\n");
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "workflow 步骤执行失败 Step={Step} Handler={Handler}", stepName, handlerName);
                summary.Append($"[失败] {stepName}（{handlerName}）：{ex.Message}\n");
                if (stopOnError && !continueOnError)
                {
                    throw new BusinessException($"workflow 步骤「{stepName}」执行失败：{ex.Message}；已完成步骤：{Truncate(summary.ToString(), 1200)}");
                }

                // 失败后继续下一步时清空上一步结果，避免后续条件误把失败流程当作成功结果判断。
                previousResult = string.Empty;
            }
        }

        return Truncate(summary.ToString().TrimEnd(), 1900);
    }

    /// <summary>
    /// 判断步骤的 when 条件是否满足：未配置 when 或条件全部为空时直接执行；
    /// 支持 contains/notContains/equals 三个字符串条件，全部满足才返回 true；
    /// 配置了条件但 previousResult 为 null（第一步或上一步失败/被跳过）时返回 false 即跳过该步骤。
    /// </summary>
    private static bool EvaluateWhen(JsonElement step, string? previousResult)
    {
        if (!step.TryGetProperty("when", out var when) || when.ValueKind != JsonValueKind.Object)
        {
            return true;
        }

        var hasCondition = false;
        if (when.TryGetProperty("contains", out var containsEl) && containsEl.ValueKind == JsonValueKind.String)
        {
            var expected = containsEl.GetString() ?? string.Empty;
            if (expected.Length > 0)
            {
                hasCondition = true;
                if (previousResult is null || !previousResult.Contains(expected, StringComparison.Ordinal)) return false;
            }
        }

        if (when.TryGetProperty("notContains", out var notContainsEl) && notContainsEl.ValueKind == JsonValueKind.String)
        {
            var unexpected = notContainsEl.GetString() ?? string.Empty;
            if (unexpected.Length > 0)
            {
                hasCondition = true;
                if (previousResult is not null && previousResult.Contains(unexpected, StringComparison.Ordinal)) return false;
            }
        }

        if (when.TryGetProperty("equals", out var equalsEl) && equalsEl.ValueKind == JsonValueKind.String)
        {
            var expectedEquals = equalsEl.GetString() ?? string.Empty;
            if (expectedEquals.Length > 0)
            {
                hasCondition = true;
                if (!string.Equals(previousResult ?? string.Empty, expectedEquals, StringComparison.Ordinal)) return false;
            }
        }

        return !hasCondition || previousResult is not null;
    }

    /// <summary>截断汇总文本并附加省略号，避免超出数据库结果列与错误列长度限制。</summary>
    private static string Truncate(string value, int maxLength)
        => value.Length <= maxLength ? value : value[..maxLength] + "...";
}

/// <summary>
/// 插件动作任务处理器（处理器名称 plugin）：按 JSON 参数中的插件编码 code 与动作 action 调用已加载外部插件的
/// ILunarPlugin.Execute(action, payload)，使任何已安装插件无需编写任务处理器即可配置成定时/后台任务；
/// 插件内部动作逻辑与参数格式由插件自身定义，执行结果与异常由插件运行时返回。
/// </summary>
public class PluginTaskHandler : ITaskHandler, ITaskHandlerSchemaProvider
{
    /// <summary>插件处理器的字段定义。</summary>
    private static readonly IReadOnlyList<TaskHandlerFieldDto> SchemaFields = new List<TaskHandlerFieldDto>
    {
        new() { Key = "code", Label = "插件编码", Type = "string", Required = true, Placeholder = "sample-plugin" },
        new() { Key = "action", Label = "插件动作", Type = "string", Required = true, Placeholder = "echo" },
        new() { Key = "payload", Label = "动作参数", Type = "textarea", Placeholder = "hello", Help = "按插件动作约定传入的文本或 JSON" }
    };

    /// <summary>插件运行时服务（单例），负责查找已加载插件并执行其动作。</summary>
    private readonly PluginRuntimeService _pluginRuntime;

    /// <summary>注入插件运行时服务。</summary>
    public PluginTaskHandler(PluginRuntimeService pluginRuntime)
    {
        _pluginRuntime = pluginRuntime;
    }

    /// <summary>处理器唯一名称：plugin。</summary>
    public string Name => "plugin";
    /// <summary>处理器用途说明。</summary>
    public string Description => "调用已加载插件的动作（参数 JSON：{code, action, payload?}）";
    /// <summary>处理器分类：扩展。</summary>
    public string Category => "扩展";
    /// <summary>风险等级：中，插件由管理员安装，仅允许调用已安装并启用的插件动作。</summary>
    public string RiskLevel => "medium";
    /// <summary>参数示例 JSON：调用示例插件的 echo 动作。</summary>
    public string PayloadExample => "{\"code\":\"sample-plugin\",\"action\":\"echo\",\"payload\":\"hello\"}";
    /// <summary>动态表单字段定义。</summary>
    public IReadOnlyList<TaskHandlerFieldDto> Fields => SchemaFields;

    /// <summary>
    /// 执行插件动作：解析参数 JSON 获取必填的插件编码与动作名，把可选 payload 解析为字符串或 JSON 原文后
    /// 调用 PluginRuntimeService.InvokeAsync，返回插件动作结果文本；插件未加载或动作失败由运行时抛出业务异常。
    /// </summary>
    public async Task<string?> ExecuteAsync(string? payload, CancellationToken cancellationToken = default)
    {
        using var document = TaskPayloadJson.ParseObject(payload, Name);
        var root = document.RootElement;
        var code = root.GetString("code").Trim();
        if (string.IsNullOrEmpty(code))
        {
            throw new BusinessException("plugin 任务缺少插件编码 code");
        }

        var action = root.GetString("action").Trim();
        if (string.IsNullOrEmpty(action))
        {
            throw new BusinessException("plugin 任务缺少插件动作 action");
        }

        var actionPayload = root.GetRawOrString("payload");
        var result = await _pluginRuntime.InvokeAsync(code, action, actionPayload);
        return string.IsNullOrWhiteSpace(result.Message)
            ? $"插件 {code} 动作 {action} 执行完成"
            : result.Message;
    }
}

/// <summary>
/// 本地命令任务处理器（处理器名称 shell-command）：按 JSON 参数启动外部可执行程序或脚本，
/// 支持命令行参数、工作目录与超时控制，收集标准输出与标准错误并返回执行摘要；
/// 属于高风险能力（需要 system:job:advanced 权限），并受系统配置 job.security.allow-shell-command 开关控制。
/// </summary>
public class ShellCommandTaskHandler : ITaskHandler, ITaskHandlerSchemaProvider
{
    /// <summary>命令处理器的字段定义。</summary>
    private static readonly IReadOnlyList<TaskHandlerFieldDto> SchemaFields = new List<TaskHandlerFieldDto>
    {
        new() { Key = "executable", Label = "可执行程序", Type = "string", Required = true, Placeholder = "powershell 或 /bin/sh", Help = "要启动的程序名或完整路径，例如 powershell、node、python" },
        new() { Key = "arguments", Label = "命令行参数", Type = "textarea", Placeholder = "-NoProfile -Command \"Write-Output hello\"", Help = "传递给可执行程序的参数字符串，支持通过自定义处理器 {{字段名}} 模板注入" },
        new() { Key = "workingDirectory", Label = "工作目录", Type = "string", Placeholder = "留空使用应用运行目录", Help = "可选，必须为已存在的目录路径" },
        new() { Key = "timeoutSeconds", Label = "超时（秒）", Type = "number", Placeholder = "60", Help = "1-300 秒，默认 60 秒；超时会终止整个进程树" }
    };

    /// <summary>任务安全开关服务，用于读取是否允许执行本地命令的配置。</summary>
    private readonly JobSecuritySettingsService _settings;

    /// <summary>注入任务安全开关服务。</summary>
    public ShellCommandTaskHandler(JobSecuritySettingsService settings)
    {
        _settings = settings;
    }

    /// <summary>处理器唯一名称：shell-command。</summary>
    public string Name => "shell-command";
    /// <summary>处理器用途说明。</summary>
    public string Description => "执行本机命令或脚本（可配置程序、参数、工作目录与超时）";
    /// <summary>处理器分类：系统。</summary>
    public string Category => "系统";
    /// <summary>风险等级：高，需要 system:job:advanced 权限与本地命令开关。</summary>
    public string RiskLevel => "high";
    /// <summary>参数示例 JSON：使用 PowerShell 输出一行文本。</summary>
    public string PayloadExample => "{\"executable\":\"powershell\",\"arguments\":\"-NoProfile -Command \\\"Write-Output hello\\\"\",\"workingDirectory\":\"\",\"timeoutSeconds\":60}";
    /// <summary>动态表单字段定义。</summary>
    public IReadOnlyList<TaskHandlerFieldDto> Fields => SchemaFields;

    /// <summary>
    /// 执行本地命令：校验参数与系统开关，启动重定向标准输出/错误且不弹出窗口的进程，
    /// 在超时时间内等待退出；超时终止整个进程树并返回业务异常；非零退出码附带错误输出抛出失败；
    /// 成功时返回退出码与截断后的标准输出摘要。
    /// </summary>
    public async Task<string?> ExecuteAsync(string? payload, CancellationToken cancellationToken = default)
    {
        using var document = TaskPayloadJson.ParseObject(payload, Name);
        var root = document.RootElement;
        var executable = root.GetString("executable").Trim();
        if (string.IsNullOrWhiteSpace(executable))
        {
            throw new BusinessException("shell-command 缺少可执行程序 executable");
        }

        var arguments = root.GetString("arguments", "");
        var workingDirectory = root.GetString("workingDirectory", "").Trim();
        var timeoutSeconds = Math.Clamp(root.GetInt("timeoutSeconds", 60), 1, 300);
        if (!await _settings.IsShellCommandAllowedAsync())
        {
            throw new BusinessException("系统配置已禁止执行本地命令（job.security.allow-shell-command）");
        }

        if (!string.IsNullOrEmpty(workingDirectory) && !Directory.Exists(workingDirectory))
        {
            throw new BusinessException($"shell-command 工作目录不存在：{workingDirectory}");
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = executable,
            Arguments = arguments,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        if (!string.IsNullOrEmpty(workingDirectory))
        {
            startInfo.WorkingDirectory = workingDirectory;
        }

        using var process = new Process { StartInfo = startInfo };
        try
        {
            if (!process.Start())
            {
                throw new BusinessException($"shell-command 启动进程失败：{executable}");
            }
        }
        catch (Win32Exception ex)
        {
            throw new BusinessException($"shell-command 无法启动程序 {executable}：{ex.Message}");
        }

        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
        try
        {
            await process.WaitForExitAsync(timeoutCts.Token);
        }
        catch (OperationCanceledException)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch
            {
                // 进程可能已经退出，忽略终止异常继续按超时或取消处理。
            }

            try
            {
                await Task.WhenAll(stdoutTask, stderrTask);
            }
            catch
            {
                // 进程被终止时读取任务可能异常结束，忽略即可。
            }

            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            throw new BusinessException($"shell-command 执行超时（{timeoutSeconds} 秒）：{executable}");
        }

        var stdout = await stdoutTask;
        var stderr = await stderrTask;
        if (process.ExitCode != 0)
        {
            throw new BusinessException(
                $"shell-command 执行失败，退出码 {process.ExitCode}：{Truncate(string.IsNullOrWhiteSpace(stderr) ? stdout : stderr, 600)}");
        }

        return $"命令执行成功，退出码 0：{Truncate(stdout.Trim(), 1500)}";
    }

    /// <summary>截断命令输出并附加省略号，避免日志结果过长。</summary>
    private static string Truncate(string value, int maxLength)
        => value.Length <= maxLength ? value : value[..maxLength] + "...";
}
