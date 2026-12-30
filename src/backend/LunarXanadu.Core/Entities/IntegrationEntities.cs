// ------------------------------------------------------------
// 文件说明：核心实体——系统集成与运维支撑数据表模型（领域事件日志、邮件发送日志/模板、IP 归属地、数据库备份、日志归档）。
// 主要职责：记录领域事件总线发布的事件负载与处理结果（支持按月分表查询）、邮件发送与模板渲染数据、IPv4 CIDR 归属地规则、SQLite 备份文件元数据以及过期日志归档文件信息。
// ------------------------------------------------------------
using SqlSugar;

namespace LunarXanadu.Core.Entities;

/// <summary>
/// 领域事件日志（sys_domain_event，开启分表时按月写入 sys_domain_event_yyyyMM）。事件总线每次发布领域事件都会落库一条记录，保存事件类型、序列化负载、处理状态与错误摘要，供管理端分页检索和故障排查。
/// </summary>
[SugarTable("sys_domain_event")]
[SugarIndex("ix_sys_domain_event_name", nameof(EventName), OrderByType.Asc)]
public class SysDomainEvent : EntityBase
{
    /// <summary>
    /// 领域事件名称，取发布事件对象的 CLR 类型名（如 LoginSucceededEvent、JobExecutedEvent），用于按事件类型过滤和索引。
    /// </summary>
    [SugarColumn(ColumnName = "event_name", Length = 128, IsNullable = false)]
    public string EventName { get; set; } = string.Empty;

    /// <summary>
    /// 事件负载的 JSON 文本（按 Web 命名规则序列化，超长截断到 4000 字符），用于查看事件内容或排查处理失败，不保存大对象。
    /// </summary>
    [SugarColumn(ColumnName = "payload", Length = 4000, IsNullable = true)]
    public string? Payload { get; set; }

    /// <summary>
    /// 事件处理结果：1 表示事件已持久化且所有匹配的进程内处理器执行成功，0 表示至少一个处理器失败（或事件被标记失败）；失败原因见 Error。
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    /// <summary>
    /// 处理器执行失败时记录的首个错误消息摘要（最长 1000 字符）；成功时为 null。
    /// </summary>
    [SugarColumn(ColumnName = "error", Length = 1000, IsNullable = true)]
    public string? Error { get; set; }

    /// <summary>
    /// 事件实际发生（发布）的本地时间；开启领域事件分表时按该时间的年月路由到对应的月度物理表。
    /// </summary>
    [SugarColumn(ColumnName = "occurred_at", IsNullable = false)]
    public DateTime OccurredAt { get; set; } = DateTime.Now;
}

/// <summary>
/// 邮件发送日志（sys_email_log）。记录每次邮件发送的收件人、主题、正文、发送模式和最终结果；发送前先插入一条失败态记录，发送完成后回写状态、时间与错误摘要，失败也保留完整审计轨迹。
/// </summary>
[SugarTable("sys_email_log")]
public class SysEmailLog : EntityBase
{
    /// <summary>
    /// 收件人邮箱地址（经 MailAddress 格式校验并去除首尾空白），最长 256 字符。
    /// </summary>
    [SugarColumn(ColumnName = "to_address", Length = 256, IsNullable = false)]
    public string ToAddress { get; set; } = string.Empty;

    /// <summary>
    /// 邮件主题文本，最长 256 字符，可为模板渲染结果或直接传入的主题。
    /// </summary>
    [SugarColumn(ColumnName = "subject", Length = 256, IsNullable = false)]
    public string Subject { get; set; } = string.Empty;

    /// <summary>
    /// 邮件正文内容（纯文本或 HTML，由 IsHtml 决定），最长 4000 字符，用于审计与详情查看。
    /// </summary>
    [SugarColumn(ColumnName = "body", Length = 4000, IsNullable = false)]
    public string Body { get; set; } = string.Empty;

    /// <summary>
    /// 正文是否为 HTML 格式：true 按 HTML 投递，false 作为纯文本发送。
    /// </summary>
    [SugarColumn(ColumnName = "is_html", IsNullable = false)]
    public bool IsHtml { get; set; }

