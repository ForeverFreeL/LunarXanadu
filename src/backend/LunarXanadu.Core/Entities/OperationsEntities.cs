// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Entities/OperationsEntities.cs（核心领域模型、DTO、通用配置与抽象接口）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using SqlSugar;

namespace LunarXanadu.Core.Entities;

/// <summary>定时任务。</summary>
[SugarTable("sys_job")]
[SugarIndex("ix_sys_job_status", nameof(Status), OrderByType.Asc)]
public class SysJob : EntityBase
{
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Cron 属性：Cron
    /// </summary>
    [SugarColumn(ColumnName = "cron", Length = 128, IsNullable = false)]
    public string Cron { get; set; } = string.Empty;

    /// <summary>
    /// Handler 属性：处理器
    /// </summary>
    [SugarColumn(ColumnName = "handler", Length = 64, IsNullable = false)]
    public string Handler { get; set; } = "noop";

    /// <summary>
    /// Payload 属性：负载
    /// </summary>
    [SugarColumn(ColumnName = "payload", Length = 1000, IsNullable = true)]
    public string? Payload { get; set; }

    /// <summary>1 启用，0 暂停。</summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    /// <summary>
    /// NextRunTime 属性：Next 运行时间
    /// </summary>
    [SugarColumn(ColumnName = "next_run_time", IsNullable = true)]
    public DateTime? NextRunTime { get; set; }

    /// <summary>
    /// LastRunTime 属性：Last 运行时间
    /// </summary>
    [SugarColumn(ColumnName = "last_run_time", IsNullable = true)]
    public DateTime? LastRunTime { get; set; }

    /// <summary>
    /// RunCount 属性：运行数量
    /// </summary>
    [SugarColumn(ColumnName = "run_count", IsNullable = false)]
    public int RunCount { get; set; }

    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 256, IsNullable = true)]
    public string? Remark { get; set; }
}

/// <summary>定时任务执行日志。</summary>
[SugarTable("sys_job_log")]
[SugarIndex("ix_sys_job_log_job_id", nameof(JobId), OrderByType.Asc)]
public class SysJobLog : EntityBase
{
    /// <summary>
    /// JobId 属性：任务编号
    /// </summary>
    [SugarColumn(ColumnName = "job_id", IsNullable = false)]
    public long JobId { get; set; }

    /// <summary>
    /// JobName 属性：任务名称
    /// </summary>
    [SugarColumn(ColumnName = "job_name", Length = 64, IsNullable = false)]
    public string JobName { get; set; } = string.Empty;

    /// <summary>
    /// Handler 属性：处理器
    /// </summary>
    [SugarColumn(ColumnName = "handler", Length = 64, IsNullable = false)]
    public string Handler { get; set; } = string.Empty;

    /// <summary>1 成功，0 失败。</summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; }

    /// <summary>
    /// StartTime 属性：启动时间
    /// </summary>
    [SugarColumn(ColumnName = "start_time", IsNullable = false)]
    public DateTime StartTime { get; set; }

    /// <summary>
    /// EndTime 属性：End 时间
    /// </summary>
    [SugarColumn(ColumnName = "end_time", IsNullable = false)]
    public DateTime EndTime { get; set; }

    /// <summary>
    /// DurationMs 属性：DurationMs
    /// </summary>
    [SugarColumn(ColumnName = "duration_ms", IsNullable = false)]
    public long DurationMs { get; set; }

    /// <summary>
    /// Result 属性：结果
    /// </summary>
    [SugarColumn(ColumnName = "result", Length = 2000, IsNullable = true)]
    public string? Result { get; set; }

    /// <summary>
    /// Error 属性：错误
    /// </summary>
    [SugarColumn(ColumnName = "error", Length = 2000, IsNullable = true)]
    public string? Error { get; set; }
}

/// <summary>后台任务队列。</summary>
[SugarTable("sys_background_task")]
[SugarIndex("ix_sys_background_task_status", nameof(Status), OrderByType.Asc)]
public class SysBackgroundTask : EntityBase
{
    /// <summary>
    /// TaskType 属性：任务类型
    /// </summary>
    [SugarColumn(ColumnName = "task_type", Length = 64, IsNullable = false)]
    public string TaskType { get; set; } = string.Empty;

    /// <summary>
    /// Payload 属性：负载
    /// </summary>
    [SugarColumn(ColumnName = "payload", Length = 2000, IsNullable = true)]
    public string? Payload { get; set; }

    /// <summary>0 排队中，1 执行中，2 成功，3 失败，4 已取消。</summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; }

    /// <summary>
    /// RetryCount 属性：重试数量
    /// </summary>
    [SugarColumn(ColumnName = "retry_count", IsNullable = false)]
    public int RetryCount { get; set; }

    /// <summary>
    /// Result 属性：结果
    /// </summary>
    [SugarColumn(ColumnName = "result", Length = 2000, IsNullable = true)]
    public string? Result { get; set; }

    /// <summary>
    /// Error 属性：错误
    /// </summary>
    [SugarColumn(ColumnName = "error", Length = 2000, IsNullable = true)]
    public string? Error { get; set; }

    /// <summary>
    /// StartedAt 属性：Started 于
    /// </summary>
    [SugarColumn(ColumnName = "started_at", IsNullable = true)]
    public DateTime? StartedAt { get; set; }

    /// <summary>
    /// FinishedAt 属性：Finished 于
    /// </summary>
    [SugarColumn(ColumnName = "finished_at", IsNullable = true)]
    public DateTime? FinishedAt { get; set; }
}

/// <summary>敏感词词库。</summary>
[SugarTable("sys_sensitive_word")]
[SugarIndex("ix_sys_sensitive_word_status", nameof(Status), OrderByType.Asc)]
public class SysSensitiveWord : EntityBase
{
    /// <summary>
    /// Word 属性：Word
    /// </summary>
    [SugarColumn(ColumnName = "word", Length = 64, IsNullable = false)]
    public string Word { get; set; } = string.Empty;

    /// <summary>
    /// Category 属性：分类
    /// </summary>
    [SugarColumn(ColumnName = "category", Length = 64, IsNullable = true)]
    public string? Category { get; set; }

    /// <summary>1 启用，0 禁用。</summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 256, IsNullable = true)]
    public string? Remark { get; set; }
}
