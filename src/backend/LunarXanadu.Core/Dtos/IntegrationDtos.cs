// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Dtos/IntegrationDtos.cs（核心领域模型、DTO、通用配置与抽象接口）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.ComponentModel.DataAnnotations;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Core.Dtos;

#region 领域事件

/// <summary>
/// DomainEventQuery：数据传输对象（src/backend/LunarXanadu.Core/Dtos/IntegrationDtos.cs）
/// </summary>
public class DomainEventQuery : PagedQuery
{
    /// <summary>
    /// EventName 属性：事件名称
    /// </summary>
    public string? EventName { get; set; }
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int? Status { get; set; }
}

/// <summary>
/// DomainEventDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/IntegrationDtos.cs）
/// </summary>
public class DomainEventDto
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// EventName 属性：事件名称
    /// </summary>
    public string EventName { get; set; } = string.Empty;
    /// <summary>
    /// Payload 属性：负载
    /// </summary>
    public string? Payload { get; set; }
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int Status { get; set; }
    /// <summary>
    /// Error 属性：错误
    /// </summary>
    public string? Error { get; set; }
    /// <summary>
    /// OccurredAt 属性：Occurred 于
    /// </summary>
    public DateTime OccurredAt { get; set; }
    /// <summary>
    /// CreateTime 属性：创建时间
    /// </summary>
    public DateTime CreateTime { get; set; }
}

/// <summary>
/// LoginSucceededEvent：领域/集成事件定义（src/backend/LunarXanadu.Core/Dtos/IntegrationDtos.cs）
/// </summary>
public class LoginSucceededEvent
{
    /// <summary>
    /// UserId 属性：用户编号
    /// </summary>
    public long UserId { get; set; }
    /// <summary>
    /// Account 属性：账号
    /// </summary>
    public string Account { get; set; } = string.Empty;
    /// <summary>
    /// Ip 属性：Ip
    /// </summary>
    public string? Ip { get; set; }
    /// <summary>
    /// LoginTime 属性：登录时间
    /// </summary>
    public DateTime LoginTime { get; set; }
}

/// <summary>
/// MessageSentEvent：领域/集成事件定义（src/backend/LunarXanadu.Core/Dtos/IntegrationDtos.cs）
/// </summary>
public class MessageSentEvent
{
    /// <summary>
    /// Title 属性：标题
    /// </summary>
    public string Title { get; set; } = string.Empty;
    /// <summary>
    /// ReceiverCount 属性：Receiver 数量
    /// </summary>
    public int ReceiverCount { get; set; }
    /// <summary>
    /// SenderId 属性：Sender 编号
    /// </summary>
    public long SenderId { get; set; }
    /// <summary>
    /// SentTime 属性：Sent 时间
    /// </summary>
    public DateTime SentTime { get; set; }
}

/// <summary>
/// BackgroundTaskFinishedEvent：领域/集成事件定义（src/backend/LunarXanadu.Core/Dtos/IntegrationDtos.cs）
/// </summary>
public class BackgroundTaskFinishedEvent
{
    /// <summary>
    /// TaskId 属性：任务编号
    /// </summary>
    public long TaskId { get; set; }
    /// <summary>
    /// TaskType 属性：任务类型
    /// </summary>
    public string TaskType { get; set; } = string.Empty;
    /// <summary>
    /// Success 属性：成功
    /// </summary>
    public bool Success { get; set; }
    /// <summary>
    /// Error 属性：错误
    /// </summary>
    public string? Error { get; set; }
    /// <summary>
    /// FinishedTime 属性：Finished 时间
    /// </summary>
    public DateTime FinishedTime { get; set; }
}