    /// <summary>
    /// 发送结果：1 发送成功（Smtp 真实投递成功或 Log 模式模拟成功），0 发送失败或尚未完成发送；失败原因记录在 Error。
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; }

    /// <summary>
    /// 发送失败时的异常消息（截断到 2000 字符）；发送成功后清空为 null。
    /// </summary>
    [SugarColumn(ColumnName = "error", Length = 2000, IsNullable = true)]
    public string? Error { get; set; }

    /// <summary>
    /// 实际采用的发送模式：Smtp 表示通过 SMTP 服务器真实投递，Log 表示仅记录日志模拟发送；配置值非 Smtp 时统一归一为 Log，避免误发真实邮件。
    /// </summary>
    [SugarColumn(ColumnName = "mode", Length = 16, IsNullable = true)]
    public string? Mode { get; set; }

    /// <summary>
    /// 邮件发送成功的时间；发送失败时保持为 null，可通过 UpdateTime 查看失败记录的完成时间。
    /// </summary>
    [SugarColumn(ColumnName = "sent_time", IsNullable = true)]
    public DateTime? SentTime { get; set; }
}

/// <summary>
/// 邮件模板（sys_email_template）。保存可复用的主题与正文模板，支持形如 {{name}} 的占位符在发送或预览时替换变量；模板编码在未删除记录中唯一，停用模板可查询但不允许按模板异步发送。
/// </summary>
[SugarTable("sys_email_template")]
public class SysEmailTemplate : EntityBase
{
    /// <summary>
    /// 模板业务编码，在未删除记录中唯一，用于按编码查询模板和异步发送任务定位模板。
    /// </summary>
    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 模板显示名称，用于管理端列表展示与模板选择。
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 128, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 邮件主题模板，可包含 {{变量名}} 占位符；渲染时按变量字典替换，未提供的占位符保持原样。
    /// </summary>
    [SugarColumn(ColumnName = "subject", Length = 256, IsNullable = false)]
    public string Subject { get; set; } = string.Empty;

    /// <summary>
    /// 邮件正文模板（纯文本或 HTML），可包含 {{变量名}} 占位符；渲染规则与主题一致，未匹配占位符保留。
    /// </summary>
    [SugarColumn(ColumnName = "body", Length = 4000, IsNullable = false)]
    public string Body { get; set; } = string.Empty;

    /// <summary>
    /// 模板正文是否为 HTML 格式：true 表示 HTML 邮件，false 表示纯文本邮件；按模板发送时透传给邮件发送服务。
    /// </summary>
    [SugarColumn(ColumnName = "is_html", IsNullable = false)]
    public bool IsHtml { get; set; }

    /// <summary>
    /// 模板启用状态：1 启用、0 停用；按模板异步发送时遇到非启用模板会抛出异常拒绝发送。
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    /// <summary>
    /// 模板用途或适用场景备注，最长 256 字符，可为空。
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 256, IsNullable = true)]
    public string? Remark { get; set; }
}

/// <summary>
/// IP 归属地规则（sys_ip_location）。维护 IPv4 CIDR 网段与地理位置、运营商；用于登录日志、在线会话等列表批量解析 IP，匹配时判断 IP 整数值落在 StartIp 与 EndIp 闭区间内，并优先选择范围最小的规则。
/// </summary>
[SugarTable("sys_ip_location")]
public class SysIpLocation : EntityBase
{
    /// <summary>
    /// 规范化后的 IPv4 CIDR 网段（如 192.168.1.0/24），未删除记录中保持唯一；创建和更新时按网络地址与前缀长度重新计算。
    /// </summary>
    [SugarColumn(ColumnName = "cidr", Length = 64, IsNullable = false)]
    public string Cidr { get; set; } = string.Empty;

    /// <summary>
    /// 网段起始 IPv4 地址转换成的 32 位无符号整数（以 long 存储，范围 0 到 4294967295），用于快速范围比较。
    /// </summary>
    [SugarColumn(ColumnName = "start_ip", IsNullable = false)]
    public long StartIp { get; set; }

    /// <summary>
    /// 网段结束 IPv4 地址转换成的 32 位无符号整数（含端点），与 StartIp 构成闭区间判断 IP 是否命中。
    /// </summary>
    [SugarColumn(ColumnName = "end_ip", IsNullable = false)]
    public long EndIp { get; set; }

    /// <summary>
    /// 命中该网段时展示的归属地文本（如“中国 广东 深圳”），最长 128 字符。
    /// </summary>
    [SugarColumn(ColumnName = "location", Length = 128, IsNullable = false)]
    public string Location { get; set; } = string.Empty;

