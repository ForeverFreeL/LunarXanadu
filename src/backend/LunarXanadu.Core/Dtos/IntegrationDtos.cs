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
