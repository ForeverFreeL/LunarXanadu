// 外部生态系统集成服务：封装金蝶 K3Cloud 业务服务调用与 ReZero 报表清单/渲染能力，支持 Mock 演示模式与 Real 真实协议模式。
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Modules.Integration;

/// <summary>
/// 金蝶 K3Cloud 集成服务：读取 K3Cloud 配置，提供启用状态/连接配置概览、
/// 登录连通性测试以及按服务名调用 K3Cloud WebAPI（ValidateUser 登录换 Cookie 后以 parameters JSON 调用 .common.kdsvc 接口）。
/// Mode=Mock 时返回模拟结果不访问网络，Mode=Real 时使用真实 HTTP 调用并统一捕获非成功状态码。
/// </summary>
public class K3CloudService
{
    private readonly K3CloudSettings _settings;
    private readonly ILogger<K3CloudService> _logger;

    /// <summary>注入 K3Cloud 配置（服务地址、账套、账号密码、应用凭证、模式）与日志器，用于真实调用失败时记录告警。</summary>
    public K3CloudService(K3CloudSettings settings, ILogger<K3CloudService> logger)
    {
        _settings = settings;
        _logger = logger;
    }

    /// <summary>
    /// 获取 K3Cloud 集成状态：返回是否启用、规范化后的运行模式（Mock/Real）、关键配置是否齐全以及 BaseUrl，不触发网络请求。
    /// </summary>
    public K3CloudStatusDto GetStatus() => new()
    {
        Enabled = _settings.Enabled,
        Mode = NormalizeMode(_settings.Mode),
        Configured = !string.IsNullOrWhiteSpace(_settings.BaseUrl) && !string.IsNullOrWhiteSpace(_settings.AcctId),
        BaseUrl = _settings.BaseUrl
    };

    /// <summary>
    /// 测试 K3Cloud 连通性：未启用时抛出业务异常；Mock 模式直接返回模拟成功说明；
    /// Real 模式调用 ValidateUser 登录接口并以返回结果判断连接与账套账号是否可用。
    /// </summary>
    public async Task<K3ExecuteResultDto> TestConnectionAsync()
    {
        if (!_settings.Enabled) throw new BusinessException("金蝶 K3Cloud 插件未启用");
        if (NormalizeMode(_settings.Mode) == "Mock")
        {
            return new K3ExecuteResultDto
            {
                Mode = "Mock",
                Success = true,
                ServiceName = "ValidateUser",
                Message = "模拟连接成功（配置 BaseUrl、AcctId、UserName、Password 并切换 Mode=Real 可连接真实 K3Cloud）"
            };
        }

        var (cookie, body, success) = await ValidateLoginAsync();
        return new K3ExecuteResultDto
        {
            Mode = "Real",
            Success = success,
            ServiceName = "ValidateUser",
            Message = success ? "K3Cloud 登录验证成功" : "K3Cloud 登录验证失败",
            Raw = body
        };
    }

