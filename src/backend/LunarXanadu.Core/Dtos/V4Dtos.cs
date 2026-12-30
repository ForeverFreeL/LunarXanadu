// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Dtos/V4Dtos.cs（核心领域模型、DTO、通用配置与抽象接口）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.ComponentModel.DataAnnotations;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Core.Dtos;

/// <summary>
/// SmsLogQuery：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4Dtos.cs）
/// </summary>
public class SmsLogQuery : PagedQuery { public int? Status { get; set; } }
/// <summary>
/// SmsLogDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4Dtos.cs）
/// </summary>
public class SmsLogDto
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// Phone 属性：电话
    /// </summary>
    public string Phone { get; set; } = string.Empty;
    /// <summary>
    /// TemplateCode 属性：模板编码
    /// </summary>
    public string? TemplateCode { get; set; }
    /// <summary>
    /// Content 属性：内容
    /// </summary>
    public string Content { get; set; } = string.Empty;
    /// <summary>
    /// Provider 属性：提供方
    /// </summary>
    public string Provider { get; set; } = string.Empty;
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int Status { get; set; }
    /// <summary>
    /// Error 属性：错误
    /// </summary>
    public string? Error { get; set; }
    /// <summary>
    /// SentTime 属性：Sent 时间
    /// </summary>
    public DateTime? SentTime { get; set; }
    /// <summary>
    /// CreateBy 属性：创建按
    /// </summary>
    public string CreateBy { get; set; } = string.Empty;
    /// <summary>
    /// CreateTime 属性：创建时间
    /// </summary>
    public DateTime CreateTime { get; set; }
}
/// <summary>
/// SmsConfigDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4Dtos.cs）
/// </summary>
public class SmsConfigDto { public string Mode { get; set; } = "Log"; public string HttpUrl { get; set; } = string.Empty; public string Signature { get; set; } = "LunarXanadu"; }
/// <summary>
/// SendSmsRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4Dtos.cs）
/// </summary>
public class SendSmsRequest
{
    /// <summary>
    /// Phone 属性：电话
    /// </summary>
    [Required(ErrorMessage = "手机号不能为空")]
    [RegularExpression(@"^\d{6,20}$", ErrorMessage = "手机号格式不正确")]
    public string Phone { get; set; } = string.Empty;
    [StringLength(64)] public string? TemplateCode { get; set; }
    [Required(ErrorMessage = "短信内容不能为空")]
    [StringLength(500)] public string Content { get; set; } = string.Empty;
    /// <summary>
    /// TemplateParams 属性：模板参数
    /// </summary>
    public List<string>? TemplateParams { get; set; }
}
/// <summary>
/// RobotConfigDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4Dtos.cs）
/// </summary>
public class RobotConfigDto { public string Mode { get; set; } = "Log"; public bool DingTalkConfigured { get; set; } public bool WeComConfigured { get; set; } }
/// <summary>
/// RobotTestRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4Dtos.cs）
/// </summary>
public class RobotTestRequest
{
    [Required(ErrorMessage = "渠道不能为空")] public string Channel { get; set; } = "dingtalk";
    [Required(ErrorMessage = "消息内容不能为空")] [StringLength(2000)] public string Content { get; set; } = string.Empty;
}
/// <summary>
/// RobotTestResultDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4Dtos.cs）
/// </summary>
public class RobotTestResultDto { public string Channel { get; set; } = string.Empty; public string Mode { get; set; } = string.Empty; public string Message { get; set; } = string.Empty; }
/// <summary>
/// OAuthProviderDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4Dtos.cs）
/// </summary>
public class OAuthProviderDto { public string Name { get; set; } = string.Empty; public bool Enabled { get; set; } }
/// <summary>
/// OAuthUrlDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4Dtos.cs）
/// </summary>
public class OAuthUrlDto { public string Url { get; set; } = string.Empty; }
/// <summary>
/// TotpSetupDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4Dtos.cs）
/// </summary>
public class TotpSetupDto { public string Secret { get; set; } = string.Empty; public string OtpauthUri { get; set; } = string.Empty; }
/// <summary>
/// TotpCodeRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4Dtos.cs）
/// </summary>
public class TotpCodeRequest
{
    [Required(ErrorMessage = "动态验证码不能为空")]
    [StringLength(8)] public string Code { get; set; } = string.Empty;
}
