// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Dtos/OperationsDtos.cs（核心领域模型、DTO、通用配置与抽象接口）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.ComponentModel.DataAnnotations;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Core.Dtos;

#region 定时任务

/// <summary>
/// JobQuery：数据传输对象（src/backend/LunarXanadu.Core/Dtos/OperationsDtos.cs）
/// </summary>
public class JobQuery : PagedQuery
{
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int? Status { get; set; }
}

/// <summary>
/// JobDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/OperationsDtos.cs）
/// </summary>
public class JobDto
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>
    /// Cron 属性：Cron
    /// </summary>
    public string Cron { get; set; } = string.Empty;
    /// <summary>
    /// Handler 属性：处理器
    /// </summary>
    public string Handler { get; set; } = string.Empty;
    /// <summary>
    /// Payload 属性：负载
    /// </summary>
    public string? Payload { get; set; }
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int Status { get; set; }
    /// <summary>
    /// NextRunTime 属性：Next 运行时间
    /// </summary>
    public DateTime? NextRunTime { get; set; }
    /// <summary>
    /// LastRunTime 属性：Last 运行时间
    /// </summary>
    public DateTime? LastRunTime { get; set; }
    /// <summary>
    /// RunCount 属性：运行数量
    /// </summary>
    public int RunCount { get; set; }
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
/// SaveJobRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/OperationsDtos.cs）
/// </summary>
public class SaveJobRequest
{
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    [Required(ErrorMessage = "任务名称不能为空")]
    [StringLength(64, ErrorMessage = "任务名称长度不能超过 64")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Cron 属性：Cron
    /// </summary>
    [Required(ErrorMessage = "Cron 表达式不能为空")]
    [StringLength(128, ErrorMessage = "Cron 表达式长度不能超过 128")]
    public string Cron { get; set; } = string.Empty;

    /// <summary>
    /// Handler 属性：处理器
    /// </summary>
    [Required(ErrorMessage = "任务处理器不能为空")]
    [StringLength(64, ErrorMessage = "任务处理器长度不能超过 64")]
    public string Handler { get; set; } = "noop";

    /// <summary>
    /// Payload 属性：负载
    /// </summary>
    [StringLength(1000, ErrorMessage = "任务参数长度不能超过 1000")]
    public string? Payload { get; set; }

    /// <summary>
    /// Status 属性：状态
    /// </summary>
    [Range(0, 1, ErrorMessage = "状态仅支持 0（暂停）或 1（启用）")]
    public int Status { get; set; } = 1;

    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    [StringLength(256, ErrorMessage = "备注长度不能超过 256")]
    public string? Remark { get; set; }
}

/// <summary>
/// JobLogQuery：数据传输对象（src/backend/LunarXanadu.Core/Dtos/OperationsDtos.cs）
/// </summary>
public class JobLogQuery : PagedQuery
{
    /// <summary>
    /// JobId 属性：任务编号
    /// </summary>
    public long? JobId { get; set; }
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int? Status { get; set; }
}

/// <summary>
/// JobLogDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/OperationsDtos.cs）
/// </summary>
public class JobLogDto
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    public long Id { get; set; }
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
    /// Status 属性：状态
    /// </summary>
    public int Status { get; set; }
    /// <summary>
    /// StartTime 属性：启动时间
    /// </summary>
    public DateTime StartTime { get; set; }
    /// <summary>
    /// EndTime 属性：End 时间
    /// </summary>
    public DateTime EndTime { get; set; }
    /// <summary>
    /// DurationMs 属性：DurationMs
    /// </summary>
    public long DurationMs { get; set; }
    /// <summary>
    /// Result 属性：结果
    /// </summary>
    public string? Result { get; set; }
    /// <summary>
    /// Error 属性：错误
    /// </summary>
    public string? Error { get; set; }
}

/// <summary>
/// CronPreviewRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/OperationsDtos.cs）
/// </summary>
public class CronPreviewRequest
{
    /// <summary>
    /// Cron 属性：Cron
    /// </summary>
    [Required(ErrorMessage = "Cron 表达式不能为空")]
    [StringLength(128, ErrorMessage = "Cron 表达式长度不能超过 128")]
    public string Cron { get; set; } = string.Empty;
}

/// <summary>
/// CronPreviewDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/OperationsDtos.cs）
/// </summary>
public class CronPreviewDto
{
    /// <summary>
    /// Cron 属性：Cron
    /// </summary>
    public string Cron { get; set; } = string.Empty;
    /// <summary>
    /// NextRuns 属性：NextRuns
    /// </summary>
    public List<DateTime> NextRuns { get; set; } = [];
}

