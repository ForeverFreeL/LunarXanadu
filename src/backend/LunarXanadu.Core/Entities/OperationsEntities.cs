using SqlSugar;

namespace LunarXanadu.Core.Entities;

/// <summary>定时任务。</summary>
[SugarTable("sys_job")]
[SugarIndex("ix_sys_job_status", nameof(Status), OrderByType.Asc)]
public class SysJob : EntityBase
{
    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "cron", Length = 128, IsNullable = false)]
    public string Cron { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "handler", Length = 64, IsNullable = false)]
    public string Handler { get; set; } = "noop";

    [SugarColumn(ColumnName = "payload", Length = 1000, IsNullable = true)]
    public string? Payload { get; set; }

    /// <summary>1 启用，0 暂停。</summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    [SugarColumn(ColumnName = "next_run_time", IsNullable = true)]
    public DateTime? NextRunTime { get; set; }

    [SugarColumn(ColumnName = "last_run_time", IsNullable = true)]
    public DateTime? LastRunTime { get; set; }

    [SugarColumn(ColumnName = "run_count", IsNullable = false)]
    public int RunCount { get; set; }

    [SugarColumn(ColumnName = "remark", Length = 256, IsNullable = true)]
    public string? Remark { get; set; }
}

/// <summary>定时任务执行日志。</summary>
[SugarTable("sys_job_log")]
[SugarIndex("ix_sys_job_log_job_id", nameof(JobId), OrderByType.Asc)]
public class SysJobLog : EntityBase
{
    [SugarColumn(ColumnName = "job_id", IsNullable = false)]
    public long JobId { get; set; }

    [SugarColumn(ColumnName = "job_name", Length = 64, IsNullable = false)]
    public string JobName { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "handler", Length = 64, IsNullable = false)]
    public string Handler { get; set; } = string.Empty;

    /// <summary>1 成功，0 失败。</summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; }

    [SugarColumn(ColumnName = "start_time", IsNullable = false)]
    public DateTime StartTime { get; set; }

    [SugarColumn(ColumnName = "end_time", IsNullable = false)]
    public DateTime EndTime { get; set; }

    [SugarColumn(ColumnName = "duration_ms", IsNullable = false)]
    public long DurationMs { get; set; }

    [SugarColumn(ColumnName = "result", Length = 2000, IsNullable = true)]
    public string? Result { get; set; }

    [SugarColumn(ColumnName = "error", Length = 2000, IsNullable = true)]
    public string? Error { get; set; }
}

/// <summary>后台任务队列。</summary>
[SugarTable("sys_background_task")]
[SugarIndex("ix_sys_background_task_status", nameof(Status), OrderByType.Asc)]
public class SysBackgroundTask : EntityBase
{
    [SugarColumn(ColumnName = "task_type", Length = 64, IsNullable = false)]
    public string TaskType { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "payload", Length = 2000, IsNullable = true)]
    public string? Payload { get; set; }

    /// <summary>0 排队中，1 执行中，2 成功，3 失败，4 已取消。</summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; }

    [SugarColumn(ColumnName = "retry_count", IsNullable = false)]
    public int RetryCount { get; set; }

    [SugarColumn(ColumnName = "result", Length = 2000, IsNullable = true)]
    public string? Result { get; set; }

    [SugarColumn(ColumnName = "error", Length = 2000, IsNullable = true)]
    public string? Error { get; set; }

    [SugarColumn(ColumnName = "started_at", IsNullable = true)]
    public DateTime? StartedAt { get; set; }

    [SugarColumn(ColumnName = "finished_at", IsNullable = true)]
    public DateTime? FinishedAt { get; set; }
}

/// <summary>敏感词词库。</summary>
[SugarTable("sys_sensitive_word")]
[SugarIndex("ix_sys_sensitive_word_status", nameof(Status), OrderByType.Asc)]
public class SysSensitiveWord : EntityBase
{
    [SugarColumn(ColumnName = "word", Length = 64, IsNullable = false)]
    public string Word { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "category", Length = 64, IsNullable = true)]
    public string? Category { get; set; }

    /// <summary>1 启用，0 禁用。</summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    [SugarColumn(ColumnName = "remark", Length = 256, IsNullable = true)]
    public string? Remark { get; set; }
}