    /// <summary>
    /// 运营商名称（如电信、联通、移动），可为空，最长 64 字符。
    /// </summary>
    [SugarColumn(ColumnName = "isp", Length = 64, IsNullable = true)]
    public string? Isp { get; set; }

    /// <summary>
    /// 规则启用状态：1 启用、0 停用；仅未删除且启用的规则参与 IP 归属地匹配。
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    /// <summary>
    /// 规则来源或维护备注，最长 256 字符，可为空。
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 256, IsNullable = true)]
    public string? Remark { get; set; }
}

/// <summary>
/// 数据库备份记录（sys_db_backup）。保存 SQLite 在线备份生成的 .db3 文件元数据，支持下载、从备份在线恢复以及软删除；物理文件路径受备份根目录边界校验保护，不直接暴露给前端接口。
/// </summary>
[SugarTable("sys_db_backup")]
public class SysDbBackup : EntityBase
{
    /// <summary>
    /// 备份文件名，格式为 lunarxanadu_yyyyMMddHHmmss_随机6位.db3，用于下载时的展示文件名。
    /// </summary>
    [SugarColumn(ColumnName = "file_name", Length = 256, IsNullable = false)]
    public string FileName { get; set; } = string.Empty;

    /// <summary>
    /// 备份文件在服务器上的绝对路径，位于备份配置的输出根目录内；下载和恢复前会重新校验路径边界，接口 DTO 不返回该字段。
    /// </summary>
    [SugarColumn(ColumnName = "file_path", Length = 512, IsNullable = false)]
    public string FilePath { get; set; } = string.Empty;

    /// <summary>
    /// 备份文件的实际字节数，备份完成后由文件长度回填；备份进行中的初始值为 0。
    /// </summary>
    [SugarColumn(ColumnName = "size_bytes", IsNullable = false)]
    public long SizeBytes { get; set; }

    /// <summary>
    /// 备份场景或用途备注，可为空，用于列表检索与人工识别。
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 256, IsNullable = true)]
    public string? Remark { get; set; }
}

/// <summary>
/// 日志归档记录（sys_log_archive）。记录一次把超过保留窗口的登录日志或操作日志导出为 JSON 文件的结果，包含归档文件路径、记录数及时间跨度；归档成功后原始日志会在同一事务内被物理删除。
/// </summary>
[SugarTable("sys_log_archive")]
public class SysLogArchive : EntityBase
{
    /// <summary>
    /// 归档的日志类型：login 表示登录日志（SysLoginLog），operation 表示操作日志（SysOperationLog）；仅允许这两个小写取值。
    /// </summary>
    [SugarColumn(ColumnName = "log_type", Length = 32, IsNullable = false)]
    public string LogType { get; set; } = string.Empty;

    /// <summary>
    /// 归档 JSON 文件名，格式为 {logType}_yyyyMMddHHmmss_随机6位.json，便于按日志类型和归档时间识别。
    /// </summary>
    [SugarColumn(ColumnName = "file_name", Length = 256, IsNullable = false)]
    public string FileName { get; set; } = string.Empty;

    /// <summary>
    /// 归档文件的绝对路径，位于日志归档配置的输出目录内；下载前会校验路径边界并要求物理文件仍存在。
    /// </summary>
    [SugarColumn(ColumnName = "file_path", Length = 512, IsNullable = false)]
    public string FilePath { get; set; } = string.Empty;

    /// <summary>
    /// 本次归档写入 JSON 文件的日志记录条数，对应归档文件数组的元素数量。
    /// </summary>
    [SugarColumn(ColumnName = "record_count", IsNullable = false)]
    public int RecordCount { get; set; }

    /// <summary>
    /// 本批归档日志中最早一条的业务时间：login 类型取登录时间 LoginTime，operation 类型取操作日志 CreateTime，用于展示归档时间跨度。
    /// </summary>
    [SugarColumn(ColumnName = "min_time", IsNullable = true)]
    public DateTime? MinTime { get; set; }

    /// <summary>
    /// 本批归档日志中最晚一条的业务时间：login 类型取登录时间 LoginTime，operation 类型取操作日志 CreateTime，用于展示归档时间跨度。
    /// </summary>
    [SugarColumn(ColumnName = "max_time", IsNullable = true)]
    public DateTime? MaxTime { get; set; }
}
