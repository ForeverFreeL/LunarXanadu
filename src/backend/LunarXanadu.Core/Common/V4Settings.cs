// ------------------------------------------------------------
// 文件说明：V4 扩展能力与第三方集成配置模型（Core 通用层）。
// 主要职责：绑定 OAuth、机器人与支付、微信登录、MQTT、金蝶 K3Cloud、ReZero 报表、分表、扫码登录与短信等配置节，
//           为第三方登录、消息通知、支付下单、物联网消息、ERP/报表集成和短信发送提供强类型参数与开关。
// ------------------------------------------------------------
namespace LunarXanadu.Core.Common;

/// <summary>
/// 单个第三方 OAuth 提供方的授权码登录配置。
/// 定义提供方启用开关、客户端凭据、授权/令牌/用户信息端点、回调地址与请求范围；
/// OAuthService 使用这些参数生成授权跳转地址、用授权码换取访问令牌并拉取用户信息完成本地绑定登录。
/// </summary>
public class OAuthProviderSettings
{
    /// <summary>
    /// 是否启用该 OAuth 提供方；只有 Enabled 为 true 且已配置 ClientId 的提供方才在登录页显示并允许发起授权。
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// 在第三方开放平台注册的应用客户端 ID（ClientId），用于授权请求与换取访问令牌。
    /// </summary>
    public string ClientId { get; set; } = string.Empty;

    /// <summary>
    /// 第三方 OAuth 客户端密钥（ClientSecret），用于授权码换取 access_token；属于敏感凭据，应通过安全配置注入。
    /// </summary>
    public string ClientSecret { get; set; } = string.Empty;

    /// <summary>
    /// OAuth 授权回调地址（RedirectUri），必须与在第三方平台登记的回调地址完全一致，授权码会回传到此地址。
    /// </summary>
    public string RedirectUri { get; set; } = string.Empty;

    /// <summary>
    /// 第三方授权页面地址（AuthorizeUrl），登录服务会在其后拼接 response_type、client_id、redirect_uri、state 与 scope 等查询参数。
    /// </summary>
    public string AuthorizeUrl { get; set; } = string.Empty;

    /// <summary>
    /// 第三方令牌端点地址（TokenUrl），用于提交授权码和客户端凭据换取 access_token。
    /// </summary>
    public string TokenUrl { get; set; } = string.Empty;

    /// <summary>
    /// 第三方用户信息端点地址（UserInfoUrl），用于携带 access_token 拉取 openId、昵称与头像等信息。
    /// </summary>
    public string UserInfoUrl { get; set; } = string.Empty;

    /// <summary>
    /// 请求的 OAuth 授权范围（scope 字符串，多个范围通常以空格分隔），默认 read:user，决定可读取的用户信息字段。
    /// </summary>
    public string Scope { get; set; } = "read:user";
}