    /// <summary>
    /// 执行 K3Cloud 业务服务：校验插件启用与 serviceName，解析 ParametersJson（必须为合法 JSON）；
    /// Mock 模式回显参数并返回模拟 JSON；Real 模式先调用 ValidateUser 获取会话 Cookie，再 POST 到
    /// {BaseUrl}/k3cloud/{serviceName}.common.kdsvc，返回响应文本（超过 20000 字符截断）。
    /// </summary>
    public async Task<K3ExecuteResultDto> ExecuteAsync(K3ExecuteRequest request)
    {
        if (!_settings.Enabled) throw new BusinessException("金蝶 K3Cloud 插件未启用");
        var serviceName = request.ServiceName.Trim();
        if (serviceName.Length == 0) throw new BusinessException("服务名不能为空");
        JsonDocument? parametersDoc = null;
        JsonElement parametersElement = default;
        if (!string.IsNullOrWhiteSpace(request.ParametersJson))
        {
            try
            {
                parametersDoc = JsonDocument.Parse(request.ParametersJson);
                parametersElement = parametersDoc.RootElement.Clone();
            }
            catch (JsonException)
            {
                throw new BusinessException("ParametersJson 不是合法的 JSON");
            }
        }

        if (NormalizeMode(_settings.Mode) == "Mock")
        {
            parametersDoc?.Dispose();
            var echo = string.IsNullOrWhiteSpace(request.ParametersJson) ? "{}" : parametersElement.GetRawText();
            return new K3ExecuteResultDto
            {
                Mode = "Mock",
                Success = true,
                ServiceName = serviceName,
                Message = "模拟执行成功（未调用真实金蝶服务）",
                Raw = $"{{\"serviceName\":\"{serviceName}\",\"echo\":{echo},\"simulated\":true}}"
            };
        }

        if (string.IsNullOrWhiteSpace(_settings.BaseUrl) || string.IsNullOrWhiteSpace(_settings.AcctId)
            || string.IsNullOrWhiteSpace(_settings.UserName))
            throw new BusinessException("K3Cloud 配置不完整，需配置 BaseUrl、AcctId、UserName、Password");
        var (cookie, _, loginSuccess) = await ValidateLoginAsync();
        if (!loginSuccess) throw new BusinessException("K3Cloud 登录验证失败，无法执行业务服务");
        // K3Cloud 的 parameters 必须是数组：输入为数组时直接透传，为对象/其他值时包装为单元素数组
        var parametersJson = parametersDoc is null ? "[]" : parametersElement.ValueKind == JsonValueKind.Array ? parametersElement.GetRawText() : $"[{parametersElement.GetRawText()}]";
        parametersDoc?.Dispose();
        var body = $"{{\"parameters\":{parametersJson}}}";
        using var handler = new HttpClientHandler { UseCookies = true };
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(15) };
        var url = $"{_settings.BaseUrl.TrimEnd('/')}/k3cloud/{serviceName}.common.kdsvc";
        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        if (!string.IsNullOrWhiteSpace(cookie)) httpRequest.Headers.TryAddWithoutValidation("Cookie", cookie);
        using var response = await client.SendAsync(httpRequest);
        var text = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning("K3Cloud 服务调用失败 Service={Service} Status={Status}", serviceName, (int)response.StatusCode);
            throw new BusinessException($"K3Cloud 调用失败：HTTP {(int)response.StatusCode}");
        }

        return new K3ExecuteResultDto
        {
            Mode = "Real",
            Success = true,
            ServiceName = serviceName,
            Message = "调用成功",
            Raw = text.Length > 20000 ? text[..20000] : text
        };
    }

    /// <summary>
    /// 调用 K3Cloud ValidateUser 登录接口校验账套账号：校验必填配置，POST 账套/用户名/密码/lcid 及可选 appId/appSecret，
    /// 从响应 JSON 的 LoginResultType（=1 成功）或 IsSuccess 字段判断登录结果，并拼装 Set-Cookie 会话字符串供后续业务调用复用。
    /// </summary>
    private async Task<(string? Cookie, string Body, bool Success)> ValidateLoginAsync()
    {
        if (string.IsNullOrWhiteSpace(_settings.BaseUrl) || string.IsNullOrWhiteSpace(_settings.AcctId)
            || string.IsNullOrWhiteSpace(_settings.UserName) || string.IsNullOrWhiteSpace(_settings.Password))
            throw new BusinessException("K3Cloud 配置不完整，需配置 BaseUrl、AcctId、UserName、Password");
        var url = $"{_settings.BaseUrl.TrimEnd('/')}/k3cloud/Kingdee.BOS.WebApi.ServicesStub.AuthService.ValidateUser.common.kdsvc";
        var payload = new Dictionary<string, object?>
        {
            ["acctID"] = _settings.AcctId,
            ["username"] = _settings.UserName,
            ["password"] = _settings.Password,
            ["lcid"] = _settings.Lcid
        };
        if (!string.IsNullOrWhiteSpace(_settings.AppId)) payload["appId"] = _settings.AppId;
        if (!string.IsNullOrWhiteSpace(_settings.AppSecret)) payload["appSecret"] = _settings.AppSecret;
        using var handler = new HttpClientHandler { UseCookies = true, CookieContainer = new System.Net.CookieContainer() };
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(15) };
        using var response = await client.PostAsync(url, new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"));
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode) throw new BusinessException($"K3Cloud 登录请求失败：HTTP {(int)response.StatusCode}");
        var success = true;
        try
        {
            using var doc = JsonDocument.Parse(body);
            foreach (var property in doc.RootElement.EnumerateObject())
            {
                if (string.Equals(property.Name, "LoginResultType", StringComparison.OrdinalIgnoreCase)
                    && property.Value.TryGetInt32(out var resultType) && resultType != 1)
                    success = false;
                if (string.Equals(property.Name, "IsSuccess", StringComparison.OrdinalIgnoreCase)
                    && property.Value.ValueKind == JsonValueKind.False)
                    success = false;
            }
        }
        catch (JsonException)
        {
            // 非 JSON 响应时回退为关键字判断，兼容部分 K3Cloud 版本返回纯文本结果
            success = body.Contains("true", StringComparison.OrdinalIgnoreCase);
        }

        var cookie = string.Join("; ", handler.CookieContainer.GetCookies(new Uri(url)).Cast<System.Net.Cookie>()
            .Select(c => $"{c.Name}={c.Value}"));
        return (cookie, body, success);
    }

    /// <summary>
    /// 规范化运行模式：仅识别 Real（忽略大小写），其余值一律按 Mock 处理，避免配置误填导致意外访问真实第三方系统。
    /// </summary>
    private static string NormalizeMode(string? mode)
        => string.Equals(mode, "Real", StringComparison.OrdinalIgnoreCase) ? "Real" : "Mock";
}

