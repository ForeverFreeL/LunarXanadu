// ------------------------------------------------------------
// 系统管理 · V4 扩展能力 DTO（V4Dtos.cs）
// 包含短信管理（发送日志查询、通道配置、短信发送）、机器人通知（钉钉/企业微信测试）、
// 第三方 OAuth 登录（提供方列表与授权链接）以及 TOTP 两步验证（绑定密钥与动态码校验）模型，
// 分别供 api/system/sms、api/system/robots、api/auth/oauth、api/auth/totp 相关接口和
// SmsService、RobotNotifyService、OAuthService、TotpService 使用。
// ------------------------------------------------------------
using System.ComponentModel.DataAnnotations;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Core.Dtos;

/// <summary>
/// 短信发送日志分页查询条件（GET api/system/sms）。继承 PagedQuery 的分页与 Keyword 能力，
/// Keyword 会模糊匹配手机号、短信内容或模板编码，并可按发送状态筛选；结果按主键倒序返回。
/// </summary>
public class SmsLogQuery : PagedQuery
{
    /// <summary>
    /// 按发送状态精确筛选：0 未成功（发送失败或尚未外发），1 发送成功；为空时不过滤。
    /// </summary>
    public int? Status { get; set; }
}

/// <summary>
/// 短信发送日志响应模型，用于短信发送记录分页查询（GET api/system/sms）以及发送成功后的结果回显（POST api/system/sms/send）。
/// 记录手机号、模板编码、带签名的正文、实际通道、发送状态、失败原因和发送时间；开启隐私脱敏时列表中的 Phone 会返回掩码值。
/// </summary>
public class SmsLogDto
{
    /// <summary>
    /// 短信日志主键编号（SysSmsLog.Id），用于唯一标识一条发送记录。
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// 接收短信的手机号，为 6-20 位纯数字；列表查询在开启隐私脱敏配置时会按手机号脱敏规则返回掩码值。
    /// </summary>
    public string Phone { get; set; } = string.Empty;
    /// <summary>
    /// 发送时使用的模板编码，可为空；阿里云短信为 SMS_ 开头的模板编号，腾讯云为模板 ID，HTTP 网关按配置透传。
    /// </summary>
    public string? TemplateCode { get; set; }
    /// <summary>
    /// 实际发送的短信正文，已拼接短信签名（格式为“签名：正文”）；保存时去除正文首尾空白。
    /// </summary>
    public string Content { get; set; } = string.Empty;
    /// <summary>
    /// 实际使用的发送通道模式：log（仅记录日志不外发）、http（自定义 HTTP 网关）、aliyun（阿里云短信）、tencent（腾讯云短信）。
    /// </summary>
    public string Provider { get; set; } = string.Empty;
    /// <summary>
    /// 发送结果状态：0 未成功（发送失败或等待结果），1 发送成功；失败原因记录在 Error 字段。
    /// </summary>
    public int Status { get; set; }
    /// <summary>
    /// 发送失败时的错误信息，最长截断为 1000 个字符；发送成功时为 null。
    /// </summary>
    public string? Error { get; set; }
    /// <summary>
    /// 发送成功时间，由服务端在通道返回成功或 log 模式落库后写入；发送失败时为 null。
    /// </summary>
    public DateTime? SentTime { get; set; }
    /// <summary>
    /// 发起该条短信发送的操作人账号，由当前登录用户上下文写入，同时作为记录的创建人用于审计。
    /// </summary>
    public string CreateBy { get; set; } = string.Empty;
    /// <summary>
    /// 短信日志记录创建时间，由服务端写入。
    /// </summary>
    public DateTime CreateTime { get; set; }
}