/// <summary>
/// JobExecutedEvent：领域/集成事件定义（src/backend/LunarXanadu.Core/Dtos/IntegrationDtos.cs）
/// </summary>
public class JobExecutedEvent
{
    /// <summary>
    /// JobId 属性：任务编号
    /// </summary>
    public long JobId { get; set; }
    /// <summary>
    /// JobName 属性：任务名称
    /// </summary>
    public string JobName { get; set; } = string.Empty;
    /// <summary>
    /// Handler 属性：处理器
    /// </summary>
    public string Handler { get; set; } = string.Empty;
    /// <summary>
    /// Success 属性：成功
    /// </summary>
    public bool Success { get; set; }
    /// <summary>
    /// Error 属性：错误
    /// </summary>
    public string? Error { get; set; }
    /// <summary>
    /// ExecutedTime 属性：Executed 时间
    /// </summary>
    public DateTime ExecutedTime { get; set; }
}

/// <summary>
/// EmailSentEvent：领域/集成事件定义（src/backend/LunarXanadu.Core/Dtos/IntegrationDtos.cs）
/// </summary>
public class EmailSentEvent
{
    /// <summary>
    /// EmailId 属性：邮件编号
    /// </summary>
    public long EmailId { get; set; }
    /// <summary>
    /// ToAddress 属性：转地址
    /// </summary>
    public string ToAddress { get; set; } = string.Empty;
    /// <summary>
    /// Subject 属性：标题
    /// </summary>
    public string Subject { get; set; } = string.Empty;
    /// <summary>
    /// Success 属性：成功
    /// </summary>
    public bool Success { get; set; }
    /// <summary>
    /// Error 属性：错误
    /// </summary>
    public string? Error { get; set; }
    /// <summary>
    /// SentTime 属性：Sent 时间
    /// </summary>
    public DateTime SentTime { get; set; }
}

#endregion

#region 邮件

/// <summary>
/// EmailLogQuery：数据传输对象（src/backend/LunarXanadu.Core/Dtos/IntegrationDtos.cs）
/// </summary>
public class EmailLogQuery : PagedQuery
{
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int? Status { get; set; }
}

/// <summary>
/// EmailLogDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/IntegrationDtos.cs）
/// </summary>
public class EmailLogDto
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// ToAddress 属性：转地址
    /// </summary>
    public string ToAddress { get; set; } = string.Empty;
    /// <summary>
    /// Subject 属性：标题
    /// </summary>
    public string Subject { get; set; } = string.Empty;
    /// <summary>
    /// Body 属性：Body
    /// </summary>
    public string Body { get; set; } = string.Empty;
    /// <summary>
    /// IsHtml 属性：IsHtml
    /// </summary>
    public bool IsHtml { get; set; }
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int Status { get; set; }
    /// <summary>
    /// Error 属性：错误
    /// </summary>
    public string? Error { get; set; }
    /// <summary>
    /// Mode 属性：模式
    /// </summary>
    public string? Mode { get; set; }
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
/// EmailConfigDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/IntegrationDtos.cs）
/// </summary>
public class EmailConfigDto
{
    /// <summary>
    /// Mode 属性：模式
    /// </summary>
    public string Mode { get; set; } = "Log";
    /// <summary>
    /// Host 属性：主机
    /// </summary>
    public string Host { get; set; } = string.Empty;
    /// <summary>
    /// Port 属性：端口
    /// </summary>
    public int Port { get; set; }
    /// <summary>
    /// UseSsl 属性：使用 SSL
    /// </summary>
    public bool UseSsl { get; set; }
    /// <summary>
    /// FromAddress 属性：从地址
    /// </summary>
    public string FromAddress { get; set; } = string.Empty;
    /// <summary>
    /// FromName 属性：从名称
    /// </summary>
    public string FromName { get; set; } = string.Empty;
    /// <summary>
    /// TimeoutSeconds 属性：TimeoutSeconds
    /// </summary>
    public int TimeoutSeconds { get; set; }
}

/// <summary>
/// SendEmailRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/IntegrationDtos.cs）
/// </summary>
public class SendEmailRequest
{
    /// <summary>
    /// To 属性：转
    /// </summary>
    [Required(ErrorMessage = "收件人不能为空")]
    [EmailAddress(ErrorMessage = "收件人邮箱格式不正确")]
    [StringLength(256, ErrorMessage = "收件人长度不能超过 256")]
    public string To { get; set; } = string.Empty;

