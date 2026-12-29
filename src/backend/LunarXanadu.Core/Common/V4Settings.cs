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

public class SmsSettings
{
    /// <summary>Log：记录日志模拟发送；Http：POST 到自定义短信网关</summary>
    public string Mode { get; set; } = "Log";
    public string HttpUrl { get; set; } = string.Empty;
    public string ApiKey { get; set; } = string.Empty;
    public string Signature { get; set; } = "LunarXanadu";
}
