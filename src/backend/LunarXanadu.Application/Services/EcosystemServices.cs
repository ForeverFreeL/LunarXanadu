// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/EcosystemServices.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

/// <summary>
/// K3CloudService：应用服务/处理器（src/backend/LunarXanadu.Application/Services/EcosystemServices.cs）
/// </summary>
public class K3CloudService
{
    private readonly K3CloudSettings _settings;
    private readonly ILogger<K3CloudService> _logger;

    /// <summary>
    /// 构造函数：初始化 K3CloudService 实例及其依赖
    /// </summary>
    public K3CloudService(K3CloudSettings settings, ILogger<K3CloudService> logger)
    {
        _settings = settings;
        _logger = logger;
    }

    /// <summary>
    /// 获取状态（K3CloudService.GetStatus）
    /// </summary>
    public K3CloudStatusDto GetStatus() => new()
    {
        Enabled = _settings.Enabled,
        Mode = NormalizeMode(_settings.Mode),
        Configured = !string.IsNullOrWhiteSpace(_settings.BaseUrl) && !string.IsNullOrWhiteSpace(_settings.AcctId),
        BaseUrl = _settings.BaseUrl
    };

    /// <summary>
    /// 测试 Connection（K3CloudService.TestConnectionAsync）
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
    /// 执行（K3CloudService.ExecuteAsync）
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
            success = body.Contains("true", StringComparison.OrdinalIgnoreCase);
        }

        var cookie = string.Join("; ", handler.CookieContainer.GetCookies(new Uri(url)).Cast<System.Net.Cookie>()
            .Select(c => $"{c.Name}={c.Value}"));
        return (cookie, body, success);
    }

    /// <summary>
    /// 规范化模式（K3CloudService.NormalizeMode）
    /// </summary>
    private static string NormalizeMode(string? mode)
        => string.Equals(mode, "Real", StringComparison.OrdinalIgnoreCase) ? "Real" : "Mock";
}

/// <summary>
/// ReZeroService：应用服务/处理器（src/backend/LunarXanadu.Application/Services/EcosystemServices.cs）
/// </summary>
public class ReZeroService
{
    private readonly ISqlSugarClient _db;
    private readonly ReZeroSettings _settings;

    /// <summary>
    /// 构造函数：初始化 ReZeroService 实例及其依赖
    /// </summary>
    public ReZeroService(ISqlSugarClient db, ReZeroSettings settings)
    {
        _db = db;
        _settings = settings;
    }

    /// <summary>
    /// 获取状态（ReZeroService.GetStatus）
    /// </summary>
    public ReZeroStatusDto GetStatus() => new()
    {
        Enabled = _settings.Enabled,
        Mode = NormalizeMode(_settings.Mode),
        Configured = !string.IsNullOrWhiteSpace(_settings.BaseUrl),
        BaseUrl = _settings.BaseUrl
    };

    /// <summary>
    /// 获取 Reports（ReZeroService.GetReportsAsync）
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
            return new ReportListDto { Mode = "Real", Reports = [], Raw = body };
        }

        return new ReportListDto { Mode = "Real", Reports = reports };
    }

    /// <summary>
    /// 渲染（ReZeroService.RenderAsync）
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
    /// 渲染模拟（ReZeroService.RenderMockAsync）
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
    /// 确保 Configured（ReZeroService.EnsureConfigured）
    /// </summary>
    private void EnsureConfigured()
    {
        if (string.IsNullOrWhiteSpace(_settings.BaseUrl)) throw new BusinessException("ReZero 未配置 BaseUrl");
    }

    /// <summary>
    /// 创建客户端（ReZeroService.CreateClient）
    /// </summary>
    private HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        if (!string.IsNullOrWhiteSpace(_settings.ApiKey))
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _settings.ApiKey);
        return client;
    }

    /// <summary>
    /// 新增 Reports（ReZeroService.AddReports）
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
    /// 获取 String（ReZeroService.GetString）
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
    /// 查找 Property（ReZeroService.FindProperty）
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
    /// 规范化模式（ReZeroService.NormalizeMode）
    /// </summary>
    private static string NormalizeMode(string? mode)
        => string.Equals(mode, "Real", StringComparison.OrdinalIgnoreCase) ? "Real" : "Mock";
}
