// ------------------------------------------------------------
// 文件说明：核心实体——任务调度与内容安全相关数据表模型（定时任务、任务执行日志、后台任务队列、敏感词词库）。
// 主要职责：为进程内 Cron 定时任务调度、一次性后台任务队列（排队/执行/重试/取消）以及公告和站内消息的敏感词检测提供持久化状态与执行审计。
// ------------------------------------------------------------
using SqlSugar;

namespace LunarXanadu.Core.Entities;

/// <summary>
/// 定时任务（sys_job）。保存由进程内调度器按 Cron 表达式周期触发的任务配置；Handler 对应已注册 ITaskHandler 的名称，Payload 作为参数传入处理器，Status 与 NextRunTime 控制到期扫描与触发。
/// </summary>
[SugarTable("sys_job")]
[SugarIndex("ix_sys_job_status", nameof(Status), OrderByType.Asc)]
public class SysJob : BusinessEntityBase
{
    /// <summary>
    /// 任务名称，用于管理端列表展示及执行日志中的任务名称快照。
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 调度方式：cron 使用 5 段 Cron 表达式（默认），interval 按固定间隔秒数执行；用于支持秒级周期任务。
    /// </summary>
    [SugarColumn(ColumnName = "schedule_type", Length = 16, IsNullable = false)]
    public string ScheduleType { get; set; } = "cron";

    /// <summary>
    /// 固定间隔秒数：仅 schedule_type=interval 时生效，范围 1-86400；Cron 模式下为 null。
    /// </summary>
    [SugarColumn(ColumnName = "interval_seconds", IsNullable = true)]
    public int? IntervalSeconds { get; set; }

    /// <summary>
    /// Cron 调度表达式，由 CronSchedule 解析并计算下次执行时间；表达式在未来 5 年内无可执行时间时拒绝保存；
    /// 固定间隔模式下保存为空字符串。
    /// </summary>
    [SugarColumn(ColumnName = "cron", Length = 128, IsNullable = false)]
    public string Cron { get; set; } = string.Empty;

    /// <summary>
    /// 任务处理器名称，必须匹配已注册 ITaskHandler 的 Name（如 noop、cleanup-online-sessions、send-email），否则保存时校验失败。
    /// </summary>
    [SugarColumn(ColumnName = "handler", Length = 64, IsNullable = false)]
    public string Handler { get; set; } = "noop";

    /// <summary>
    /// 传给任务处理器的原始文本参数，通常为 JSON 文本（send-email、http-request、sql、workflow、plugin 等），
    /// 可为空；长度上限按 8000 字符设计，SQLite 底层不强制 VARCHAR 长度限制，新库由 CodeFirst 按 8000 创建。
    /// </summary>
    [SugarColumn(ColumnName = "payload", Length = 8000, IsNullable = true)]
    public string? Payload { get; set; }

    /// <summary>
    /// 调度启用状态：1 启用并参与到期扫描，0 暂停；暂停时 NextRunTime 会被清空。
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    /// <summary>
    /// 下一次计划执行时间，由 Cron 表达式从当前时间推算；暂停或删除时为 null，调度器只扫描该时间不晚于当前时间的启用任务。
    /// </summary>
    [SugarColumn(ColumnName = "next_run_time", IsNullable = true)]
    public DateTime? NextRunTime { get; set; }

    /// <summary>
    /// 最近一次实际执行开始时间；从未执行过时为 null。
    /// </summary>
    [SugarColumn(ColumnName = "last_run_time", IsNullable = true)]
    public DateTime? LastRunTime { get; set; }

    /// <summary>
    /// 任务累计执行次数，每次执行（无论手动触发还是调度触发、成功还是失败）后加 1。
    /// </summary>
    [SugarColumn(ColumnName = "run_count", IsNullable = false)]
    public int RunCount { get; set; }

    /// <summary>
    /// 任务用途或维护备注，最长 256 字符，可为空。
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 256, IsNullable = true)]
    public string? Remark { get; set; }
}

/// <summary>
/// 定时任务执行日志（sys_job_log）。每次定时任务执行写入一条记录，保存任务与处理器快照、执行结果、耗时和错误摘要；任务后续修改或删除不影响历史日志。
/// </summary>
[SugarTable("sys_job_log")]
[SugarIndex("ix_sys_job_log_job_id", nameof(JobId), OrderByType.Asc)]
public class SysJobLog : EntityBase
{
    /// <summary>
    /// 所属定时任务主键（SysJob.Id），用于按任务筛选执行历史。
    /// </summary>
    [SugarColumn(ColumnName = "job_id", IsNullable = false)]
    public long JobId { get; set; }