/// <summary>
/// ReZero 报表集成服务：提供启用/配置状态查询、报表清单拉取与报表渲染结果获取；
/// Mock 模式使用本地数据库实时统计生成三张内置报表（用户统计、登录趋势、审批概览），Real 模式通过 HTTP 调用 ReZero 报表网关并支持 Bearer ApiKey。
/// </summary>
public class ReZeroService
{
    private readonly ISqlSugarClient _db;
    private readonly ReZeroSettings _settings;

    /// <summary>注入数据库客户端（Mock 报表数据查询）与 ReZero 配置（地址、ApiKey、报表路径、模式）。</summary>
    public ReZeroService(ISqlSugarClient db, ReZeroSettings settings)
    {
        _db = db;
        _settings = settings;
    }

    /// <summary>
    /// 获取 ReZero 报表集成状态：返回是否启用、运行模式、是否配置 BaseUrl 及服务地址。
    /// </summary>
    public ReZeroStatusDto GetStatus() => new()
    {
        Enabled = _settings.Enabled,
        Mode = NormalizeMode(_settings.Mode),
        Configured = !string.IsNullOrWhiteSpace(_settings.BaseUrl),
        BaseUrl = _settings.BaseUrl
    };

    /// <summary>
    /// 获取报表清单：未启用时抛业务异常；Mock 模式返回内置的三张示例报表；
    /// Real 模式 GET {BaseUrl}{ListPath}，兼容响应为数组或包含 data/items/reports/result 包装对象，并解析 code/name/description（含常见别名）。
    /// </summary>
    public async Task<ReportListDto> GetReportsAsync()
    {
        if (!_settings.Enabled) throw new BusinessException("ReZero 报表插件未启用");
        if (NormalizeMode(_settings.Mode) == "Mock")
        {
            return new ReportListDto
            {
                Mode = "Mock",
                Reports =
                [
                    new ReportItemDto { Code = "user_stats", Name = "用户统计报表", Description = "系统用户与状态信息" },
                    new ReportItemDto { Code = "login_trend", Name = "登录趋势报表", Description = "最近 7 天登录成功与失败趋势" },
                    new ReportItemDto { Code = "approval_overview", Name = "审批概览报表", Description = "审批申请各状态数量统计" }
                ]
            };
        }

        EnsureConfigured();
        using var client = CreateClient();
        using var response = await client.GetAsync($"{_settings.BaseUrl.TrimEnd('/')}{_settings.ListPath}");
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode) throw new BusinessException($"ReZero 报表列表获取失败：HTTP {(int)response.StatusCode}");
        var reports = new List<ReportItemDto>();
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Array) AddReports(root, reports);
            else if (root.ValueKind == JsonValueKind.Object)
            {
                foreach (var name in new[] { "data", "items", "reports", "result" })
                {
                    var node = FindProperty(root, name);
                    if (node is not null && node.Value.ValueKind == JsonValueKind.Array)
                    {
                        AddReports(node.Value, reports);
                        break;
                    }
                }
            }
        }
        catch (JsonException)
        {
            // 响应不是 JSON 时返回原始文本供调用方排查，而不是让整个接口失败
            return new ReportListDto { Mode = "Real", Reports = [], Raw = body };
        }

        return new ReportListDto { Mode = "Real", Reports = reports };
    }

    /// <summary>
    /// 渲染指定报表：未启用时抛业务异常；Mock 模式委托 RenderMockAsync 查询本地数据生成表格；
    /// Real 模式 POST {BaseUrl}{RenderPath}，请求体包含 reportCode 与 params，返回原始渲染结果。
    /// </summary>
    public async Task<ReportRenderResultDto> RenderAsync(ReportRenderRequest request)
    {
        if (!_settings.Enabled) throw new BusinessException("ReZero 报表插件未启用");
        var code = request.Code.Trim().ToLowerInvariant();
        if (NormalizeMode(_settings.Mode) == "Mock") return await RenderMockAsync(code);
        EnsureConfigured();
        using var client = CreateClient();
        var payload = JsonSerializer.Serialize(new { reportCode = code, @params = request.Params ?? new Dictionary<string, JsonElement>() });
        using var response = await client.PostAsync(
            $"{_settings.BaseUrl.TrimEnd('/')}{_settings.RenderPath}",
            new StringContent(payload, Encoding.UTF8, "application/json"));
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode) throw new BusinessException($"ReZero 报表渲染失败：HTTP {(int)response.StatusCode}");
        return new ReportRenderResultDto { Mode = "Real", Code = code, Title = code, Raw = body };
    }

    /// <summary>
    /// Mock 模式渲染内置报表：user_stats 查询前 20 个未删除用户并格式化状态/创建时间；
    /// login_trend 统计最近 7 天每天登录成功与失败次数；approval_overview 按状态（进行中/通过/驳回/撤回）统计审批实例数量。
    /// 其他编码返回 404 业务异常。
    /// </summary>
    private async Task<ReportRenderResultDto> RenderMockAsync(string code)
    {
        if (code == "user_stats")
        {
            var users = await _db.Queryable<SysUser>().Where(x => !x.IsDeleted).OrderBy(x => x.Id).Take(20).ToListAsync();
            var rows = users.Select(x => new Dictionary<string, object?>
            {
                ["账号"] = x.Account,
                ["姓名"] = x.Name,
                ["状态"] = x.Status == 1 ? "启用" : "停用",
                ["创建时间"] = x.CreateTime.ToString("yyyy-MM-dd HH:mm:ss")
            }).ToList();
            return new ReportRenderResultDto
            {
                Mode = "Mock",
                Code = code,
                Title = "用户统计报表",
                Columns = ["账号", "姓名", "状态", "创建时间"],
                Rows = rows
            };
        }

        if (code == "login_trend")
        {
            var today = DateTime.Today;
            var rows = new List<Dictionary<string, object?>>();
            for (var offset = 6; offset >= 0; offset--)
            {
                var day = today.AddDays(-offset);
                var next = day.AddDays(1);
                var success = await _db.Queryable<SysLoginLog>().Where(x => x.Success && x.LoginTime >= day && x.LoginTime < next).CountAsync();
                var failed = await _db.Queryable<SysLoginLog>().Where(x => !x.Success && x.LoginTime >= day && x.LoginTime < next).CountAsync();
                rows.Add(new Dictionary<string, object?>
                {
                    ["日期"] = day.ToString("yyyy-MM-dd"),
                    ["登录成功"] = success,
                    ["登录失败"] = failed
                });
            }

            return new ReportRenderResultDto
            {
                Mode = "Mock",
                Code = code,
                Title = "登录趋势报表",
                Columns = ["日期", "登录成功", "登录失败"],
                Rows = rows
            };
        }

        if (code == "approval_overview")
        {
            var instances = await _db.Queryable<SysApprovalInstance>().Where(x => !x.IsDeleted).ToListAsync();
            var labels = new Dictionary<int, string> { [0] = "进行中", [1] = "已通过", [2] = "已驳回", [3] = "已撤回" };
            var rows = labels.Select(item => new Dictionary<string, object?>
            {
                ["状态"] = item.Value,
                ["数量"] = instances.Count(x => x.Status == item.Key)
            }).ToList();
            return new ReportRenderResultDto
            {
                Mode = "Mock",
                Code = code,
                Title = "审批概览报表",
                Columns = ["状态", "数量"],
                Rows = rows
            };
        }

        throw new BusinessException($"报表 {code} 不存在（Mock 模式内置报表：user_stats、login_trend、approval_overview）", 404);
    }

    /// <summary>
    /// 校验 Real 模式必需的 BaseUrl 配置，缺失时抛出业务异常提示运维补齐。
    /// </summary>
    private void EnsureConfigured()
    {
        if (string.IsNullOrWhiteSpace(_settings.BaseUrl)) throw new BusinessException("ReZero 未配置 BaseUrl");
    }

    /// <summary>
    /// 创建 ReZero HTTP 客户端：设置 15 秒超时，配置了 ApiKey 时附加 Bearer Authorization 请求头。
    /// </summary>
    private HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        if (!string.IsNullOrWhiteSpace(_settings.ApiKey))
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _settings.ApiKey);
        return client;
    }

    /// <summary>
    /// 解析报表数组节点：兼容 code/reportCode/id、name/title、description/remark 三种字段别名，忽略缺少编码或非对象元素。
    /// </summary>
    private static void AddReports(JsonElement array, List<ReportItemDto> reports)
    {
        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            var code = GetString(item, "code") ?? GetString(item, "reportCode") ?? GetString(item, "id");
            if (string.IsNullOrWhiteSpace(code)) continue;
            reports.Add(new ReportItemDto
            {
                Code = code,
                Name = GetString(item, "name") ?? GetString(item, "title") ?? code,
                Description = GetString(item, "description") ?? GetString(item, "remark")
            });
        }
    }

    /// <summary>
    /// 从 JSON 对象中按不区分大小写的属性名读取字符串值；非字符串值使用其原始文本形式，不存在时返回 null。
    /// </summary>
    private static string? GetString(JsonElement element, string name)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                return property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString() : property.Value.ToString();
        }

        return null;
    }

    /// <summary>
    /// 在 JSON 对象中按不区分大小写查找指定属性，存在时返回属性值，不存在返回 null。
    /// </summary>
    private static JsonElement? FindProperty(JsonElement element, string name)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase)) return property.Value;
        }

        return null;
    }

    /// <summary>
    /// 规范化运行模式：仅识别 Real（忽略大小写），其余值一律按 Mock 处理。
    /// </summary>
    private static string NormalizeMode(string? mode)
        => string.Equals(mode, "Real", StringComparison.OrdinalIgnoreCase) ? "Real" : "Mock";
}
