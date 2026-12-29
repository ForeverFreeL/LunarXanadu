using System.ComponentModel.DataAnnotations;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Core.Dtos;

#region 领域事件

public class DomainEventQuery : PagedQuery
{
    public string? EventName { get; set; }
    public int? Status { get; set; }
}

public class DomainEventDto
{
    public long Id { get; set; }
    public string EventName { get; set; } = string.Empty;
    public string? Payload { get; set; }
    public int Status { get; set; }
    public string? Error { get; set; }
    public DateTime OccurredAt { get; set; }
    public DateTime CreateTime { get; set; }
}

public class LoginSucceededEvent
{
    public long UserId { get; set; }
    public string Account { get; set; } = string.Empty;
    public string? Ip { get; set; }
    public DateTime LoginTime { get; set; }
}

public class MessageSentEvent
{
    public string Title { get; set; } = string.Empty;
    public int ReceiverCount { get; set; }
    public long SenderId { get; set; }
    public DateTime SentTime { get; set; }
}

public class BackgroundTaskFinishedEvent
{
    public long TaskId { get; set; }
    public string TaskType { get; set; } = string.Empty;
    public bool Success { get; set; }
    public string? Error { get; set; }
    public DateTime FinishedTime { get; set; }
}

public class JobExecutedEvent
{
    public long JobId { get; set; }
    public string JobName { get; set; } = string.Empty;
    public string Handler { get; set; } = string.Empty;
    public bool Success { get; set; }
    public string? Error { get; set; }
    public DateTime ExecutedTime { get; set; }
}

public class EmailSentEvent
{
    public long EmailId { get; set; }
    public string ToAddress { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public bool Success { get; set; }
    public string? Error { get; set; }
    public DateTime SentTime { get; set; }
}

#endregion

#region 邮件

public class EmailLogQuery : PagedQuery
{
    public int? Status { get; set; }
}

public class EmailLogDto
{
    public long Id { get; set; }
    public string ToAddress { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public bool IsHtml { get; set; }
    public int Status { get; set; }
    public string? Error { get; set; }
    public string? Mode { get; set; }
    public DateTime? SentTime { get; set; }
    public string CreateBy { get; set; } = string.Empty;
    public DateTime CreateTime { get; set; }
}

public class EmailConfigDto
{
    public string Mode { get; set; } = "Log";
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; }
    public bool UseSsl { get; set; }
    public string FromAddress { get; set; } = string.Empty;
    public string FromName { get; set; } = string.Empty;
    public int TimeoutSeconds { get; set; }
}

public class SendEmailRequest
{
    [Required(ErrorMessage = "收件人不能为空")]
    [EmailAddress(ErrorMessage = "收件人邮箱格式不正确")]
    [StringLength(256, ErrorMessage = "收件人长度不能超过 256")]
    public string To { get; set; } = string.Empty;

    [Required(ErrorMessage = "邮件主题不能为空")]
    [StringLength(256, ErrorMessage = "邮件主题长度不能超过 256")]
    public string Subject { get; set; } = string.Empty;

    [Required(ErrorMessage = "邮件内容不能为空")]
    [StringLength(4000, ErrorMessage = "邮件内容长度不能超过 4000")]
    public string Body { get; set; } = string.Empty;

    public bool IsHtml { get; set; }
}

#endregion

#region 邮件模板

public class EmailTemplateQuery : PagedQuery
{
    public int? Status { get; set; }
}

public class EmailTemplateDto
{
    public long Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public bool IsHtml { get; set; }
    public int Status { get; set; }
    public string? Remark { get; set; }
    public string CreateBy { get; set; } = string.Empty;
    public DateTime CreateTime { get; set; }
    public DateTime? UpdateTime { get; set; }
}

public class SaveEmailTemplateRequest
{
    [Required(ErrorMessage = "模板编码不能为空")]
    [RegularExpression(@"^[a-zA-Z0-9_-]{2,64}$", ErrorMessage = "模板编码仅支持字母、数字、下划线和中划线，长度 2-64")]
    public string Code { get; set; } = string.Empty;

    [Required(ErrorMessage = "模板名称不能为空")]
    [StringLength(128, ErrorMessage = "模板名称长度不能超过 128")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "邮件主题不能为空")]
    [StringLength(256, ErrorMessage = "邮件主题长度不能超过 256")]
    public string Subject { get; set; } = string.Empty;