/// <summary>
/// 第三方 OAuth 授权码登录配置集合（OAuth 配置节）。
/// 字典键为提供方标识（如 github、gitee 等，查询与展示时按配置统一处理大小写），值为该提供方的端点与客户端参数；
/// OAuthService 按提供方名称读取对应配置并驱动授权、回调与本地用户绑定流程。
/// </summary>
public class OAuthSettings
{
    /// <summary>
    /// 提供方名称到 OAuth 提供方配置的映射，默认使用忽略大小写的键比较器；键作为登录接口中的 provider 标识与本地绑定来源。
    /// </summary>
    public Dictionary<string, OAuthProviderSettings> Providers { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// 钉钉与企业微信群机器人通知配置（RobotNotify 配置节）。
/// Mode 为 Log 时仅模拟发送并返回成功；Mode 为 Http 时按渠道向对应 Webhook 发送文本消息，
/// 钉钉配置加签密钥时会附加时间戳与 HMAC-SHA256 签名参数。
/// </summary>
public class RobotNotifySettings
{
    /// <summary>
    /// 机器人消息发送模式：Log 模拟发送（默认，不访问外部网络）；Http 向真实 Webhook 地址发起 POST 调用；其他值按 Log 处理。
    /// </summary>
    public string Mode { get; set; } = "Log";

    /// <summary>
    /// 钉钉群机器人 Webhook 完整地址（含 access_token）；Http 模式发送钉钉消息时必填。
    /// </summary>
    public string DingTalkWebhook { get; set; } = string.Empty;

    /// <summary>
    /// 钉钉群机器人加签密钥（可选）；配置后发送请求会在 Webhook 地址后追加 timestamp 与 sign 参数以通过机器人安全校验。
    /// </summary>
    public string DingTalkSecret { get; set; } = string.Empty;

    /// <summary>
    /// 企业微信群机器人 Webhook 完整地址；Http 模式发送企业微信消息时必填。
    /// </summary>
    public string WeComWebhook { get; set; } = string.Empty;
}

/// <summary>
/// 微信支付渠道配置（Payment:Wechat 子节）。
/// Mode 为 Mock 时返回模拟支付参数不访问微信；Mode 为 Real 时使用 AppId、商户号、证书序列号与商户私钥签名调用微信支付 V3 Native 下单，
/// 并用 APIv3 密钥解密回调、用平台公钥校验回调签名。
/// </summary>
public class WechatPaySettings
{
    /// <summary>
    /// 是否启用微信支付渠道，默认 true；关闭后创建微信支付订单会提示渠道未启用。
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// 运行模式：Mock（默认）返回模拟支付参数；Real 使用真实商户配置请求微信支付 V3 接口；其他值按 Mock 处理。
    /// </summary>
    public string Mode { get; set; } = "Mock";

    /// <summary>
    /// 微信支付绑定的应用 AppID（如小程序、公众号或开放平台应用标识），Real 模式必填。
    /// </summary>
    public string AppId { get; set; } = string.Empty;

    /// <summary>
    /// 微信支付商户号（MchId），Real 模式下单与签名头中标识商户身份，必填。
    /// </summary>
    public string MchId { get; set; } = string.Empty;

    /// <summary>
    /// 商户 API 证书序列号（SerialNo），Real 模式写入 Authorization 签名头以标识使用的商户证书。
    /// </summary>
    public string SerialNo { get; set; } = string.Empty;

    /// <summary>
    /// 商户 API 证书私钥 PEM 文本，用于微信支付 V3 请求的 RSA-SHA256 签名；属于敏感凭据，需安全保存。
    /// </summary>
    public string PrivateKeyPem { get; set; } = string.Empty;

    /// <summary>
    /// 微信支付 APIv3 密钥（32 字节），用于 AES-256-GCM 解密支付回调通知中的密文；属于敏感凭据。
    /// </summary>
    public string ApiV3Key { get; set; } = string.Empty;

    /// <summary>
    /// 微信支付平台公钥/平台证书 PEM 文本，用于验证支付回调签名与通知密文来源的真实性。
    /// </summary>
    public string PlatformPublicKeyPem { get; set; } = string.Empty;

    /// <summary>
    /// 支付结果异步通知回调地址，需为微信支付可访问的 HTTPS 地址并在商户平台配置；留空时下单请求不传该字段。
    /// </summary>
    public string NotifyUrl { get; set; } = string.Empty;

    /// <summary>
    /// 微信支付 API 网关根地址，默认 https://api.mch.weixin.qq.com；通常无需修改，仅测试或代理场景调整。
    /// </summary>
    public string Gateway { get; set; } = "https://api.mch.weixin.qq.com";
}

/// <summary>
/// 支付宝渠道配置（Payment:Alipay 子节）。
/// Mode 为 Mock 时返回模拟支付参数；Mode 为 Real 时使用 AppId 与应用私钥做 RSA2 签名调用支付宝预下单接口，
/// 并使用支付宝公钥校验异步通知签名。
/// </summary>
public class AlipaySettings
{
    /// <summary>
    /// 是否启用支付宝渠道，默认 true；关闭后创建支付宝订单会提示渠道未启用。
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// 运行模式：Mock（默认）返回模拟支付参数；Real 使用真实应用配置向支付宝网关发起请求并校验回调；其他值按 Mock 处理。
    /// </summary>
    public string Mode { get; set; } = "Mock";

    /// <summary>
    /// 支付宝开放平台应用 AppID，Real 模式必填。
    /// </summary>
    public string AppId { get; set; } = string.Empty;

    /// <summary>
    /// 应用 RSA2 私钥 PEM 文本，用于支付宝请求参数签名；属于敏感凭据，Real 模式必填。
    /// </summary>
    public string PrivateKeyPem { get; set; } = string.Empty;

    /// <summary>
    /// 支付宝公钥 PEM 文本，用于验证支付宝异步通知签名；Real 模式处理回调时必填。
    /// </summary>
    public string AlipayPublicKeyPem { get; set; } = string.Empty;

    /// <summary>
    /// 支付结果异步通知地址（notify_url），可选；配置后会随预下单请求发送给支付宝，用于接收支付结果回调。
    /// </summary>
    public string NotifyUrl { get; set; } = string.Empty;

    /// <summary>
    /// 支付宝开放平台网关地址，默认 https://openapi.alipay.com/gateway.do；请求参数会以查询串形式拼接到该地址。
    /// </summary>
    public string Gateway { get; set; } = "https://openapi.alipay.com/gateway.do";
}

/// <summary>
/// 支付渠道配置聚合（Payment 配置节）。
/// 同时持有微信支付与支付宝两组独立渠道配置，PaymentService 按订单渠道选择对应配置并判断启用状态、运行模式与凭据完整性。
/// </summary>
public class PaymentSettings
{
    /// <summary>
    /// 微信支付渠道配置，包含开关、Mock/Real 模式、商户凭据、回调地址与 API 网关。
    /// </summary>
    public WechatPaySettings Wechat { get; set; } = new();

    /// <summary>
    /// 支付宝渠道配置，包含开关、Mock/Real 模式、应用私钥、支付宝公钥、回调地址与网关。
    /// </summary>
    public AlipaySettings Alipay { get; set; } = new();
}

/// <summary>
/// 微信登录与公众号接入配置（WeChat 配置节）。
/// 微信小程序登录按 Mode 决定调用真实微信 jscode2session 还是生成模拟 openid，再复用第三方登录完成绑定与令牌签发；
/// Token 用于微信公众号服务器接入时的 SHA1 签名校验。
/// </summary>
public class WeChatSettings
{
    /// <summary>
    /// 是否启用微信登录，默认 true；关闭后登录接口提示微信登录未启用。
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// 微信登录模式：Mock（默认，不访问微信服务器、由登录 code 派生稳定模拟 openid）或 Real（调用微信 jscode2session 换取真实 openid，需配置 AppId 与 AppSecret）。
    /// </summary>
    public string Mode { get; set; } = "Mock";

    /// <summary>
    /// 微信应用或小程序 AppID，Real 模式调用微信接口时必填。
    /// </summary>
    public string AppId { get; set; } = string.Empty;

    /// <summary>
    /// 微信应用或小程序 AppSecret，Real 模式换取 openid 时必填；属于敏感凭据。
    /// </summary>
    public string AppSecret { get; set; } = string.Empty;

    /// <summary>
    /// 微信公众号服务器接入校验令牌（Token），默认 lunarxanadu；用于与 timestamp、nonce 排序后计算 SHA1 签名并校验微信服务器请求。
    /// </summary>
    public string Token { get; set; } = "lunarxanadu";
}

/// <summary>
/// MQTT 集成配置（Mqtt 配置节）。
/// 用于向 MQTT Broker 发布事件以及在后台订阅主题接收消息；Mode 为 Real 时通过 TCP 执行 MQTT 3.1.1 连接、发布与订阅，
/// Mode 为 Log 时只做模拟发布并写入领域事件记录，不连接 Broker。
/// </summary>
public class MqttSettings
{
    /// <summary>
    /// 是否启用 MQTT 集成，默认 true；关闭后发布接口拒绝调用，订阅后台服务不会连接 Broker。
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// 运行模式：Log（默认，仅模拟发布并记录事件）或 Real（真实连接 MQTT Broker 收发消息）；其他值按 Log 处理。
    /// </summary>
    public string Mode { get; set; } = "Log";

    /// <summary>
    /// MQTT Broker 主机名或 IP 地址，默认 localhost；Real 模式必填。
    /// </summary>
    public string Host { get; set; } = "localhost";

    /// <summary>
    /// MQTT Broker TCP 端口，默认 1883；当前实现按明文 TCP 连接，若使用 8883 等 TLS 端口需由外部代理或网络层提供加密。
    /// </summary>
    public int Port { get; set; } = 1883;

    /// <summary>
    /// MQTT 客户端标识（ClientId），默认 lunarxanadu；同一 Broker 上多个实例应避免使用相同 ClientId，否则可能互相踢下线。
    /// </summary>
    public string ClientId { get; set; } = "lunarxanadu";

    /// <summary>
    /// MQTT CONNECT 用户名，留空表示不发送用户名（是否允许匿名取决于 Broker 配置）。
    /// </summary>
    public string Username { get; set; } = string.Empty;

    /// <summary>
    /// MQTT CONNECT 密码，与 Username 配套使用；属于敏感凭据。
    /// </summary>
    public string Password { get; set; } = string.Empty;

    /// <summary>
    /// 默认发布主题，默认 lunarxanadu/events；发布请求未显式指定主题时使用。
    /// </summary>
    public string PublishTopic { get; set; } = "lunarxanadu/events";

    /// <summary>
    /// 后台消费者订阅的主题，默认 lunarxanadu/inbox；未启用 Real 模式或主题为空时不建立订阅连接。
    /// </summary>
    public string SubscribeTopic { get; set; } = "lunarxanadu/inbox";
}

/// <summary>
/// 金蝶 K3Cloud WebAPI 集成配置（K3Cloud 配置节）。
/// Mode 为 Mock 时返回模拟调用结果；Mode 为 Real 时先调用 ValidateUser 登录获取会话 Cookie，
/// 再按服务名调用 K3Cloud 业务服务接口，支持账套、语言区域与第三方应用授权参数。
/// </summary>
public class K3CloudSettings
{
    /// <summary>
    /// 是否启用 K3Cloud 集成，默认 true；关闭后连接测试与业务服务调用均提示未启用。
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// 运行模式：Mock（默认，返回模拟结果不访问金蝶）或 Real（真实登录并调用 K3Cloud WebAPI）；其他值按 Mock 处理。
    /// </summary>
    public string Mode { get; set; } = "Mock";

    /// <summary>
    /// K3Cloud 站点根地址（如 http://host:port），Real 模式会在其后拼接 /k3cloud/... 接口路径。
    /// </summary>
    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>
    /// K3Cloud 账套 ID（acctID），登录验证时指定要连接的业务账套。
    /// </summary>
    public string AcctId { get; set; } = string.Empty;

    /// <summary>
    /// K3Cloud 登录用户名，Real 模式验证登录时必填。
    /// </summary>
    public string UserName { get; set; } = string.Empty;

    /// <summary>
    /// K3Cloud 登录密码，Real 模式验证登录时必填；属于敏感凭据。
    /// </summary>
    public string Password { get; set; } = string.Empty;

    /// <summary>
    /// 第三方系统接入应用 AppId（可选），登录请求会携带 appId 用于第三方授权；留空则不发送该字段。
    /// </summary>
    public string AppId { get; set; } = string.Empty;

    /// <summary>
    /// 第三方系统接入应用 AppSecret（可选），与 AppId 配套用于 K3Cloud 第三方登录授权；属于敏感凭据。
    /// </summary>
    public string AppSecret { get; set; } = string.Empty;

    /// <summary>
    /// K3Cloud 登录语言区域 ID（LCID），默认 2052（简体中文）；影响接口返回消息的语言与区域格式。
    /// </summary>
    public int Lcid { get; set; } = 2052;
}

/// <summary>
/// ReZero 报表系统集成配置（ReZero 配置节）。
/// Mode 为 Mock 时返回内置模拟报表列表；Mode 为 Real 时以 Bearer API Key 调用报表列表与渲染路径，
/// 用于在系统中嵌入外部报表能力。
/// </summary>
public class ReZeroSettings
{
    /// <summary>
    /// 是否启用 ReZero 报表集成，默认 true；关闭后报表列表与渲染接口提示未启用。
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// 运行模式：Mock（默认，返回模拟报表数据）或 Real（请求真实 ReZero 服务）；其他值按 Mock 处理。
    /// </summary>
    public string Mode { get; set; } = "Mock";

    /// <summary>
    /// ReZero 服务根地址，Real 模式必填；列表与渲染路径会拼接在该地址之后。
    /// </summary>
    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>
    /// 调用 ReZero 接口的 API 密钥，Real 模式通过 Authorization: Bearer 请求头携带；属于敏感凭据。
    /// </summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>
    /// 获取报表列表的相对路径，默认 /api/reports，拼接在 BaseUrl 之后。
    /// </summary>
    public string ListPath { get; set; } = "/api/reports";

    /// <summary>
    /// 报表渲染或数据查询的相对路径，默认 /api/reports/render，拼接在 BaseUrl 之后。
    /// </summary>
    public string RenderPath { get; set; } = "/api/reports/render";
}

/// <summary>
/// 领域事件分表配置（Sharding 配置节）。
/// 开启后领域事件记录按发生月份路由到 sys_domain_event_yyyyMM 分表并自动建表，关闭时统一写入主表 sys_domain_event。
/// </summary>
public class ShardingSettings
{
    /// <summary>
    /// 是否启用领域事件按月水平分表，默认 false；开启后读写与失败状态回写都会路由到对应月份表，需允许应用执行自动建表 DDL。
    /// </summary>
    public bool Enabled { get; set; }
}

/// <summary>
/// 扫码登录配置（QrLogin 配置节）。
/// ConfirmBaseUrl 决定二维码内容指向的前端确认页地址，ExpireSeconds 控制二维码业务有效期；
/// 登录服务会限制有效期在 30 至 900 秒之间，并在缓存中额外保留 30 秒用于轮询识别过期状态。
/// </summary>
public class QrLoginSettings
{
    /// <summary>
    /// 扫码登录二维码内容的前端确认页地址前缀，默认 http://localhost:5173/qr-confirm；生成二维码时自动追加 ticket 参数（已有查询串时使用 &amp; 连接）。
    /// </summary>
    public string ConfirmBaseUrl { get; set; } = "http://localhost:5173/qr-confirm";

    /// <summary>
    /// 扫码登录二维码的业务有效期，单位秒，默认 180；非法值回退 180 并被钳制在 30-900 秒之间。
    /// </summary>
    public int ExpireSeconds { get; set; } = 180;
}

/// <summary>
/// 短信服务配置（Sms 配置节）。
/// Mode 选择 Log、自定义 HTTP、阿里云或腾讯云发送通道；不同通道分别使用 HttpUrl/ApiKey、阿里云 AccessKey/模板、
/// 腾讯云 SecretId/SecretKey/SdkAppId/模板等参数，发送记录会写入短信日志表。
/// </summary>
public class SmsSettings
{
    /// <summary>
    /// 发送模式：Log（默认，只写日志模拟发送）、Http（向自定义 HttpUrl 发送 JSON）、Aliyun（阿里云短信 API）或 Tencent（腾讯云短信 API）；其他值发送时报错。
    /// </summary>
    public string Mode { get; set; } = "Log";

    /// <summary>
    /// 自定义 HTTP 短信网关地址，Mode 为 Http 时必填；请求以 JSON 提交 phone、templateCode、content 与 signature 字段。
    /// </summary>
    public string HttpUrl { get; set; } = string.Empty;

    /// <summary>
    /// 自定义 HTTP 短信网关的 API 访问令牌，Mode 为 Http 时通过 Bearer Authorization 请求头发送，可选；属于敏感凭据。
    /// </summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>
    /// 短信签名文本，默认 LunarXanadu；用于 Log/Http 内容前缀，也作为阿里云、腾讯云未配置 SignName 时的兜底签名。
    /// </summary>
    public string Signature { get; set; } = "LunarXanadu";

    /// <summary>
    /// 云短信 API 端点；阿里云留空默认 https://dysmsapi.aliyuncs.com/，腾讯云留空默认 https://sms.tencentcloudapi.com；Mode 为 Http 时不使用本字段。
    /// </summary>
    public string Endpoint { get; set; } = string.Empty;

    /// <summary>
    /// 云短信服务区域 ID；阿里云回退默认 cn-hangzhou，腾讯云回退默认 ap-guangzhou。
    /// </summary>
    public string Region { get; set; } = "cn-hangzhou";

    /// <summary>
    /// 阿里云 AccessKey ID，Mode 为 Aliyun 时必填，用于标识调用身份。
    /// </summary>
    public string AccessKeyId { get; set; } = string.Empty;

    /// <summary>
    /// 阿里云 AccessKey Secret，Mode 为 Aliyun 时必填，用于计算请求 HMAC-SHA1 签名；属于敏感凭据。
    /// </summary>
    public string AccessKeySecret { get; set; } = string.Empty;

    /// <summary>
    /// 腾讯云 API SecretId，Mode 为 Tencent 时必填，用于标识调用身份。
    /// </summary>
    public string SecretId { get; set; } = string.Empty;

    /// <summary>
    /// 腾讯云 API SecretKey，Mode 为 Tencent 时必填，用于计算 TC3-HMAC-SHA256 签名；属于敏感凭据。
    /// </summary>
    public string SecretKey { get; set; } = string.Empty;

    /// <summary>
    /// 腾讯云短信应用 SDK AppID，Mode 为 Tencent 时必填，用于标识短信应用。
    /// </summary>
    public string SdkAppId { get; set; } = string.Empty;

    /// <summary>
    /// 短信签名名称，默认 LunarXanadu；为空时回退使用 Signature，阿里云与腾讯云要求该签名为已审核通过的签名。
    /// </summary>
    public string SignName { get; set; } = "LunarXanadu";

    /// <summary>
    /// 默认短信模板编码；阿里云模式在请求未传模板编码时使用（如 SMS_xxx），腾讯云模式请使用 TemplateId。
    /// </summary>
    public string TemplateCode { get; set; } = string.Empty;

    /// <summary>
    /// 腾讯云短信默认模板 ID；腾讯云模式在请求未传模板编码时使用。
    /// </summary>
    public string TemplateId { get; set; } = string.Empty;
}