    /// <summary>
    /// Subject 属性：标题
    /// </summary>
    [Required(ErrorMessage = "邮件主题不能为空")]
    [StringLength(256, ErrorMessage = "邮件主题长度不能超过 256")]
    public string Subject { get; set; } = string.Empty;

    /// <summary>
    /// Body 属性：Body
    /// </summary>
    [Required(ErrorMessage = "邮件内容不能为空")]
    [StringLength(4000, ErrorMessage = "邮件内容长度不能超过 4000")]
    public string Body { get; set; } = string.Empty;

    /// <summary>
    /// IsHtml 属性：IsHtml
    /// </summary>
    public bool IsHtml { get; set; }
}

#endregion

#region 邮件模板

/// <summary>
/// EmailTemplateQuery：数据传输对象（src/backend/LunarXanadu.Core/Dtos/IntegrationDtos.cs）
/// </summary>
public class EmailTemplateQuery : PagedQuery
{
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int? Status { get; set; }
}

/// <summary>
/// EmailTemplateDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/IntegrationDtos.cs）
/// </summary>
public class EmailTemplateDto
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// Code 属性：编码
    /// </summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>
    /// Subject 属性：标题
    /// </summary>
    public string Subject { get; set; } = string.Empty;
    /// <summary>
    /// Body 属性：Body
    /// </summary>
    public string Body { get; set; } = string.Empty;
    /// <summary>
    /// IsHtml 属性：IsHtml
    /// </summary>
    public bool IsHtml { get; set; }
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int Status { get; set; }
    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    public string? Remark { get; set; }
    /// <summary>
    /// CreateBy 属性：创建按
    /// </summary>
    public string CreateBy { get; set; } = string.Empty;
    /// <summary>
    /// CreateTime 属性：创建时间
    /// </summary>
    public DateTime CreateTime { get; set; }
    /// <summary>
    /// UpdateTime 属性：更新时间
    /// </summary>
    public DateTime? UpdateTime { get; set; }
}

/// <summary>
/// SaveEmailTemplateRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/IntegrationDtos.cs）
/// </summary>
public class SaveEmailTemplateRequest
{
    /// <summary>
    /// Code 属性：编码
    /// </summary>
    [Required(ErrorMessage = "模板编码不能为空")]
    [RegularExpression(@"^[a-zA-Z0-9_-]{2,64}$", ErrorMessage = "模板编码仅支持字母、数字、下划线和中划线，长度 2-64")]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// Name 属性：名称
    /// </summary>
    [Required(ErrorMessage = "模板名称不能为空")]
    [StringLength(128, ErrorMessage = "模板名称长度不能超过 128")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Subject 属性：标题
    /// </summary>
    [Required(ErrorMessage = "邮件主题不能为空")]
    [StringLength(256, ErrorMessage = "邮件主题长度不能超过 256")]
    public string Subject { get; set; } = string.Empty;

    /// <summary>
    /// Body 属性：Body
    /// </summary>
    [Required(ErrorMessage = "邮件正文不能为空")]
    [StringLength(4000, ErrorMessage = "邮件正文长度不能超过 4000")]
    public string Body { get; set; } = string.Empty;

    /// <summary>
    /// IsHtml 属性：IsHtml
    /// </summary>
    public bool IsHtml { get; set; }

    /// <summary>
    /// Status 属性：状态
    /// </summary>
    [Range(0, 1, ErrorMessage = "状态仅支持 0（禁用）或 1（启用）")]
    public int Status { get; set; } = 1;

    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    [StringLength(256, ErrorMessage = "备注长度不能超过 256")]
    public string? Remark { get; set; }
}

/// <summary>
/// EmailTemplatePreviewRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/IntegrationDtos.cs）
/// </summary>
public class EmailTemplatePreviewRequest
{
    /// <summary>
    /// Subject 属性：标题
    /// </summary>
    [Required(ErrorMessage = "邮件主题不能为空")]
    [StringLength(256, ErrorMessage = "邮件主题长度不能超过 256")]
    public string Subject { get; set; } = string.Empty;

