// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/RobotNotifyService.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Application.Services;

/// <summary>
/// RobotNotifyService：应用服务/处理器（src/backend/LunarXanadu.Application/Services/RobotNotifyService.cs）
/// </summary>
public class RobotNotifyService
{
    private readonly RobotNotifySettings _settings;

    /// <summary>
    /// 构造函数：初始化 RobotNotifyService 实例及其依赖
    /// </summary>
    public RobotNotifyService(RobotNotifySettings settings) => _settings = settings;

    /// <summary>
    /// 获取配置（RobotNotifyService.GetConfig）
    /// </summary>
    public RobotConfigDto GetConfig() => new()
    {
        Mode = _settings.Mode,
        DingTalkConfigured = !string.IsNullOrWhiteSpace(_settings.DingTalkWebhook),
        WeComConfigured = !string.IsNullOrWhiteSpace(_settings.WeComWebhook)
    };

    /// <summary>
    /// 发送（RobotNotifyService.SendAsync）
    /// </summary>
    public async Task<RobotTestResultDto> SendAsync(RobotTestRequest request)
    {
        var channel = request.Channel.Trim().ToLowerInvariant();
        if (channel is not ("dingtalk" or "wecom")) throw new BusinessException("渠道仅支持 dingtalk 或 wecom");
        var content = request.Content.Trim();
        if (content.Length == 0) throw new BusinessException("消息内容不能为空");
        var mode = string.Equals(_settings.Mode, "Http", StringComparison.OrdinalIgnoreCase) ? "Http" : "Log";
        if (mode == "Log")
        {
            return new RobotTestResultDto { Channel = channel, Mode = "Log", Message = $"已模拟发送到 {channel}（内容长度 {content.Length}）" };
        }

        var webhook = channel == "dingtalk" ? _settings.DingTalkWebhook : _settings.WeComWebhook;
        if (string.IsNullOrWhiteSpace(webhook)) throw new BusinessException($"未配置 {channel} Webhook 地址");
        if (channel == "dingtalk" && !string.IsNullOrWhiteSpace(_settings.DingTalkSecret))
        {
            var timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();
            var sign = SignDingTalk(timestamp, _settings.DingTalkSecret);
            webhook += (webhook.Contains('?') ? "&" : "?") + $"timestamp={timestamp}&sign={Uri.EscapeDataString(sign)}";
        }

        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        var payload = new { msgtype = "text", text = new { content } };
        using var response = await client.PostAsync(webhook, new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"));
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode) throw new BusinessException($"机器人发送失败：HTTP {(int)response.StatusCode}");
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("errcode", out var codeEl) && codeEl.TryGetInt32(out var errcode) && errcode != 0)
            {
                throw new BusinessException($"机器人返回错误：{body}");
            }
        }
        catch (JsonException)
        {
            // 非 JSON 响应按成功处理
        }

        return new RobotTestResultDto { Channel = channel, Mode = "Http", Message = "发送成功" };
    }

    /// <summary>
    /// 签名 Ding Talk（RobotNotifyService.SignDingTalk）
    /// </summary>
    private static string SignDingTalk(string timestamp, string secret)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var data = Encoding.UTF8.GetBytes($"{timestamp}\n{secret}");
        return Convert.ToBase64String(hmac.ComputeHash(data));
    }
}
