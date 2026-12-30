namespace LunarXanadu.Core.Common;

public class LdapSettings
{
    public bool Enabled { get; set; }
    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 389;
    public bool UseSsl { get; set; }
    public string BaseDn { get; set; } = string.Empty;
    public string BindDn { get; set; } = string.Empty;
    public string BindPassword { get; set; } = string.Empty;
    public string UserSearchFilter { get; set; } = "(uid={0})";
    public string UserDnTemplate { get; set; } = string.Empty;
    public bool AutoCreateUser { get; set; } = true;
}

public class DingTalkSettings
{
    public bool Enabled { get; set; }
    public string AppKey { get; set; } = string.Empty;
    public string AppSecret { get; set; } = string.Empty;
    public string BaseUrl { get; set; } = "https://oapi.dingtalk.com";
}

public class WeComSettings
{
    public bool Enabled { get; set; }
    public string CorpId { get; set; } = string.Empty;
    public string Secret { get; set; } = string.Empty;
    public string AgentId { get; set; } = string.Empty;
    public string BaseUrl { get; set; } = "https://qyapi.weixin.qq.com";
}

public class PluginsSettings
{
    public string RootPath { get; set; } = "Data/plugins";
    public int MaxPackageBytes { get; set; } = 10485760;
}

public class PdfSettings
{
    /// <summary>TrueType 字体文件路径；为空时尝试 Windows 常见中文字体。</summary>
    public string FontPath { get; set; } = string.Empty;
}
