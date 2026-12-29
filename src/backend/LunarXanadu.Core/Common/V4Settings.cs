namespace LunarXanadu.Core.Common;

public class SmsSettings
{
    /// <summary>Log：记录日志模拟发送；Http：POST 到自定义短信网关</summary>
    public string Mode { get; set; } = "Log";
    public string HttpUrl { get; set; } = string.Empty;
    public string ApiKey { get; set; } = string.Empty;
    public string Signature { get; set; } = "LunarXanadu";
}
