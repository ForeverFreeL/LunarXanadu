using System.ComponentModel.DataAnnotations;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Core.Dtos;

#region 定时任务

public class JobQuery : PagedQuery
{
    public int? Status { get; set; }
}

public class JobDto
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Cron { get; set; } = string.Empty;
    public string Handler { get; set; } = string.Empty;
    public string? Payload { get; set; }
    public int Status { get; set; }
    public DateTime? NextRunTime { get; set; }
    public DateTime? LastRunTime { get; set; }
    public int RunCount { get; set; }
    public string? Remark { get; set; }
    public string CreateBy { get; set; } = string.Empty;
    public DateTime CreateTime { get; set; }
    public DateTime? UpdateTime { get; set; }
}

public class SaveJobRequest
{
    [Required(ErrorMessage = "任务名称不能为空")]
    [StringLength(64, ErrorMessage = "任务名称长度不能超过 64")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "Cron 表达式不能为空")]
    [StringLength(128, ErrorMessage = "Cron 表达式长度不能超过 128")]
    public string Cron { get; set; } = string.Empty;

    [Required(ErrorMessage = "任务处理器不能为空")]
    [StringLength(64, ErrorMessage = "任务处理器长度不能超过 64")]
    public string Handler { get; set; } = "noop";

    [StringLength(1000, ErrorMessage = "任务参数长度不能超过 1000")]
    public string? Payload { get; set; }

    [Range(0, 1, ErrorMessage = "状态仅支持 0（暂停）或 1（启用）")]
    public int Status { get; set; } = 1;

    [StringLength(256, ErrorMessage = "备注长度不能超过 256")]
    public string? Remark { get; set; }
}

public class JobLogQuery : PagedQuery
{
    public long? JobId { get; set; }
    public int? Status { get; set; }
}

public class JobLogDto
{
    public long Id { get; set; }
    public long JobId { get; set; }
    public string JobName { get; set; } = string.Empty;
    public string Handler { get; set; } = string.Empty;
    public int Status { get; set; }
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
    public long DurationMs { get; set; }
    public string? Result { get; set; }
    public string? Error { get; set; }
}

public class CronPreviewRequest
{
    [Required(ErrorMessage = "Cron 表达式不能为空")]
    [StringLength(128, ErrorMessage = "Cron 表达式长度不能超过 128")]
    public string Cron { get; set; } = string.Empty;
}

public class CronPreviewDto
{
    public string Cron { get; set; } = string.Empty;
    public List<DateTime> NextRuns { get; set; } = [];
}

public class TaskHandlerDto
{
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
}

#endregion

#region 后台任务

public class BackgroundTaskQuery : PagedQuery
{
    public int? Status { get; set; }
    public string? TaskType { get; set; }
}

public class BackgroundTaskDto
{
    public long Id { get; set; }
    public string TaskType { get; set; } = string.Empty;
    public string? Payload { get; set; }
    public int Status { get; set; }
    public int RetryCount { get; set; }
    public string? Result { get; set; }
    public string? Error { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? FinishedAt { get; set; }
    public string CreateBy { get; set; } = string.Empty;
    public DateTime CreateTime { get; set; }
}

public class CreateBackgroundTaskRequest
{
    [Required(ErrorMessage = "任务类型不能为空")]
    [StringLength(64, ErrorMessage = "任务类型长度不能超过 64")]
    public string TaskType { get; set; } = string.Empty;

    [StringLength(2000, ErrorMessage = "任务参数长度不能超过 2000")]
    public string? Payload { get; set; }
}

#endregion

#region 服务监控

public class DiskMonitorDto
{
    public string Name { get; set; } = string.Empty;
    public string? DriveFormat { get; set; }
    public double TotalGb { get; set; }
    public double FreeGb { get; set; }
    public double UsagePercent { get; set; }
}

public class ServerMonitorDto
{
    public string MachineName { get; set; } = string.Empty;
    public string OsDescription { get; set; } = string.Empty;
    public string FrameworkDescription { get; set; } = string.Empty;
    public int ProcessorCount { get; set; }
    public int ProcessId { get; set; }
    public DateTime ServerTime { get; set; }
    public DateTime StartTime { get; set; }
    public double UptimeSeconds { get; set; }
    public double CpuUsagePercent { get; set; }
    public double WorkingSetMb { get; set; }
    public double PrivateMemoryMb { get; set; }
    public double GcHeapMb { get; set; }
    public int ThreadCount { get; set; }
    public long TotalAvailableMemoryMb { get; set; }
    public List<DiskMonitorDto> Disks { get; set; } = [];
}

#endregion

#region 敏感词

public class SensitiveWordQuery : PagedQuery
{
    public int? Status { get; set; }
    public string? Category { get; set; }
}

public class SensitiveWordDto
{
    public long Id { get; set; }
    public string Word { get; set; } = string.Empty;
    public string? Category { get; set; }
    public int Status { get; set; }
    public string? Remark { get; set; }
    public string CreateBy { get; set; } = string.Empty;
    public DateTime CreateTime { get; set; }
    public DateTime? UpdateTime { get; set; }
}

public class SaveSensitiveWordRequest
{
    [Required(ErrorMessage = "敏感词不能为空")]
    [StringLength(64, ErrorMessage = "敏感词长度不能超过 64")]
    public string Word { get; set; } = string.Empty;

    [StringLength(64, ErrorMessage = "分类长度不能超过 64")]
    public string? Category { get; set; }

    [Range(0, 1, ErrorMessage = "状态仅支持 0（禁用）或 1（启用）")]
    public int Status { get; set; } = 1;

    [StringLength(256, ErrorMessage = "备注长度不能超过 256")]
    public string? Remark { get; set; }
}

public class SensitiveCheckRequest
{
    [Required(ErrorMessage = "检测文本不能为空")]
    [StringLength(10000, ErrorMessage = "检测文本长度不能超过 10000")]
    public string Text { get; set; } = string.Empty;
}

public class SensitiveCheckResultDto
{
    public string Text { get; set; } = string.Empty;
    public bool Hit { get; set; }
    public List<string> MatchedWords { get; set; } = [];
    public string FilteredText { get; set; } = string.Empty;
}

#endregion

#region 小工具

public class ToolTextRequest
{
    [Required(ErrorMessage = "文本不能为空")]
    [StringLength(20000, ErrorMessage = "文本长度不能超过 20000")]
    public string Text { get; set; } = string.Empty;
}

public class ToolHashRequest
{
    [Required(ErrorMessage = "文本不能为空")]
    [StringLength(20000, ErrorMessage = "文本长度不能超过 20000")]
    public string Text { get; set; } = string.Empty;

    [Required(ErrorMessage = "哈希算法不能为空")]
    [StringLength(16, ErrorMessage = "哈希算法长度不能超过 16")]
    public string Algorithm { get; set; } = "SHA256";
}

public class ToolTextResultDto
{
    public string Result { get; set; } = string.Empty;
}

public class ToolHashResultDto
{
    public string Algorithm { get; set; } = string.Empty;
    public string Result { get; set; } = string.Empty;
}

#endregion
