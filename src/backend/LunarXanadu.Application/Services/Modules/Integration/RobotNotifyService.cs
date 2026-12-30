// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Modules/Integration/RobotNotifyService.cs
// 主要职责：群机器人通知适配服务。读取钉钉/企业微信机器人运行模式与 Webhook 配置状态，
//           并支持以 Log 模拟模式或 Http 真实模式向钉钉、企业微信机器人 Webhook 发送文本消息；
//           钉钉渠道在配置加签密钥时自动附加毫秒时间戳与 HMAC-SHA256 签名。
// ------------------------------------------------------------
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Application.Services.Modules.Integration;

/// <summary>
/// 群机器人通知服务：面向系统管理端提供机器人渠道配置探测与测试消息发送能力。
/// 支持钉钉与企业微信两种渠道；<c>Log</c> 模式（默认）只返回模拟发送结果便于联调，
/// <c>Http</c> 模式向真实 Webhook POST 文本消息，钉钉配置加签密钥时按官方规则在 URL 追加
/// timestamp 与 HMAC-SHA256 sign 参数，成功发送还需 HTTP 状态成功且响应 errcode 为 0。
/// </summary>
public class RobotNotifyService
{
    /// <summary>机器人通知配置：包含 Log/Http 运行模式、钉钉 Webhook 与加签密钥、企业微信 Webhook 地址。</summary>
    private readonly RobotNotifySettings _settings;

    /// <summary>
    /// 注入机器人通知配置，供配置摘要查询和测试消息发送时选择渠道与运行模式使用。
    /// </summary>
    public RobotNotifyService(RobotNotifySettings settings) => _settings = settings;

    /// <summary>
    /// 返回机器人通知配置的脱敏摘要：保留原始模式文本 Mode，仅以布尔值告知钉钉和企业微信 Webhook 是否已填写，
    /// 不回传 Webhook URL 路径中的 key 或钉钉加签密钥等敏感凭据，避免被前端或日志泄漏。
    /// </summary>
    public RobotConfigDto GetConfig() => new()
    {
        Mode = _settings.Mode,
        DingTalkConfigured = !string.IsNullOrWhiteSpace(_settings.DingTalkWebhook),
        WeComConfigured = !string.IsNullOrWhiteSpace(_settings.WeComWebhook)
    };

    /// <summary>
    /// 发送一条机器人测试文本消息：校验渠道仅支持 dingtalk 或 wecom、消息内容去除空白后非空；
    /// Log 模式直接返回包含内容长度的模拟发送结果，不发起网络请求。Http 模式要求对应渠道 Webhook 已配置，
    /// 钉钉配置密钥时追加毫秒时间戳与签名参数；请求超时 10 秒，HTTP 非成功状态码或响应 JSON 中 errcode 非 0
    /// 均抛出业务异常，响应不是 JSON 时按成功处理。成功返回渠道、Http 模式和“发送成功”提示。
    /// </summary>
    public async Task<RobotTestResultDto> SendAsync(RobotTestRequest request)
    {
        var channel = request.Channel.Trim().ToLowerInvariant();
        if (channel is not ("dingtalk" or "wecom")) throw new BusinessException("渠道仅支持 dingtalk 或 wecom");
        var content = request.Content.Trim();
        if (content.Length == 0) throw new BusinessException("消息内容不能为空");
        // 模式白名单仅识别 Http（忽略大小写），其他配置值均按 Log 模拟处理，防止未知配置误发外部消息。
        var mode = string.Equals(_settings.Mode, "Http", StringComparison.OrdinalIgnoreCase) ? "Http" : "Log";
        if (mode == "Log")
        {
            return new RobotTestResultDto { Channel = channel, Mode = "Log", Message = $"已模拟发送到 {channel}（内容长度 {content.Length}）" };
        }

        var webhook = channel == "dingtalk" ? _settings.DingTalkWebhook : _settings.WeComWebhook;
        if (string.IsNullOrWhiteSpace(webhook)) throw new BusinessException($"未配置 {channel} Webhook 地址");
        if (channel == "dingtalk" && !string.IsNullOrWhiteSpace(_settings.DingTalkSecret))
        {
            // 钉钉加签：timestamp 为毫秒时间戳，签名原文为“timestamp\nsecret”，sign 需 URL 编码后并入 Webhook 查询串。
            var timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();
            var sign = SignDingTalk(timestamp, _settings.DingTalkSecret);
            webhook += (webhook.Contains('?') ? "&" : "?") + $"timestamp={timestamp}&sign={Uri.EscapeDataString(sign)}";
        }

        // 单次测试发送使用 10 秒超时的新 HttpClient，避免机器人服务不可达时长时间占用请求线程。
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        var payload = new { msgtype = "text", text = new { content } };
        using var response = await client.PostAsync(webhook, new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"));
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode) throw new BusinessException($"机器人发送失败：HTTP {(int)response.StatusCode}");
        try
        {
            using var doc = JsonDocument.Parse(body);
            // 钉钉/企业微信业务失败可能仍返回 HTTP 200，因此需进一步检查 errcode；非 0 时携带原始响应便于定位。
            if (doc.RootElement.TryGetProperty("errcode", out var codeEl) && codeEl.TryGetInt32(out var errcode) && errcode != 0)
            {
                throw new BusinessException($"机器人返回错误：{body}");
            }
        }
        catch (JsonException)
        {
            // 部分自建代理或 Mock Webhook 返回空响应/纯文本，无法解析为 JSON 时按 HTTP 成功处理以保持兼容。
        }

        return new RobotTestResultDto { Channel = channel, Mode = "Http", Message = "发送成功" };
    }

    /// <summary>
    /// 计算钉钉机器人加签值：以加签密钥作为 HMAC-SHA256 密钥，对“毫秒时间戳\n密钥”的 UTF-8 字节做摘要，
    /// 返回 Base64 字符串；调用方需将其 URL 编码后与 timestamp 一并附加到 Webhook 查询参数。
    /// </summary>
    private static string SignDingTalk(string timestamp, string secret)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var data = Encoding.UTF8.GetBytes($"{timestamp}\n{secret}");
        return Convert.ToBase64String(hmac.ComputeHash(data));
    }
}