    /// <summary>
    /// 执行时的任务名称快照，便于任务改名或删除后仍能辨认历史执行记录。
    /// </summary>
    [SugarColumn(ColumnName = "job_name", Length = 64, IsNullable = false)]
    public string JobName { get; set; } = string.Empty;

    /// <summary>
    /// 本次执行调用的处理器名称快照。
    /// </summary>
    [SugarColumn(ColumnName = "handler", Length = 64, IsNullable = false)]
    public string Handler { get; set; } = string.Empty;

    /// <summary>
    /// 执行结果：1 表示处理器执行成功，0 表示处理器未找到或执行过程抛出异常；失败详情见 Error。
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; }

    /// <summary>
    /// 本次执行开始时间，写入任务日志并用于更新任务的 LastRunTime。
    /// </summary>
    [SugarColumn(ColumnName = "start_time", IsNullable = false)]
    public DateTime StartTime { get; set; }

    /// <summary>
    /// 本次执行结束时间，包含处理器执行与结果整理阶段，通常晚于或等于 StartTime。
    /// </summary>
    [SugarColumn(ColumnName = "end_time", IsNullable = false)]
    public DateTime EndTime { get; set; }

    /// <summary>
    /// 本次执行耗时，单位为毫秒，由 Stopwatch 测量并写入。
    /// </summary>
    [SugarColumn(ColumnName = "duration_ms", IsNullable = false)]
    public long DurationMs { get; set; }

    /// <summary>
    /// 处理器返回的结果文本，超过 2000 字符时截断；成功时记录，失败时可为空。
    /// </summary>
    [SugarColumn(ColumnName = "result", Length = 2000, IsNullable = true)]
    public string? Result { get; set; }

    /// <summary>
    /// 执行失败时的异常消息摘要，超过 2000 字符时截断；成功时为 null。
    /// </summary>
    [SugarColumn(ColumnName = "error", Length = 2000, IsNullable = true)]
    public string? Error { get; set; }

    /// <summary>
    /// 本次执行使用的参数摘要：对敏感字段脱敏并截断到 1000 字符后记录，用于审计与排查且不暴露密钥明文。
    /// </summary>
    [SugarColumn(ColumnName = "request_summary", Length = 1000, IsNullable = true)]
    public string? RequestSummary { get; set; }
}

/// <summary>
/// 后台任务队列（sys_background_task）。记录一次性异步任务从入队到结束的完整生命周期；创建时落库为排队状态并投入内存队列，后台 Worker 执行时更新为执行中/成功/失败，支持取消排队任务和重新入队失败/已取消任务。
/// </summary>
[SugarTable("sys_background_task")]
[SugarIndex("ix_sys_background_task_status", nameof(Status), OrderByType.Asc)]
public class SysBackgroundTask : EntityBase
{
    /// <summary>
    /// 后台任务类型，必须匹配已注册 ITaskHandler 的 Name（如 send-email、send-email-template），决定实际执行逻辑。
    /// </summary>
    [SugarColumn(ColumnName = "task_type", Length = 64, IsNullable = false)]
    public string TaskType { get; set; } = string.Empty;

    /// <summary>
    /// 任务参数原始文本（通常为 JSON，如邮件收件人、主题和正文或 http-request/sql/workflow 配置），可为空，按 8000 字符上限设计。
    /// </summary>
    [SugarColumn(ColumnName = "payload", Length = 8000, IsNullable = true)]
    public string? Payload { get; set; }

    /// <summary>
    /// 任务状态：0 排队中、1 执行中、2 执行成功、3 执行失败、4 已取消；仅排队中任务可取消，失败或已取消任务可重新入队。
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; }

    /// <summary>
    /// 任务已开始执行的次数：首次开始执行时由 0 递增为 1，重新入队后再次执行继续累加，并非只统计失败重试次数。
    /// </summary>
    [SugarColumn(ColumnName = "retry_count", IsNullable = false)]
    public int RetryCount { get; set; }

    /// <summary>
    /// 执行成功时处理器返回的结果文本，超过 2000 字符时截断；失败、取消或排队时可为空。
    /// </summary>
    [SugarColumn(ColumnName = "result", Length = 2000, IsNullable = true)]
    public string? Result { get; set; }

    /// <summary>
    /// 执行失败时的异常消息摘要（最多 2000 字符）；执行成功时清空为 null。
    /// </summary>
    [SugarColumn(ColumnName = "error", Length = 2000, IsNullable = true)]
    public string? Error { get; set; }

    /// <summary>
    /// 本轮执行开始时间；排队中、重新入队后或执行被取消回退到排队态时为 null。
    /// </summary>
    [SugarColumn(ColumnName = "started_at", IsNullable = true)]
    public DateTime? StartedAt { get; set; }

    /// <summary>
    /// 任务到达终态（成功、失败或已取消）的时间；排队中、执行中或重新入队后为 null。
    /// </summary>
    [SugarColumn(ColumnName = "finished_at", IsNullable = true)]
    public DateTime? FinishedAt { get; set; }
}

