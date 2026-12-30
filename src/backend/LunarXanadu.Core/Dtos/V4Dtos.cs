using System.ComponentModel.DataAnnotations;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Core.Dtos;

public class SmsLogQuery : PagedQuery { public int? Status { get; set; } }
public class SmsLogDto
{
    public long Id { get; set; }
    public string Phone { get; set; } = string.Empty;
    public string? TemplateCode { get; set; }
    public string Content { get; set; } = string.Empty;
    public string Provider { get; set; } = string.Empty;
    public int Status { get; set; }
    public string? Error { get; set; }
    public DateTime? SentTime { get; set; }
    public string CreateBy { get; set; } = string.Empty;
    public DateTime CreateTime { get; set; }
}
public class SmsConfigDto { public string Mode { get; set; } = "Log"; public string HttpUrl { get; set; } = string.Empty; public string Signature { get; set; } = "LunarXanadu"; }
public class SendSmsRequest
{
    [Required(ErrorMessage = "手机号不能为空")]
    [RegularExpression(@"^\d{6,20}$", ErrorMessage = "手机号格式不正确")]
    public string Phone { get; set; } = string.Empty;
    [StringLength(64)] public string? TemplateCode { get; set; }
    [Required(ErrorMessage = "短信内容不能为空")]
    [StringLength(500)] public string Content { get; set; } = string.Empty;
    public List<string>? TemplateParams { get; set; }
}
public class RobotConfigDto { public string Mode { get; set; } = "Log"; public bool DingTalkConfigured { get; set; } public bool WeComConfigured { get; set; } }
public class RobotTestRequest
{
    [Required(ErrorMessage = "渠道不能为空")] public string Channel { get; set; } = "dingtalk";
    [Required(ErrorMessage = "消息内容不能为空")] [StringLength(2000)] public string Content { get; set; } = string.Empty;
}
public class RobotTestResultDto { public string Channel { get; set; } = string.Empty; public string Mode { get; set; } = string.Empty; public string Message { get; set; } = string.Empty; }
public class OAuthProviderDto { public string Name { get; set; } = string.Empty; public bool Enabled { get; set; } }
public class OAuthUrlDto { public string Url { get; set; } = string.Empty; }
public class TotpSetupDto { public string Secret { get; set; } = string.Empty; public string OtpauthUri { get; set; } = string.Empty; }
public class TotpCodeRequest
{
    [Required(ErrorMessage = "动态验证码不能为空")]
    [StringLength(8)] public string Code { get; set; } = string.Empty;
}