/// <summary>
/// TaskHandlerDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/OperationsDtos.cs）
/// </summary>
public class TaskHandlerDto
{
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>
    /// Description 属性：描述
    /// </summary>
    public string Description { get; set; } = string.Empty;
}

#endregion

#region 后台任务

/// <summary>
/// BackgroundTaskQuery：数据传输对象（src/backend/LunarXanadu.Core/Dtos/OperationsDtos.cs）
/// </summary>
public class BackgroundTaskQuery : PagedQuery
{
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int? Status { get; set; }
    /// <summary>
    /// TaskType 属性：任务类型
    /// </summary>
    public string? TaskType { get; set; }
}

/// <summary>
/// BackgroundTaskDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/OperationsDtos.cs）
/// </summary>
public class BackgroundTaskDto
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// TaskType 属性：任务类型
    /// </summary>
    public string TaskType { get; set; } = string.Empty;
    /// <summary>
    /// Payload 属性：负载
    /// </summary>
    public string? Payload { get; set; }
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int Status { get; set; }
    /// <summary>
    /// RetryCount 属性：重试数量
    /// </summary>
    public int RetryCount { get; set; }
    /// <summary>
    /// Result 属性：结果
    /// </summary>
    public string? Result { get; set; }
    /// <summary>
    /// Error 属性：错误
    /// </summary>
    public string? Error { get; set; }
    /// <summary>
    /// StartedAt 属性：Started 于
    /// </summary>
    public DateTime? StartedAt { get; set; }
    /// <summary>
    /// FinishedAt 属性：Finished 于
    /// </summary>
    public DateTime? FinishedAt { get; set; }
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
/// CreateBackgroundTaskRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/OperationsDtos.cs）
/// </summary>
public class CreateBackgroundTaskRequest
{
    /// <summary>
    /// TaskType 属性：任务类型
    /// </summary>
    [Required(ErrorMessage = "任务类型不能为空")]
    [StringLength(64, ErrorMessage = "任务类型长度不能超过 64")]
    public string TaskType { get; set; } = string.Empty;

    /// <summary>
    /// Payload 属性：负载
    /// </summary>
    [StringLength(2000, ErrorMessage = "任务参数长度不能超过 2000")]
    public string? Payload { get; set; }
}

#endregion

#region 服务监控

/// <summary>
/// DiskMonitorDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/OperationsDtos.cs）
/// </summary>
public class DiskMonitorDto
{
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>
    /// DriveFormat 属性：Drive 格式化
    /// </summary>
    public string? DriveFormat { get; set; }
    /// <summary>
    /// TotalGb 属性：总数 Gb
    /// </summary>
    public double TotalGb { get; set; }
    /// <summary>
    /// FreeGb 属性：FreeGb
    /// </summary>
    public double FreeGb { get; set; }
    /// <summary>
    /// UsagePercent 属性：UsagePercent
    /// </summary>
    public double UsagePercent { get; set; }
}

/// <summary>
/// ServerMonitorDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/OperationsDtos.cs）
/// </summary>
public class ServerMonitorDto
{
    /// <summary>
    /// MachineName 属性：Machine 名称
    /// </summary>
    public string MachineName { get; set; } = string.Empty;
    /// <summary>
    /// OsDescription 属性：Os 描述
    /// </summary>
    public string OsDescription { get; set; } = string.Empty;
    /// <summary>
    /// FrameworkDescription 属性：Framework 描述
    /// </summary>
    public string FrameworkDescription { get; set; } = string.Empty;
    /// <summary>
    /// ProcessorCount 属性：Processor 数量
    /// </summary>
    public int ProcessorCount { get; set; }
    /// <summary>
    /// ProcessId 属性：Process 编号
    /// </summary>
    public int ProcessId { get; set; }
    /// <summary>
    /// ServerTime 属性：服务端时间
    /// </summary>
    public DateTime ServerTime { get; set; }
    /// <summary>
    /// StartTime 属性：启动时间
    /// </summary>
    public DateTime StartTime { get; set; }
    /// <summary>
    /// UptimeSeconds 属性：UptimeSeconds
    /// </summary>
    public double UptimeSeconds { get; set; }
    /// <summary>
    /// CpuUsagePercent 属性：CpuUsagePercent
    /// </summary>
    public double CpuUsagePercent { get; set; }
    /// <summary>
    /// WorkingSetMb 属性：Working 设置 Mb
    /// </summary>
    public double WorkingSetMb { get; set; }
    /// <summary>
    /// PrivateMemoryMb 属性：PrivateMemoryMb
    /// </summary>
    public double PrivateMemoryMb { get; set; }
    /// <summary>
    /// GcHeapMb 属性：GcHeapMb
    /// </summary>
    public double GcHeapMb { get; set; }
    /// <summary>
    /// ThreadCount 属性：Thread 数量
    /// </summary>
    public int ThreadCount { get; set; }
    /// <summary>
    /// TotalAvailableMemoryMb 属性：总数 Available Memory Mb
    /// </summary>
    public long TotalAvailableMemoryMb { get; set; }
    /// <summary>
    /// Disks 属性：Disks
    /// </summary>
    public List<DiskMonitorDto> Disks { get; set; } = [];
}