    /// <summary>
    /// Body 属性：Body
    /// </summary>
    [Required(ErrorMessage = "邮件正文不能为空")]
    [StringLength(4000, ErrorMessage = "邮件正文长度不能超过 4000")]
    public string Body { get; set; } = string.Empty;

    /// <summary>
    /// Variables 属性：Variables
    /// </summary>
    public Dictionary<string, string> Variables { get; set; } = [];
}

/// <summary>
/// EmailTemplateRenderDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/IntegrationDtos.cs）
/// </summary>
public class EmailTemplateRenderDto
{
    /// <summary>
    /// Subject 属性：标题
    /// </summary>
    public string Subject { get; set; } = string.Empty;
    /// <summary>
    /// Body 属性：Body
    /// </summary>
    public string Body { get; set; } = string.Empty;
}

/// <summary>
/// SendTemplateEmailRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/IntegrationDtos.cs）
/// </summary>
public class SendTemplateEmailRequest
{
    /// <summary>
    /// TemplateCode 属性：模板编码
    /// </summary>
    [Required(ErrorMessage = "模板编码不能为空")]
    [StringLength(64, ErrorMessage = "模板编码长度不能超过 64")]
    public string TemplateCode { get; set; } = string.Empty;

    /// <summary>
    /// To 属性：转
    /// </summary>
    [Required(ErrorMessage = "收件人不能为空")]
    [EmailAddress(ErrorMessage = "收件人邮箱格式不正确")]
    [StringLength(256, ErrorMessage = "收件人长度不能超过 256")]
    public string To { get; set; } = string.Empty;

    /// <summary>
    /// Variables 属性：Variables
    /// </summary>
    public Dictionary<string, string> Variables { get; set; } = [];
}

#endregion

#region IP 归属地

/// <summary>
/// IpLocationQuery：数据传输对象（src/backend/LunarXanadu.Core/Dtos/IntegrationDtos.cs）
/// </summary>
public class IpLocationQuery : PagedQuery
{
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int? Status { get; set; }
}

/// <summary>
/// IpLocationDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/IntegrationDtos.cs）
/// </summary>
public class IpLocationDto
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// Cidr 属性：Cidr
    /// </summary>
    public string Cidr { get; set; } = string.Empty;
    /// <summary>
    /// Location 属性：位置
    /// </summary>
    public string Location { get; set; } = string.Empty;
    /// <summary>
    /// Isp 属性：Isp
    /// </summary>
    public string? Isp { get; set; }
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int Status { get; set; }
    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    public string? Remark { get; set; }
    /// <summary>
    /// CreateBy 属性：创建按
    /// </summary>
    public string CreateBy { get; set; } = string.Empty;
    /// <summary>
    /// CreateTime 属性：创建时间
    /// </summary>
    public DateTime CreateTime { get; set; }
    /// <summary>
    /// UpdateTime 属性：更新时间
    /// </summary>
    public DateTime? UpdateTime { get; set; }
}

/// <summary>
/// SaveIpLocationRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/IntegrationDtos.cs）
/// </summary>
public class SaveIpLocationRequest
{
    /// <summary>
    /// Cidr 属性：Cidr
    /// </summary>
    [Required(ErrorMessage = "CIDR 不能为空")]
    [StringLength(64, ErrorMessage = "CIDR 长度不能超过 64")]
    public string Cidr { get; set; } = string.Empty;

    /// <summary>
    /// Location 属性：位置
    /// </summary>
    [Required(ErrorMessage = "归属地不能为空")]
    [StringLength(128, ErrorMessage = "归属地长度不能超过 128")]
    public string Location { get; set; } = string.Empty;

    /// <summary>
    /// Isp 属性：Isp
    /// </summary>
    [StringLength(64, ErrorMessage = "运营商长度不能超过 64")]
    public string? Isp { get; set; }