/// <summary>
/// 短信通道配置摘要响应模型（GET api/system/sms/config）。只返回归一化后的运行模式、HTTP 网关地址与签名，
/// 不返回 AccessKey、Secret、SdkAppId 等任何敏感凭据，供前端展示当前通道类型。
/// </summary>
public class SmsConfigDto
{
    /// <summary>
    /// 归一化后的短信发送模式（小写）：log、http、aliyun 或 tencent；未配置或无法识别时回退为 log。
    /// </summary>
    public string Mode { get; set; } = "Log";
    /// <summary>
    /// HTTP 网关地址，仅 Mode=http 时用于向第三方短信网关 POST 发送；其他模式可为空字符串。
    /// </summary>
    public string HttpUrl { get; set; } = string.Empty;
    /// <summary>
    /// 短信签名，发送时拼接在正文前；未配置专用 SignName 时作为阿里云/腾讯云签名使用的回退值，默认 LunarXanadu。
    /// </summary>
    public string Signature { get; set; } = "LunarXanadu";
}

/// <summary>
/// 发送短信请求体（POST api/system/sms/send）。服务端先以未成功状态写入 SysSmsLog，再按配置模式调用对应通道；
/// 成功时置状态为 1 并记录发送时间，失败时保存错误信息并抛出业务异常。需要 Sms.Send 权限。
/// </summary>
public class SendSmsRequest
{
    /// <summary>
    /// 接收短信的手机号，必填，需匹配 ^\d{6,20}$（6-20 位纯数字）；保存时会去除首尾空白。
    /// </summary>
    [Required(ErrorMessage = "手机号不能为空")]
    [RegularExpression(@"^\d{6,20}$", ErrorMessage = "手机号格式不正确")]
    public string Phone { get; set; } = string.Empty;
    /// <summary>
    /// 可选模板编码，长度不超过 64 个字符；阿里云/腾讯云在未传时回退配置中的默认模板编码，HTTP 网关会原样透传。
    /// </summary>
    [StringLength(64)] public string? TemplateCode { get; set; }
    /// <summary>
    /// 短信正文，必填，长度不超过 500 个字符；服务端会去除首尾空白并拼接短信签名后保存与发送。
    /// </summary>
    [Required(ErrorMessage = "短信内容不能为空")]
    [StringLength(500)] public string Content { get; set; } = string.Empty;
    /// <summary>
    /// 可选模板参数列表：阿里云将第一个参数映射为 code、其余依次映射为 param1、param2…；腾讯云原样作为 TemplateParamSet 数组发送。
    /// </summary>
    public List<string>? TemplateParams { get; set; }
}

/// <summary>
/// 机器人通知配置摘要响应模型（GET api/system/robots/config）。返回当前发送模式以及钉钉、企业微信
/// Webhook 是否已配置，不暴露 Webhook 地址和签名密钥等敏感信息。
/// </summary>
public class RobotConfigDto
{
    /// <summary>
    /// 机器人通知发送模式：Log 表示仅生成模拟结果不发起真实请求，Http 表示调用真实 Webhook；默认 Log。
    /// </summary>
    public string Mode { get; set; } = "Log";
    /// <summary>
    /// 钉钉机器人 Webhook 是否已配置（仅判断地址非空）。
    /// </summary>
    public bool DingTalkConfigured { get; set; }
    /// <summary>
    /// 企业微信机器人 Webhook 是否已配置（仅判断地址非空）。
    /// </summary>
    public bool WeComConfigured { get; set; }
}

/// <summary>
/// 发送机器人测试消息请求体（POST api/system/robots/test）。按当前模式向指定渠道发送文本消息：
/// Log 模式直接返回模拟结果；Http 模式调用钉钉或企业微信 Webhook（钉钉配置密钥时自动附加时间戳和 HMAC-SHA256 签名）。
/// </summary>
public class RobotTestRequest
{
    /// <summary>
    /// 目标机器人渠道，默认 dingtalk；服务端忽略大小写，仅支持 dingtalk（钉钉）或 wecom（企业微信），其他值返回业务异常。
    /// </summary>
    [Required(ErrorMessage = "渠道不能为空")] public string Channel { get; set; } = "dingtalk";
    /// <summary>
    /// 测试消息文本内容，必填，长度不超过 2000 个字符；发送前会去除首尾空白，为空时报错。
    /// </summary>
    [Required(ErrorMessage = "消息内容不能为空")] [StringLength(2000)] public string Content { get; set; } = string.Empty;
}

