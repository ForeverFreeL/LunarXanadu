// ------------------------------------------------------------
// 文件说明：V6 扩展能力与集成配置模型（Core 通用层）。
// 主要职责：绑定 LDAP、钉钉、企业微信、外部插件运行与 PDF 渲染配置节，
//           为目录服务登录、企业通讯录同步、插件包安装加载与打印模板 PDF 导出提供开关、凭据与路径参数。
// ------------------------------------------------------------
namespace LunarXanadu.Core.Common;

/// <summary>
/// LDAP 目录服务登录配置（Ldap 配置节）。
/// 支持两种认证路径：配置 BindDn/BindPassword 时先用服务账号绑定并搜索用户 DN，再以用户 DN 和密码验证；
/// 未配置 BindDn 时使用 UserDnTemplate 直接构造用户 DN 绑定验证。认证成功后按账号查找本地用户，必要时自动创建。
/// </summary>
public class LdapSettings
{
    /// <summary>
    /// 是否启用 LDAP 登录，默认 false；关闭时 LDAP 登录接口直接提示未启用。
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// LDAP 服务器主机名或 IP 地址，默认 localhost。
    /// </summary>
    public string Host { get; set; } = "localhost";

    /// <summary>
    /// LDAP 服务端口，默认 389（明文或 StartTLS）；使用 LDAPS 时通常为 636，并需与 UseSsl 配合。
    /// </summary>
    public int Port { get; set; } = 389;

    /// <summary>
    /// 是否通过 SSL/TLS 连接 LDAP 服务器（LDAPS），默认 false；生产环境建议开启以保护绑定账号与用户密码传输。
    /// </summary>
    public bool UseSsl { get; set; }

    /// <summary>
    /// LDAP 目录搜索基准 DN（例如 dc=example,dc=com），服务账号搜索用户时以此作为搜索起点。
    /// </summary>
    public string BaseDn { get; set; } = string.Empty;

    /// <summary>
    /// 用于搜索用户的 LDAP 服务账号 DN；配置后启用“服务账号绑定后搜索用户 DN，再用用户密码绑定验证”的认证流程；与 UserDnTemplate 至少配置一项。
    /// </summary>
    public string BindDn { get; set; } = string.Empty;

    /// <summary>
    /// BindDn 服务账号的绑定密码；仅在配置 BindDn 时使用，属于敏感凭据。
    /// </summary>
    public string BindPassword { get; set; } = string.Empty;

    /// <summary>
    /// 用户搜索过滤器模板，默认 (uid={0})；{0} 会替换为经过 DN/过滤转义的登录账号，可按目录实现改为 (sAMAccountName={0}) 等。
    /// </summary>
    public string UserSearchFilter { get; set; } = "(uid={0})";

    /// <summary>
    /// 用户 DN 模板（例如 uid={0},ou=Users,dc=example,dc=com）；未配置 BindDn 时用于把登录账号直接格式化为用户名 DN 进行绑定认证；与 BindDn 至少配置一项。
    /// </summary>
    public string UserDnTemplate { get; set; } = string.Empty;

    /// <summary>
    /// LDAP 认证通过但本地不存在同名账号时是否自动创建本地用户，默认 true；设为 false 时未绑定本地用户的 LDAP 账号将被拒绝登录。
    /// </summary>
    public bool AutoCreateUser { get; set; } = true;
}

/// <summary>
/// 钉钉通讯录集成配置（DingTalk 配置节）。
/// 启用且 AppKey、AppSecret 均已配置时，通讯录服务可获取钉钉部门与成员并同步到本地组织与用户；
/// BaseUrl 用于自定义钉钉开放平台 API 根地址。
/// </summary>
public class DingTalkSettings
{
    /// <summary>
    /// 是否启用钉钉通讯录集成，默认 false；关闭时状态查询显示未启用且通讯录拉取不可用。
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// 钉钉开放平台应用 AppKey；启用通讯录同步时必填，用于换取接口访问令牌。
    /// </summary>
    public string AppKey { get; set; } = string.Empty;

    /// <summary>
    /// 钉钉应用 AppSecret，与 AppKey 配套换取 access_token；属于敏感凭据，启用通讯录同步时必填。
    /// </summary>
    public string AppSecret { get; set; } = string.Empty;

    /// <summary>
    /// 钉钉开放平台 API 根地址，默认 https://oapi.dingtalk.com；请求部门与用户接口时拼接对应路径。
    /// </summary>
    public string BaseUrl { get; set; } = "https://oapi.dingtalk.com";
}

/// <summary>
/// 企业微信通讯录集成配置（WeCom 配置节）。
/// 启用且 CorpId、Secret 均已配置时，通讯录服务可获取企业微信部门与成员并同步到本地组织与用户；
/// AgentId 用于需要应用上下文的接口调用。
/// </summary>
public class WeComSettings
{
    /// <summary>
    /// 是否启用企业微信通讯录集成，默认 false；关闭时状态查询显示未启用且无法拉取企业微信通讯录。
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// 企业微信企业 ID（CorpId），标识要同步通讯录的目标企业；启用通讯录同步时必填。
    /// </summary>
    public string CorpId { get; set; } = string.Empty;

    /// <summary>
    /// 企业微信自建应用或通讯录同步 Secret，用于换取 access_token；属于敏感凭据，启用通讯录同步时必填。
    /// </summary>
    public string Secret { get; set; } = string.Empty;

    /// <summary>
    /// 企业微信应用 AgentId，标识自建应用；调用依赖应用上下文的接口时使用。
    /// </summary>
    public string AgentId { get; set; } = string.Empty;

    /// <summary>
    /// 企业微信 API 根地址，默认 https://qyapi.weixin.qq.com；请求令牌、部门和成员接口时拼接对应路径。
    /// </summary>
    public string BaseUrl { get; set; } = "https://qyapi.weixin.qq.com";
}

/// <summary>
/// 外部插件包运行时配置（Plugins 配置节）。
/// 控制插件压缩包安装解压根目录与单包大小上限，供插件运行时服务安装 zip 包、校验体积、加载与卸载插件使用。
/// </summary>
public class PluginsSettings
{
    /// <summary>
    /// 插件包安装根目录，默认 Data/plugins；每个插件按 {code}/{version} 解压到该目录下，相对路径在运行时按应用基目录解析。
    /// </summary>
    public string RootPath { get; set; } = "Data/plugins";

    /// <summary>
    /// 单个插件 zip 包原始大小上限，单位字节，默认 10485760（10 MB）；安装时用于 Base64 长度预检（2 倍）以及解压后总大小上限（4 倍）防护，避免压缩炸弹耗尽磁盘。
    /// </summary>
    public int MaxPackageBytes { get; set; } = 10485760;
}

/// <summary>
/// PDF 渲染配置（Pdf 配置节）。
/// 打印模板导出 PDF 时需要中文字体支持，本配置提供自定义字体文件路径；未配置或路径无效时渲染服务会尝试系统常见中文字体。
/// </summary>
public class PdfSettings
{
    /// <summary>
    /// TrueType/TrueType Collection 中文字体文件路径（如 .ttf 或 .ttc）；为空或文件不存在时服务自动尝试 Windows 常见中文字体（simhei、simsun、msyh）及 Linux 常见中文字体，均找不到时抛出业务异常提示配置该路径。
    /// </summary>
    public string FontPath { get; set; } = string.Empty;
}
