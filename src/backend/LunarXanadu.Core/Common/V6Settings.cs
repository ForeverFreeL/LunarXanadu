// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Common/V6Settings.cs（核心领域模型、DTO、通用配置与抽象接口）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
namespace LunarXanadu.Core.Common;

/// <summary>
/// LdapSettings：配置项/扩展定义（src/backend/LunarXanadu.Core/Common/V6Settings.cs）
/// </summary>
public class LdapSettings
{
    /// <summary>
    /// Enabled 属性：已启用
    /// </summary>
    public bool Enabled { get; set; }
    /// <summary>
    /// Host 属性：主机
    /// </summary>
    public string Host { get; set; } = "localhost";
    /// <summary>
    /// Port 属性：端口
    /// </summary>
    public int Port { get; set; } = 389;
    /// <summary>
    /// UseSsl 属性：使用 SSL
    /// </summary>
    public bool UseSsl { get; set; }
    /// <summary>
    /// BaseDn 属性：基础 DN
    /// </summary>
    public string BaseDn { get; set; } = string.Empty;
    /// <summary>
    /// BindDn 属性：绑定 DN
    /// </summary>
    public string BindDn { get; set; } = string.Empty;
    /// <summary>
    /// BindPassword 属性：绑定密码
    /// </summary>
    public string BindPassword { get; set; } = string.Empty;
    /// <summary>
    /// UserSearchFilter 属性：用户搜索过滤器
    /// </summary>
    public string UserSearchFilter { get; set; } = "(uid={0})";
    /// <summary>
    /// UserDnTemplate 属性：用户 DN 模板
    /// </summary>
    public string UserDnTemplate { get; set; } = string.Empty;
    /// <summary>
    /// AutoCreateUser 属性：自动创建用户
    /// </summary>
    public bool AutoCreateUser { get; set; } = true;
}

/// <summary>
/// DingTalkSettings：配置项/扩展定义（src/backend/LunarXanadu.Core/Common/V6Settings.cs）
/// </summary>
public class DingTalkSettings
{
    /// <summary>
    /// Enabled 属性：已启用
    /// </summary>
    public bool Enabled { get; set; }
    /// <summary>
    /// AppKey 属性：应用密钥
    /// </summary>
    public string AppKey { get; set; } = string.Empty;
    /// <summary>
    /// AppSecret 属性：应用凭证
    /// </summary>
    public string AppSecret { get; set; } = string.Empty;
    /// <summary>
    /// BaseUrl 属性：基础链接
    /// </summary>
    public string BaseUrl { get; set; } = "https://oapi.dingtalk.com";
}

/// <summary>
/// WeComSettings：配置项/扩展定义（src/backend/LunarXanadu.Core/Common/V6Settings.cs）
/// </summary>
public class WeComSettings
{
    /// <summary>
    /// Enabled 属性：已启用
    /// </summary>
    public bool Enabled { get; set; }
    /// <summary>
    /// CorpId 属性：Corp 编号
    /// </summary>
    public string CorpId { get; set; } = string.Empty;
    /// <summary>
    /// Secret 属性：凭证
    /// </summary>
    public string Secret { get; set; } = string.Empty;
    /// <summary>
    /// AgentId 属性：Agent 编号
    /// </summary>
    public string AgentId { get; set; } = string.Empty;
    /// <summary>
    /// BaseUrl 属性：基础链接
    /// </summary>
    public string BaseUrl { get; set; } = "https://qyapi.weixin.qq.com";
}

/// <summary>
/// PluginsSettings：配置项/扩展定义（src/backend/LunarXanadu.Core/Common/V6Settings.cs）
/// </summary>
public class PluginsSettings
{
    /// <summary>
    /// RootPath 属性：根路径
    /// </summary>
    public string RootPath { get; set; } = "Data/plugins";
    /// <summary>
    /// MaxPackageBytes 属性：最大值套餐 Bytes
    /// </summary>
    public int MaxPackageBytes { get; set; } = 10485760;
}

/// <summary>
/// PdfSettings：配置项/扩展定义（src/backend/LunarXanadu.Core/Common/V6Settings.cs）
/// </summary>
public class PdfSettings
{
    /// <summary>TrueType 字体文件路径；为空时尝试 Windows 常见中文字体。</summary>
    public string FontPath { get; set; } = string.Empty;
}
