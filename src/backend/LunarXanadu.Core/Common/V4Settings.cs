// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Common/V4Settings.cs（核心领域模型、DTO、通用配置与抽象接口）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
namespace LunarXanadu.Core.Common;

/// <summary>
/// OAuthProviderSettings：配置项/扩展定义（src/backend/LunarXanadu.Core/Common/V4Settings.cs）
/// </summary>
public class OAuthProviderSettings
{
    /// <summary>
    /// Enabled 属性：已启用
    /// </summary>
    public bool Enabled { get; set; }
    /// <summary>
    /// ClientId 属性：客户端编号
    /// </summary>
    public string ClientId { get; set; } = string.Empty;
    /// <summary>
    /// ClientSecret 属性：客户端凭证
    /// </summary>
    public string ClientSecret { get; set; } = string.Empty;
    /// <summary>
    /// RedirectUri 属性：Redirect 链接
    /// </summary>
    public string RedirectUri { get; set; } = string.Empty;
    /// <summary>
    /// AuthorizeUrl 属性：授权链接
    /// </summary>
    public string AuthorizeUrl { get; set; } = string.Empty;
    /// <summary>
    /// TokenUrl 属性：令牌链接
    /// </summary>
    public string TokenUrl { get; set; } = string.Empty;
    /// <summary>
    /// UserInfoUrl 属性：用户信息链接
    /// </summary>
    public string UserInfoUrl { get; set; } = string.Empty;
    /// <summary>
    /// Scope 属性：范围
    /// </summary>
    public string Scope { get; set; } = "read:user";
}