/// <summary>
/// 机器人测试消息发送结果模型，用于 POST api/system/robots/test 返回实际发送渠道、运行模式和结果说明。
/// </summary>
public class RobotTestResultDto
{
    /// <summary>
    /// 实际发送渠道，已规范化为小写：dingtalk 或 wecom。
    /// </summary>
    public string Channel { get; set; } = string.Empty;
    /// <summary>
    /// 实际使用的发送模式：Log（模拟发送）或 Http（真实调用 Webhook）。
    /// </summary>
    public string Mode { get; set; } = string.Empty;
    /// <summary>
    /// 结果提示信息：Log 模式为模拟发送说明，Http 模式成功时为“发送成功”，失败时通过业务异常返回原因。
    /// </summary>
    public string Message { get; set; } = string.Empty;
}

/// <summary>
/// 第三方 OAuth 登录提供方选项（GET api/auth/oauth/providers，匿名公开接口），供登录页动态展示可用的第三方登录入口。
/// </summary>
public class OAuthProviderDto
{
    /// <summary>
    /// 提供方名称，取自配置键并统一转为小写（如 github、gitee 等），作为授权链接和回调路由中的 provider 标识。
    /// </summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>
    /// 该提供方是否可用：仅当配置中 Enabled=true 且已填写 ClientId 时为 true；缺少凭据的提供方即使启用也不可用。
    /// </summary>
    public bool Enabled { get; set; }
}

/// <summary>
/// OAuth 授权跳转地址响应模型（GET api/auth/oauth/{provider}/authorize-url），返回已拼装好参数并完成 URL 编码的第三方授权地址。
/// </summary>
public class OAuthUrlDto
{
    /// <summary>
    /// 完整的第三方授权地址，包含 response_type=code、client_id、redirect_uri、一次性 state（5 分钟有效）和 scope 参数。
    /// </summary>
    public string Url { get; set; } = string.Empty;
}

/// <summary>
/// TOTP 两步验证绑定设置响应模型（POST api/auth/totp/setup）。每次调用会生成新的随机密钥并重置启用状态，
/// 需用户将其录入验证器应用后调用启用接口并提交动态码完成绑定；已启用时调用会报错要求先关闭。
/// </summary>
public class TotpStatusDto
{
    /// <summary>
    /// 当前用户是否已经启用两步验证：true 表示登录必须提供 6 位动态码，false 表示未启用或仅生成了未启用密钥。
    /// </summary>
    public bool Enabled { get; set; }
}

public class TotpSetupDto
{
    /// <summary>
    /// Base32 编码的 TOTP 密钥（20 字节随机数），用于在验证器应用中手动录入或生成动态码。
    /// </summary>
    public string Secret { get; set; } = string.Empty;
    /// <summary>
    /// 标准 otpauth://totp/LunarXanadu:{account} 绑定 URI，携带 secret、issuer=LunarXanadu、algorithm=SHA1、digits=6、period=30 参数。
    /// </summary>
    public string OtpauthUri { get; set; } = string.Empty;
}

/// <summary>
/// TOTP 动态验证码请求体，用于启用两步验证（POST api/auth/totp/enable）、关闭两步验证（POST api/auth/totp/disable）
/// 以及登录时校验两步验证码的场景。
/// </summary>
public class TotpCodeRequest
{
    /// <summary>
    /// 6 位数字 TOTP 动态验证码，必填，DTO 层限制长度不超过 8；服务端校验时要求去除空白后恰为 6 位数字，
    /// 并允许前后各 1 个 30 秒时间窗口误差。
    /// </summary>
    [Required(ErrorMessage = "动态验证码不能为空")]
    [StringLength(8)] public string Code { get; set; } = string.Empty;
}
