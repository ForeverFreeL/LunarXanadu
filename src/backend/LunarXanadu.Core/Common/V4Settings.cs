namespace LunarXanadu.Core.Common;

public class OAuthProviderSettings
{
    public bool Enabled { get; set; }
    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;
    public string RedirectUri { get; set; } = string.Empty;
    public string AuthorizeUrl { get; set; } = string.Empty;
    public string TokenUrl { get; set; } = string.Empty;
    public string UserInfoUrl { get; set; } = string.Empty;
    public string Scope { get; set; } = "read:user";
}

public class OAuthSettings
{
    public Dictionary<string, OAuthProviderSettings> Providers { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public class RobotNotifySettings
{
    /// <summary>Log：模拟发送；Http：真实 Webhook 调用</summary>
    public string Mode { get; set; } = "Log";
    public string DingTalkWebhook { get; set; } = string.Empty;
    public string DingTalkSecret { get; set; } = string.Empty;
    public string WeComWebhook { get; set; } = string.Empty;
}

public class WechatPaySettings
{
    public bool Enabled { get; set; } = true;
    public string Mode { get; set; } = "Mock";
    public string AppId { get; set; } = string.Empty;
    public string MchId { get; set; } = string.Empty;
    public string SerialNo { get; set; } = string.Empty;
    public string PrivateKeyPem { get; set; } = string.Empty;
    public string ApiV3Key { get; set; } = string.Empty;
    public string PlatformPublicKeyPem { get; set; } = string.Empty;
    public string NotifyUrl { get; set; } = string.Empty;
    public string Gateway { get; set; } = "https://api.mch.weixin.qq.com";
}

public class AlipaySettings
{
    public bool Enabled { get; set; } = true;
    public string Mode { get; set; } = "Mock";
    public string AppId { get; set; } = string.Empty;
    public string PrivateKeyPem { get; set; } = string.Empty;
    public string AlipayPublicKeyPem { get; set; } = string.Empty;
    public string NotifyUrl { get; set; } = string.Empty;
    public string Gateway { get; set; } = "https://openapi.alipay.com/gateway.do";
}

public class PaymentSettings
{
    public WechatPaySettings Wechat { get; set; } = new();
    public AlipaySettings Alipay { get; set; } = new();
}

public class WeChatSettings
{
    public bool Enabled { get; set; } = true;
    public string Mode { get; set; } = "Mock";
    public string AppId { get; set; } = string.Empty;
    public string AppSecret { get; set; } = string.Empty;
    public string Token { get; set; } = "lunarxanadu";
}

public class MqttSettings
{
    public bool Enabled { get; set; } = true;
    public string Mode { get; set; } = "Log";
    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 1883;
    public string ClientId { get; set; } = "lunarxanadu";
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string PublishTopic { get; set; } = "lunarxanadu/events";
    public string SubscribeTopic { get; set; } = "lunarxanadu/inbox";
}

public class K3CloudSettings
{
    public bool Enabled { get; set; } = true;
    public string Mode { get; set; } = "Mock";
    public string BaseUrl { get; set; } = string.Empty;
    public string AcctId { get; set; } = string.Empty;
    public string UserName { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string AppId { get; set; } = string.Empty;
    public string AppSecret { get; set; } = string.Empty;
    public int Lcid { get; set; } = 2052;
}

public class ReZeroSettings
{
    public bool Enabled { get; set; } = true;
    public string Mode { get; set; } = "Mock";
    public string BaseUrl { get; set; } = string.Empty;
    public string ApiKey { get; set; } = string.Empty;
    public string ListPath { get; set; } = "/api/reports";
    public string RenderPath { get; set; } = "/api/reports/render";
}

public class ShardingSettings
{
    public bool Enabled { get; set; }
}

public class SmsSettings
{
    /// <summary>Log：记录日志模拟发送；Http：POST 到自定义短信网关</summary>
    public string Mode { get; set; } = "Log";
    public string HttpUrl { get; set; } = string.Empty;
    public string ApiKey { get; set; } = string.Empty;
    public string Signature { get; set; } = "LunarXanadu";
}