    [Required(ErrorMessage = "邮件正文不能为空")]
    [StringLength(4000, ErrorMessage = "邮件正文长度不能超过 4000")]
    public string Body { get; set; } = string.Empty;

    public bool IsHtml { get; set; }

    [Range(0, 1, ErrorMessage = "状态仅支持 0（禁用）或 1（启用）")]
    public int Status { get; set; } = 1;

    [StringLength(256, ErrorMessage = "备注长度不能超过 256")]
    public string? Remark { get; set; }
}

public class EmailTemplatePreviewRequest
{
    [Required(ErrorMessage = "邮件主题不能为空")]
    [StringLength(256, ErrorMessage = "邮件主题长度不能超过 256")]
    public string Subject { get; set; } = string.Empty;

    [Required(ErrorMessage = "邮件正文不能为空")]
    [StringLength(4000, ErrorMessage = "邮件正文长度不能超过 4000")]
    public string Body { get; set; } = string.Empty;

    public Dictionary<string, string> Variables { get; set; } = [];
}

public class EmailTemplateRenderDto
{
    public string Subject { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
}

public class SendTemplateEmailRequest
{
    [Required(ErrorMessage = "模板编码不能为空")]
    [StringLength(64, ErrorMessage = "模板编码长度不能超过 64")]
    public string TemplateCode { get; set; } = string.Empty;

    [Required(ErrorMessage = "收件人不能为空")]
    [EmailAddress(ErrorMessage = "收件人邮箱格式不正确")]
    [StringLength(256, ErrorMessage = "收件人长度不能超过 256")]
    public string To { get; set; } = string.Empty;

    public Dictionary<string, string> Variables { get; set; } = [];
}

#endregion

#region IP 归属地

public class IpLocationQuery : PagedQuery
{
    public int? Status { get; set; }
}

public class IpLocationDto
{
    public long Id { get; set; }
    public string Cidr { get; set; } = string.Empty;
    public string Location { get; set; } = string.Empty;
    public string? Isp { get; set; }
    public int Status { get; set; }
    public string? Remark { get; set; }
    public string CreateBy { get; set; } = string.Empty;
    public DateTime CreateTime { get; set; }
    public DateTime? UpdateTime { get; set; }
}

public class SaveIpLocationRequest
{
    [Required(ErrorMessage = "CIDR 不能为空")]
    [StringLength(64, ErrorMessage = "CIDR 长度不能超过 64")]
    public string Cidr { get; set; } = string.Empty;

    [Required(ErrorMessage = "归属地不能为空")]
    [StringLength(128, ErrorMessage = "归属地长度不能超过 128")]
    public string Location { get; set; } = string.Empty;

    [StringLength(64, ErrorMessage = "运营商长度不能超过 64")]
    public string? Isp { get; set; }

    [Range(0, 1, ErrorMessage = "状态仅支持 0（禁用）或 1（启用）")]
    public int Status { get; set; } = 1;

    [StringLength(256, ErrorMessage = "备注长度不能超过 256")]
    public string? Remark { get; set; }
}

public class IpLookupResultDto
{
    public string Ip { get; set; } = string.Empty;
    public bool Found { get; set; }
    public string Location { get; set; } = "未知";
    public string? Isp { get; set; }
    public string? Cidr { get; set; }
}

#endregion

#region 数据库备份

public class DbBackupQuery : PagedQuery
{
}

public class DbBackupDto
{
    public long Id { get; set; }
    public string FileName { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public string? Remark { get; set; }
    public string CreateBy { get; set; } = string.Empty;
    public DateTime CreateTime { get; set; }
}

public class CreateDbBackupRequest
{
    [StringLength(256, ErrorMessage = "备注长度不能超过 256")]
    public string? Remark { get; set; }
}

#endregion

#region 日志归档

public class ArchiveLogsRequest
{
    [Required(ErrorMessage = "日志类型不能为空")]
    [StringLength(32, ErrorMessage = "日志类型长度不能超过 32")]
    public string LogType { get; set; } = "login";

    [Range(0, 3650, ErrorMessage = "归档天数范围为 0-3650")]
    public int BeforeDays { get; set; } = 30;
}

public class LogArchiveQuery : PagedQuery
{
    public string? LogType { get; set; }
}

public class LogArchiveDto
{
    public long Id { get; set; }
    public string LogType { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public int RecordCount { get; set; }
    public DateTime? MinTime { get; set; }
    public DateTime? MaxTime { get; set; }
    public string CreateBy { get; set; } = string.Empty;
    public DateTime CreateTime { get; set; }
}

#endregion