    /// <summary>
    /// Status 属性：状态
    /// </summary>
    [Range(0, 1, ErrorMessage = "状态仅支持 0（禁用）或 1（启用）")]
    public int Status { get; set; } = 1;

    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    [StringLength(256, ErrorMessage = "备注长度不能超过 256")]
    public string? Remark { get; set; }
}

/// <summary>
/// IpLookupResultDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/IntegrationDtos.cs）
/// </summary>
public class IpLookupResultDto
{
    /// <summary>
    /// Ip 属性：Ip
    /// </summary>
    public string Ip { get; set; } = string.Empty;
    /// <summary>
    /// Found 属性：Found
    /// </summary>
    public bool Found { get; set; }
    /// <summary>
    /// Location 属性：位置
    /// </summary>
    public string Location { get; set; } = "未知";
    /// <summary>
    /// Isp 属性：Isp
    /// </summary>
    public string? Isp { get; set; }
    /// <summary>
    /// Cidr 属性：Cidr
    /// </summary>
    public string? Cidr { get; set; }
}

#endregion

#region 数据库备份

/// <summary>
/// DbBackupQuery：数据传输对象（src/backend/LunarXanadu.Core/Dtos/IntegrationDtos.cs）
/// </summary>
public class DbBackupQuery : PagedQuery
{
}

/// <summary>
/// DbBackupDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/IntegrationDtos.cs）
/// </summary>
public class DbBackupDto
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// FileName 属性：文件名称
    /// </summary>
    public string FileName { get; set; } = string.Empty;
    /// <summary>
    /// SizeBytes 属性：尺寸 Bytes
    /// </summary>
    public long SizeBytes { get; set; }
    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    public string? Remark { get; set; }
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
/// CreateDbBackupRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/IntegrationDtos.cs）
/// </summary>
public class CreateDbBackupRequest
{
    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    [StringLength(256, ErrorMessage = "备注长度不能超过 256")]
    public string? Remark { get; set; }
}

#endregion

#region 日志归档

/// <summary>
/// ArchiveLogsRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/IntegrationDtos.cs）
/// </summary>
public class ArchiveLogsRequest
{
    /// <summary>
    /// LogType 属性：日志类型
    /// </summary>
    [Required(ErrorMessage = "日志类型不能为空")]
    [StringLength(32, ErrorMessage = "日志类型长度不能超过 32")]
    public string LogType { get; set; } = "login";

    /// <summary>
    /// BeforeDays 属性：BeforeDays
    /// </summary>
    [Range(0, 3650, ErrorMessage = "归档天数范围为 0-3650")]
    public int BeforeDays { get; set; } = 30;
}

/// <summary>
/// LogArchiveQuery：数据传输对象（src/backend/LunarXanadu.Core/Dtos/IntegrationDtos.cs）
/// </summary>
public class LogArchiveQuery : PagedQuery
{
    /// <summary>
    /// LogType 属性：日志类型
    /// </summary>
    public string? LogType { get; set; }
}

/// <summary>
/// LogArchiveDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/IntegrationDtos.cs）
/// </summary>
public class LogArchiveDto
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// LogType 属性：日志类型
    /// </summary>
    public string LogType { get; set; } = string.Empty;
    /// <summary>
    /// FileName 属性：文件名称
    /// </summary>
    public string FileName { get; set; } = string.Empty;
    /// <summary>
    /// RecordCount 属性：记录数量
    /// </summary>
    public int RecordCount { get; set; }
    /// <summary>
    /// MinTime 属性：最小值时间
    /// </summary>
    public DateTime? MinTime { get; set; }
    /// <summary>
    /// MaxTime 属性：最大值时间
    /// </summary>
    public DateTime? MaxTime { get; set; }
    /// <summary>
    /// CreateBy 属性：创建按
    /// </summary>
    public string CreateBy { get; set; } = string.Empty;
    /// <summary>
    /// CreateTime 属性：创建时间
    /// </summary>
    public DateTime CreateTime { get; set; }
}

#endregion
