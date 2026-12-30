// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Entities/IntegrationEntities.cs（核心领域模型、DTO、通用配置与抽象接口）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using SqlSugar;

namespace LunarXanadu.Core.Entities;

/// <summary>领域事件日志。</summary>
[SugarTable("sys_domain_event")]
[SugarIndex("ix_sys_domain_event_name", nameof(EventName), OrderByType.Asc)]
public class SysDomainEvent : EntityBase
{
    /// <summary>
    /// EventName 属性：事件名称
    /// </summary>
    [SugarColumn(ColumnName = "event_name", Length = 128, IsNullable = false)]
    public string EventName { get; set; } = string.Empty;

    /// <summary>
    /// Payload 属性：负载
    /// </summary>
    [SugarColumn(ColumnName = "payload", Length = 4000, IsNullable = true)]
    public string? Payload { get; set; }

    /// <summary>1 成功，0 失败。</summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    /// <summary>
    /// Error 属性：错误
    /// </summary>
    [SugarColumn(ColumnName = "error", Length = 1000, IsNullable = true)]
    public string? Error { get; set; }

    /// <summary>
    /// OccurredAt 属性：Occurred 于
    /// </summary>
    [SugarColumn(ColumnName = "occurred_at", IsNullable = false)]
    public DateTime OccurredAt { get; set; } = DateTime.Now;
}

/// <summary>邮件发送日志。</summary>
[SugarTable("sys_email_log")]
public class SysEmailLog : EntityBase
{
    /// <summary>
    /// ToAddress 属性：转地址
    /// </summary>
    [SugarColumn(ColumnName = "to_address", Length = 256, IsNullable = false)]
    public string ToAddress { get; set; } = string.Empty;

    /// <summary>
    /// Subject 属性：标题
    /// </summary>
    [SugarColumn(ColumnName = "subject", Length = 256, IsNullable = false)]
    public string Subject { get; set; } = string.Empty;

    /// <summary>
    /// Body 属性：Body
    /// </summary>
    [SugarColumn(ColumnName = "body", Length = 4000, IsNullable = false)]
    public string Body { get; set; } = string.Empty;

    /// <summary>
    /// IsHtml 属性：IsHtml
    /// </summary>
    [SugarColumn(ColumnName = "is_html", IsNullable = false)]
    public bool IsHtml { get; set; }

    /// <summary>1 成功，0 失败。</summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; }

    /// <summary>
    /// Error 属性：错误
    /// </summary>
    [SugarColumn(ColumnName = "error", Length = 2000, IsNullable = true)]
    public string? Error { get; set; }

    /// <summary>
    /// Mode 属性：模式
    /// </summary>
    [SugarColumn(ColumnName = "mode", Length = 16, IsNullable = true)]
    public string? Mode { get; set; }

    /// <summary>
    /// SentTime 属性：Sent 时间
    /// </summary>
    [SugarColumn(ColumnName = "sent_time", IsNullable = true)]
    public DateTime? SentTime { get; set; }
}

/// <summary>邮件模板。</summary>
[SugarTable("sys_email_template")]
public class SysEmailTemplate : EntityBase
{
    /// <summary>
    /// Code 属性：编码
    /// </summary>
    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// Name 属性：名称
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 128, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Subject 属性：标题
    /// </summary>
    [SugarColumn(ColumnName = "subject", Length = 256, IsNullable = false)]
    public string Subject { get; set; } = string.Empty;

    /// <summary>
    /// Body 属性：Body
    /// </summary>
    [SugarColumn(ColumnName = "body", Length = 4000, IsNullable = false)]
    public string Body { get; set; } = string.Empty;

    /// <summary>
    /// IsHtml 属性：IsHtml
    /// </summary>
    [SugarColumn(ColumnName = "is_html", IsNullable = false)]
    public bool IsHtml { get; set; }

    /// <summary>
    /// Status 属性：状态
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 256, IsNullable = true)]
    public string? Remark { get; set; }
}

/// <summary>IP 归属地 CIDR 段。</summary>
[SugarTable("sys_ip_location")]
public class SysIpLocation : EntityBase
{
    /// <summary>
    /// Cidr 属性：Cidr
    /// </summary>
    [SugarColumn(ColumnName = "cidr", Length = 64, IsNullable = false)]
    public string Cidr { get; set; } = string.Empty;

    /// <summary>
    /// StartIp 属性：启动 ip
    /// </summary>
    [SugarColumn(ColumnName = "start_ip", IsNullable = false)]
    public long StartIp { get; set; }

    /// <summary>
    /// EndIp 属性：EndIp
    /// </summary>
    [SugarColumn(ColumnName = "end_ip", IsNullable = false)]
    public long EndIp { get; set; }

    /// <summary>
    /// Location 属性：位置
    /// </summary>
    [SugarColumn(ColumnName = "location", Length = 128, IsNullable = false)]
    public string Location { get; set; } = string.Empty;

    /// <summary>
    /// Isp 属性：Isp
    /// </summary>
    [SugarColumn(ColumnName = "isp", Length = 64, IsNullable = true)]
    public string? Isp { get; set; }

    /// <summary>
    /// Status 属性：状态
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 256, IsNullable = true)]
    public string? Remark { get; set; }
}

/// <summary>数据库备份记录。</summary>
[SugarTable("sys_db_backup")]
public class SysDbBackup : EntityBase
{
    /// <summary>
    /// FileName 属性：文件名称
    /// </summary>
    [SugarColumn(ColumnName = "file_name", Length = 256, IsNullable = false)]
    public string FileName { get; set; } = string.Empty;

    /// <summary>
    /// FilePath 属性：文件路径
    /// </summary>
    [SugarColumn(ColumnName = "file_path", Length = 512, IsNullable = false)]
    public string FilePath { get; set; } = string.Empty;

    /// <summary>
    /// SizeBytes 属性：尺寸 Bytes
    /// </summary>
    [SugarColumn(ColumnName = "size_bytes", IsNullable = false)]
    public long SizeBytes { get; set; }

    /// <summary>
    /// Remark 属性：备注
    /// </summary>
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

    /// <summary>
    /// FileName 属性：文件名称
    /// </summary>
    [SugarColumn(ColumnName = "file_name", Length = 256, IsNullable = false)]
    public string FileName { get; set; } = string.Empty;

    /// <summary>
    /// FilePath 属性：文件路径
    /// </summary>
    [SugarColumn(ColumnName = "file_path", Length = 512, IsNullable = false)]
    public string FilePath { get; set; } = string.Empty;

    /// <summary>
    /// RecordCount 属性：记录数量
    /// </summary>
    [SugarColumn(ColumnName = "record_count", IsNullable = false)]
    public int RecordCount { get; set; }

    /// <summary>
    /// MinTime 属性：最小值时间
    /// </summary>
    [SugarColumn(ColumnName = "min_time", IsNullable = true)]
    public DateTime? MinTime { get; set; }

    /// <summary>
    /// MaxTime 属性：最大值时间
    /// </summary>
    [SugarColumn(ColumnName = "max_time", IsNullable = true)]
    public DateTime? MaxTime { get; set; }
}