/// <summary>
/// OAuthSettings：配置项/扩展定义（src/backend/LunarXanadu.Core/Common/V4Settings.cs）
/// </summary>
public class OAuthSettings
{
    /// <summary>
    /// Providers 属性：提供方
    /// </summary>
    public Dictionary<string, OAuthProviderSettings> Providers { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// RobotNotifySettings：配置项/扩展定义（src/backend/LunarXanadu.Core/Common/V4Settings.cs）
/// </summary>
public class RobotNotifySettings
{
    /// <summary>Log：模拟发送；Http：真实 Webhook 调用</summary>
    public string Mode { get; set; } = "Log";
    /// <summary>
    /// DingTalkWebhook 属性：DingTalkWebhook
    /// </summary>
    public string DingTalkWebhook { get; set; } = string.Empty;
    /// <summary>
    /// DingTalkSecret 属性：Ding Talk 凭证
    /// </summary>
    public string DingTalkSecret { get; set; } = string.Empty;
    /// <summary>
    /// WeComWebhook 属性：WeComWebhook
    /// </summary>
    public string WeComWebhook { get; set; } = string.Empty;
}

/// <summary>
/// WechatPaySettings：配置项/扩展定义（src/backend/LunarXanadu.Core/Common/V4Settings.cs）
/// </summary>
public class WechatPaySettings
{
    /// <summary>
    /// Enabled 属性：已启用
    /// </summary>
    public bool Enabled { get; set; } = true;
    /// <summary>
    /// Mode 属性：模式
    /// </summary>
    public string Mode { get; set; } = "Mock";
    /// <summary>
    /// AppId 属性：应用编号
    /// </summary>
    public string AppId { get; set; } = string.Empty;
    /// <summary>
    /// MchId 属性：Mch 编号
    /// </summary>
    public string MchId { get; set; } = string.Empty;
    /// <summary>
    /// SerialNo 属性：SerialNo
    /// </summary>
    public string SerialNo { get; set; } = string.Empty;
    /// <summary>
    /// PrivateKeyPem 属性：Private 密钥 Pem
    /// </summary>
    public string PrivateKeyPem { get; set; } = string.Empty;
    /// <summary>
    /// ApiV3Key 属性：接口 V3 密钥
    /// </summary>
    public string ApiV3Key { get; set; } = string.Empty;
    /// <summary>
    /// PlatformPublicKeyPem 属性：Platform Public 密钥 Pem
    /// </summary>
    public string PlatformPublicKeyPem { get; set; } = string.Empty;
    /// <summary>
    /// NotifyUrl 属性：通知链接
    /// </summary>
    public string NotifyUrl { get; set; } = string.Empty;
    /// <summary>
    /// Gateway 属性：Gateway
    /// </summary>
    public string Gateway { get; set; } = "https://api.mch.weixin.qq.com";
}

/// <summary>
/// AlipaySettings：配置项/扩展定义（src/backend/LunarXanadu.Core/Common/V4Settings.cs）
/// </summary>
public class AlipaySettings
{
    /// <summary>
    /// Enabled 属性：已启用
    /// </summary>
    public bool Enabled { get; set; } = true;
    /// <summary>
    /// Mode 属性：模式
    /// </summary>
    public string Mode { get; set; } = "Mock";
    /// <summary>
    /// AppId 属性：应用编号
    /// </summary>
    public string AppId { get; set; } = string.Empty;
    /// <summary>
    /// PrivateKeyPem 属性：Private 密钥 Pem
    /// </summary>
    public string PrivateKeyPem { get; set; } = string.Empty;
    /// <summary>
    /// AlipayPublicKeyPem 属性：支付宝 Public 密钥 Pem
    /// </summary>
    public string AlipayPublicKeyPem { get; set; } = string.Empty;
    /// <summary>
    /// NotifyUrl 属性：通知链接
    /// </summary>
    public string NotifyUrl { get; set; } = string.Empty;
    /// <summary>
    /// Gateway 属性：Gateway
    /// </summary>
    public string Gateway { get; set; } = "https://openapi.alipay.com/gateway.do";
}

/// <summary>
/// PaymentSettings：配置项/扩展定义（src/backend/LunarXanadu.Core/Common/V4Settings.cs）
/// </summary>
public class PaymentSettings
{
    /// <summary>
    /// Wechat 属性：微信
    /// </summary>
    public WechatPaySettings Wechat { get; set; } = new();
    /// <summary>
    /// Alipay 属性：支付宝
    /// </summary>
    public AlipaySettings Alipay { get; set; } = new();
}

/// <summary>
/// WeChatSettings：配置项/扩展定义（src/backend/LunarXanadu.Core/Common/V4Settings.cs）
/// </summary>
public class WeChatSettings
{
    /// <summary>
    /// Enabled 属性：已启用
    /// </summary>
    public bool Enabled { get; set; } = true;
    /// <summary>
    /// Mode 属性：模式
    /// </summary>
    public string Mode { get; set; } = "Mock";
    /// <summary>
    /// AppId 属性：应用编号
    /// </summary>
    public string AppId { get; set; } = string.Empty;
    /// <summary>
    /// AppSecret 属性：应用凭证
    /// </summary>
    public string AppSecret { get; set; } = string.Empty;
    /// <summary>
    /// Token 属性：令牌
    /// </summary>
    public string Token { get; set; } = "lunarxanadu";
}

/// <summary>
/// MqttSettings：配置项/扩展定义（src/backend/LunarXanadu.Core/Common/V4Settings.cs）
/// </summary>
public class MqttSettings
{
    /// <summary>
    /// Enabled 属性：已启用
    /// </summary>
    public bool Enabled { get; set; } = true;
    /// <summary>
    /// Mode 属性：模式
    /// </summary>
    public string Mode { get; set; } = "Log";
    /// <summary>
    /// Host 属性：主机
    /// </summary>
    public string Host { get; set; } = "localhost";
    /// <summary>
    /// Port 属性：端口
    /// </summary>
    public int Port { get; set; } = 1883;
    /// <summary>
    /// ClientId 属性：客户端编号
    /// </summary>
    public string ClientId { get; set; } = "lunarxanadu";
    /// <summary>
    /// Username 属性：Username
    /// </summary>
    public string Username { get; set; } = string.Empty;
    /// <summary>
    /// Password 属性：密码
    /// </summary>
    public string Password { get; set; } = string.Empty;
    /// <summary>
    /// PublishTopic 属性：发布 Topic
    /// </summary>
    public string PublishTopic { get; set; } = "lunarxanadu/events";
    /// <summary>
    /// SubscribeTopic 属性：订阅 Topic
    /// </summary>
    public string SubscribeTopic { get; set; } = "lunarxanadu/inbox";
}

/// <summary>
/// K3CloudSettings：配置项/扩展定义（src/backend/LunarXanadu.Core/Common/V4Settings.cs）
/// </summary>
public class K3CloudSettings
{
    /// <summary>
    /// Enabled 属性：已启用
    /// </summary>
    public bool Enabled { get; set; } = true;
    /// <summary>
    /// Mode 属性：模式
    /// </summary>
    public string Mode { get; set; } = "Mock";
    /// <summary>
    /// BaseUrl 属性：基础链接
    /// </summary>
    public string BaseUrl { get; set; } = string.Empty;
    /// <summary>
    /// AcctId 属性：Acct 编号
    /// </summary>
    public string AcctId { get; set; } = string.Empty;
    /// <summary>
    /// UserName 属性：用户名称
    /// </summary>
    public string UserName { get; set; } = string.Empty;
    /// <summary>
    /// Password 属性：密码
    /// </summary>
    public string Password { get; set; } = string.Empty;
    /// <summary>
    /// AppId 属性：应用编号
    /// </summary>
    public string AppId { get; set; } = string.Empty;
    /// <summary>
    /// AppSecret 属性：应用凭证
    /// </summary>
    public string AppSecret { get; set; } = string.Empty;
    /// <summary>
    /// Lcid 属性：Lcid
    /// </summary>
    public int Lcid { get; set; } = 2052;
}

/// <summary>
/// ReZeroSettings：配置项/扩展定义（src/backend/LunarXanadu.Core/Common/V4Settings.cs）
/// </summary>
public class ReZeroSettings
{
    /// <summary>
    /// Enabled 属性：已启用
    /// </summary>
    public bool Enabled { get; set; } = true;
    /// <summary>
    /// Mode 属性：模式
    /// </summary>
    public string Mode { get; set; } = "Mock";
    /// <summary>
    /// BaseUrl 属性：基础链接
    /// </summary>
    public string BaseUrl { get; set; } = string.Empty;
    /// <summary>
    /// ApiKey 属性：接口密钥
    /// </summary>
    public string ApiKey { get; set; } = string.Empty;
    /// <summary>
    /// ListPath 属性：列表路径
    /// </summary>
    public string ListPath { get; set; } = "/api/reports";
    /// <summary>
    /// RenderPath 属性：渲染路径
    /// </summary>
    public string RenderPath { get; set; } = "/api/reports/render";
}

/// <summary>
/// ShardingSettings：配置项/扩展定义（src/backend/LunarXanadu.Core/Common/V4Settings.cs）
/// </summary>
public class ShardingSettings
{
    /// <summary>
    /// Enabled 属性：已启用
    /// </summary>
    public bool Enabled { get; set; }
}

/// <summary>
/// QrLoginSettings：配置项/扩展定义（src/backend/LunarXanadu.Core/Common/V4Settings.cs）
/// </summary>
public class QrLoginSettings
{
    /// <summary>扫码登录二维码内容的前端地址前缀，如 http://localhost:5173/qr-confirm</summary>
    public string ConfirmBaseUrl { get; set; } = "http://localhost:5173/qr-confirm";
    /// <summary>
    /// ExpireSeconds 属性：过期 Seconds
    /// </summary>
    public int ExpireSeconds { get; set; } = 180;
}

/// <summary>
/// SmsSettings：配置项/扩展定义（src/backend/LunarXanadu.Core/Common/V4Settings.cs）
/// </summary>
public class SmsSettings
{
    /// <summary>Log：记录日志；Http：自定义 HTTP 网关；Aliyun：阿里云短信；Tencent：腾讯云短信</summary>
    public string Mode { get; set; } = "Log";
    /// <summary>
    /// HttpUrl 属性：http 链接
    /// </summary>
    public string HttpUrl { get; set; } = string.Empty;
    /// <summary>
    /// ApiKey 属性：接口密钥
    /// </summary>
    public string ApiKey { get; set; } = string.Empty;
    /// <summary>
    /// Signature 属性：Signature
    /// </summary>
    public string Signature { get; set; } = "LunarXanadu";
    /// <summary>
    /// Endpoint 属性：Endpoint
    /// </summary>
    public string Endpoint { get; set; } = string.Empty;
    /// <summary>
    /// Region 属性：Region
    /// </summary>
    public string Region { get; set; } = "cn-hangzhou";
    /// <summary>
    /// AccessKeyId 属性：Access 密钥编号
    /// </summary>
    public string AccessKeyId { get; set; } = string.Empty;
    /// <summary>
    /// AccessKeySecret 属性：Access 密钥凭证
    /// </summary>
    public string AccessKeySecret { get; set; } = string.Empty;
    /// <summary>
    /// SecretId 属性：凭证编号
    /// </summary>
    public string SecretId { get; set; } = string.Empty;
    /// <summary>
    /// SecretKey 属性：凭证密钥
    /// </summary>
    public string SecretKey { get; set; } = string.Empty;
    /// <summary>
    /// SdkAppId 属性：Sdk 应用编号
    /// </summary>
    public string SdkAppId { get; set; } = string.Empty;
    /// <summary>
    /// SignName 属性：签名名称
    /// </summary>
    public string SignName { get; set; } = "LunarXanadu";
    /// <summary>
    /// TemplateCode 属性：模板编码
    /// </summary>
    public string TemplateCode { get; set; } = string.Empty;
    /// <summary>
    /// TemplateId 属性：模板编号
    /// </summary>
    public string TemplateId { get; set; } = string.Empty;
}
