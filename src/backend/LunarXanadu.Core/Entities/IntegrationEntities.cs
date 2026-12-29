using SqlSugar;

namespace LunarXanadu.Core.Entities;

/// <summary>领域事件日志。</summary>
[SugarTable("sys_domain_event")]
[SugarIndex("ix_sys_domain_event_name", nameof(EventName), OrderByType.Asc)]
public class SysDomainEvent : EntityBase
{
    [SugarColumn(ColumnName = "event_name", Length = 128, IsNullable = false)]
    public string EventName { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "payload", Length = 4000, IsNullable = true)]
    public string? Payload { get; set; }

    /// <summary>1 成功，0 失败。</summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    [SugarColumn(ColumnName = "error", Length = 1000, IsNullable = true)]
    public string? Error { get; set; }

    [SugarColumn(ColumnName = "occurred_at", IsNullable = false)]
    public DateTime OccurredAt { get; set; } = DateTime.Now;
}

/// <summary>邮件发送日志。</summary>
[SugarTable("sys_email_log")]
public class SysEmailLog : EntityBase
{
    [SugarColumn(ColumnName = "to_address", Length = 256, IsNullable = false)]
    public string ToAddress { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "subject", Length = 256, IsNullable = false)]
    public string Subject { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "body", Length = 4000, IsNullable = false)]
    public string Body { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "is_html", IsNullable = false)]
    public bool IsHtml { get; set; }

    /// <summary>1 成功，0 失败。</summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; }

    [SugarColumn(ColumnName = "error", Length = 2000, IsNullable = true)]
    public string? Error { get; set; }

    [SugarColumn(ColumnName = "mode", Length = 16, IsNullable = true)]
    public string? Mode { get; set; }

    [SugarColumn(ColumnName = "sent_time", IsNullable = true)]
    public DateTime? SentTime { get; set; }
}

/// <summary>邮件模板。</summary>
[SugarTable("sys_email_template")]
public class SysEmailTemplate : EntityBase
{
    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "name", Length = 128, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "subject", Length = 256, IsNullable = false)]
    public string Subject { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "body", Length = 4000, IsNullable = false)]
    public string Body { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "is_html", IsNullable = false)]
    public bool IsHtml { get; set; }

    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    [SugarColumn(ColumnName = "remark", Length = 256, IsNullable = true)]
    public string? Remark { get; set; }
}

/// <summary>IP 归属地 CIDR 段。</summary>
[SugarTable("sys_ip_location")]
public class SysIpLocation : EntityBase
{
    [SugarColumn(ColumnName = "cidr", Length = 64, IsNullable = false)]
    public string Cidr { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "start_ip", IsNullable = false)]
    public long StartIp { get; set; }

    [SugarColumn(ColumnName = "end_ip", IsNullable = false)]
    public long EndIp { get; set; }

    [SugarColumn(ColumnName = "location", Length = 128, IsNullable = false)]
    public string Location { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "isp", Length = 64, IsNullable = true)]
    public string? Isp { get; set; }

    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    [SugarColumn(ColumnName = "remark", Length = 256, IsNullable = true)]
    public string? Remark { get; set; }
}

/// <summary>数据库备份记录。</summary>
[SugarTable("sys_db_backup")]
public class SysDbBackup : EntityBase
{
    [SugarColumn(ColumnName = "file_name", Length = 256, IsNullable = false)]
    public string FileName { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "file_path", Length = 512, IsNullable = false)]
    public string FilePath { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "size_bytes", IsNullable = false)]
    public long SizeBytes { get; set; }

    [SugarColumn(ColumnName = "remark", Length = 256, IsNullable = true)]
    public string? Remark { get; set; }
}

/// <summary>日志归档记录。</summary>
[SugarTable("sys_log_archive")]
public class SysLogArchive : EntityBase
{
    /// <summary>login 或 operation。</summary>
    [SugarColumn(ColumnName = "log_type", Length = 32, IsNullable = false)]
    public string LogType { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "file_name", Length = 256, IsNullable = false)]
    public string FileName { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "file_path", Length = 512, IsNullable = false)]
    public string FilePath { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "record_count", IsNullable = false)]
    public int RecordCount { get; set; }

    [SugarColumn(ColumnName = "min_time", IsNullable = true)]
    public DateTime? MinTime { get; set; }

    [SugarColumn(ColumnName = "max_time", IsNullable = true)]
    public DateTime? MaxTime { get; set; }
}