#endregion

#region 敏感词

/// <summary>
/// SensitiveWordQuery：数据传输对象（src/backend/LunarXanadu.Core/Dtos/OperationsDtos.cs）
/// </summary>
public class SensitiveWordQuery : PagedQuery
{
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int? Status { get; set; }
    /// <summary>
    /// Category 属性：分类
    /// </summary>
    public string? Category { get; set; }
}

/// <summary>
/// SensitiveWordDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/OperationsDtos.cs）
/// </summary>
public class SensitiveWordDto
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// Word 属性：Word
    /// </summary>
    public string Word { get; set; } = string.Empty;
    /// <summary>
    /// Category 属性：分类
    /// </summary>
    public string? Category { get; set; }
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
/// SaveSensitiveWordRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/OperationsDtos.cs）
/// </summary>
public class SaveSensitiveWordRequest
{
    /// <summary>
    /// Word 属性：Word
    /// </summary>
    [Required(ErrorMessage = "敏感词不能为空")]
    [StringLength(64, ErrorMessage = "敏感词长度不能超过 64")]
    public string Word { get; set; } = string.Empty;

    /// <summary>
    /// Category 属性：分类
    /// </summary>
    [StringLength(64, ErrorMessage = "分类长度不能超过 64")]
    public string? Category { get; set; }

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
/// SensitiveCheckRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/OperationsDtos.cs）
/// </summary>
public class SensitiveCheckRequest
{
    /// <summary>
    /// Text 属性：Text
    /// </summary>
    [Required(ErrorMessage = "检测文本不能为空")]
    [StringLength(10000, ErrorMessage = "检测文本长度不能超过 10000")]
    public string Text { get; set; } = string.Empty;
}

/// <summary>
/// SensitiveCheckResultDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/OperationsDtos.cs）
/// </summary>
public class SensitiveCheckResultDto
{
    /// <summary>
    /// Text 属性：Text
    /// </summary>
    public string Text { get; set; } = string.Empty;
    /// <summary>
    /// Hit 属性：Hit
    /// </summary>
    public bool Hit { get; set; }
    /// <summary>
    /// MatchedWords 属性：MatchedWords
    /// </summary>
    public List<string> MatchedWords { get; set; } = [];
    /// <summary>
    /// FilteredText 属性：FilteredText
    /// </summary>
    public string FilteredText { get; set; } = string.Empty;
}

#endregion

#region 小工具

/// <summary>
/// ToolTextRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/OperationsDtos.cs）
/// </summary>
public class ToolTextRequest
{
    /// <summary>
    /// Text 属性：Text
    /// </summary>
    [Required(ErrorMessage = "文本不能为空")]
    [StringLength(20000, ErrorMessage = "文本长度不能超过 20000")]
    public string Text { get; set; } = string.Empty;
}

/// <summary>
/// ToolHashRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/OperationsDtos.cs）
/// </summary>
public class ToolHashRequest
{
    /// <summary>
    /// Text 属性：Text
    /// </summary>
    [Required(ErrorMessage = "文本不能为空")]
    [StringLength(20000, ErrorMessage = "文本长度不能超过 20000")]
    public string Text { get; set; } = string.Empty;

    /// <summary>
    /// Algorithm 属性：Algorithm
    /// </summary>
    [Required(ErrorMessage = "哈希算法不能为空")]
    [StringLength(16, ErrorMessage = "哈希算法长度不能超过 16")]
    public string Algorithm { get; set; } = "SHA256";
}

/// <summary>
/// ToolTextResultDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/OperationsDtos.cs）
/// </summary>
public class ToolTextResultDto
{
    /// <summary>
    /// Result 属性：结果
    /// </summary>
    public string Result { get; set; } = string.Empty;
}

/// <summary>
/// ToolHashResultDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/OperationsDtos.cs）
/// </summary>
public class ToolHashResultDto
{
    /// <summary>
    /// Algorithm 属性：Algorithm
    /// </summary>
    public string Algorithm { get; set; } = string.Empty;
    /// <summary>
    /// Result 属性：结果
    /// </summary>
    public string Result { get; set; } = string.Empty;
}

#endregion