/// <summary>
/// 自定义任务处理器（sys_job_handler）：管理员在页面配置的任务类型模板，绑定一个内置/插件基础执行器
/// （如 http-request、sql、workflow、plugin、shell-command），通过字段定义生成任务参数表单，
/// 通过 payload_template 中的 {{字段名}} 占位符把表单参数映射为基础执行器的最终参数，无需改代码即可新增定时/后台任务类型。
/// </summary>
[SugarTable("sys_job_handler")]
[SugarIndex("ux_sys_job_handler_code", nameof(TenantId), OrderByType.Asc, nameof(Code), OrderByType.Asc, true)]
public class SysJobHandler : EntityBase
{
    /// <summary>自定义处理器编码：小写字母开头，仅允许小写字母、数字、下划线与短横线，创建任务时写入 SysJob.Handler / 后台任务 TaskType，全局唯一。</summary>
    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    /// <summary>自定义处理器显示名称，用于任务处理器下拉与列表展示，最长 64 字符。</summary>
    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>自定义处理器用途说明，展示在任务处理器下拉与新建任务选择提示中，可为空，最长 256 字符。</summary>
    [SugarColumn(ColumnName = "description", Length = 256, IsNullable = true)]
    public string? Description { get; set; }

    /// <summary>处理器分类标签（默认“自定义”），用于管理端展示与分组，最长 32 字符。</summary>
    [SugarColumn(ColumnName = "category", Length = 32, IsNullable = false)]
    public string Category { get; set; } = "自定义";

    /// <summary>基础执行器名称：必须指向内置或插件任务处理器（如 http-request、sql、workflow、plugin、shell-command），禁止指向自定义处理器避免递归。</summary>
    [SugarColumn(ColumnName = "base_handler", Length = 64, IsNullable = false)]
    public string BaseHandler { get; set; } = string.Empty;

    /// <summary>基础执行器参数模板 JSON：支持 {{字段名}} 占位符，整值占位时保留字段类型，留空则把任务参数原样传给基础执行器。</summary>
    [SugarColumn(ColumnName = "payload_template", IsNullable = true, ColumnDataType = "TEXT")]
    public string? PayloadTemplate { get; set; }

    /// <summary>任务参数表单字段定义 JSON 数组（TaskHandlerFieldDto 列表），管理端据此动态渲染新建任务表单并校验必填项。</summary>
    [SugarColumn(ColumnName = "fields_json", IsNullable = true, ColumnDataType = "TEXT")]
    public string? FieldsJson { get; set; }

    /// <summary>启用状态：1 启用并出现在任务处理器列表，0 停用（已有任务执行失败，不能用于新建任务）。</summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    /// <summary>展示排序值，数值越小越靠前，仅影响处理器列表与下拉选项展示顺序。</summary>
    [SugarColumn(ColumnName = "sort", IsNullable = false)]
    public int Sort { get; set; }

    /// <summary>备注说明，可选，最长 256 字符。</summary>
    [SugarColumn(ColumnName = "remark", Length = 256, IsNullable = true)]
    public string? Remark { get; set; }
}

/// <summary>
/// 敏感词词库（sys_sensitive_word）。用于公告标题/正文、站内消息等文本的敏感词检测与替换（命中词替换为 ***）；Word 在未删除记录中唯一，仅启用词条参与检查，匹配时忽略大小写。
/// </summary>
[SugarTable("sys_sensitive_word")]
[SugarIndex("ix_sys_sensitive_word_status", nameof(Status), OrderByType.Asc)]
public class SysSensitiveWord : EntityBase
{
    /// <summary>
    /// 需要拦截的敏感词文本，创建和更新时去除首尾空白并在未删除记录中唯一；检测时按不区分大小写方式匹配。
    /// </summary>
    [SugarColumn(ColumnName = "word", Length = 64, IsNullable = false)]
    public string Word { get; set; } = string.Empty;

    /// <summary>
    /// 敏感词分类标签（如广告、辱骂等，由业务自定义），可为空，仅用于检索归类，不影响匹配逻辑。
    /// </summary>
    [SugarColumn(ColumnName = "category", Length = 64, IsNullable = true)]
    public string? Category { get; set; }

    /// <summary>
    /// 词条启用状态：1 启用、0 禁用；仅未删除且启用的词条参与敏感词检查和内容拦截。
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    /// <summary>
    /// 词条来源、审核或维护备注，最长 256 字符，可为空。
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 256, IsNullable = true)]
    public string? Remark { get; set; }
}
