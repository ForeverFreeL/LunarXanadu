// ------------------------------------------------------------
// 文件说明：运维与系统工具相关 DTO 集合，供 JobsController（api/system/jobs）、
//           BackgroundTasksController（api/monitor/tasks）、ServerMonitorController（api/monitor/server）、
//           SensitiveWordsController（api/system/sensitive-words）、ToolsController（api/tools）
//           以及 JobService、BackgroundTaskService、ServerMonitorService、SensitiveWordService、ToolService 使用。
// 内容分组：
//   1. 定时任务配置、Cron 预览、执行日志与处理器清单；
//   2. 后台任务队列查询、创建与执行记录；
//   3. 服务器与磁盘实时监控快照；
//   4. 敏感词词库维护与文本检测/过滤；
//   5. 开发小工具（文本编解码/哈希）通用请求与结果。
// ------------------------------------------------------------
using System.ComponentModel.DataAnnotations;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Core.Dtos;

#region 定时任务

/// <summary>
/// 定时任务分页查询参数，对应 <c>GET api/system/jobs</c>。
/// 继承 PagedQuery 的分页字段，Keyword 可模糊匹配任务名称、Cron 表达式、处理器名称或备注。
/// </summary>
public class JobQuery : PagedQuery
{
    /// <summary>任务状态筛选，可选：1=启用（参与调度），0=暂停；为 null 时不筛选。</summary>
    public int? Status { get; set; }
}

/// <summary>
/// 定时任务配置响应 DTO（SysJob），用于任务列表、详情回显及新增/编辑后的数据查看，
/// 同时展示调度配置、运行统计与审计信息。
/// </summary>
public class JobDto
{
    /// <summary>定时任务主键编号。</summary>
    public long Id { get; set; }
    /// <summary>任务名称，最长 64 字符。</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>调度方式：cron=5 段 Cron 表达式，interval=固定间隔秒数执行。</summary>
    public string ScheduleType { get; set; } = "cron";
    /// <summary>固定间隔秒数（1-86400），仅 scheduleType=interval 时有值，Cron 模式为 null。</summary>
    public int? IntervalSeconds { get; set; }
    /// <summary>
    /// 5 段 Cron 表达式（格式：分 时 日 月 周，如 <c>0 2 * * *</c>），最长 128 字符；
    /// 服务端按 CronSchedule 解析，用于计算下一次执行时间；固定间隔模式下为空字符串。
    /// </summary>
    public string Cron { get; set; } = string.Empty;
    /// <summary>
    /// 任务处理器名称（对应已注册 ITaskHandler.Name，忽略大小写路由），如 noop、cleanup-online-sessions、
    /// cleanup-finished-tasks、send-email、send-email-template、simulate-error 等。
    /// </summary>
    public string Handler { get; set; } = string.Empty;
    /// <summary>传给处理器的业务参数文本，可为 JSON 字符串（如 send-email 的收件人/主题/正文参数），最长 1000 字符。</summary>
    public string? Payload { get; set; }
    /// <summary>任务状态：1=启用（后台调度器会按 NextRunTime 扫描执行），0=暂停。</summary>
    public int Status { get; set; }
    /// <summary>下次计划执行时间；暂停任务为 null，手动立即执行不会改动该时间。</summary>
    public DateTime? NextRunTime { get; set; }
    /// <summary>最近一次执行开始时间；从未执行过时为 null。</summary>
    public DateTime? LastRunTime { get; set; }
    /// <summary>累计执行次数（手动执行与调度触发均递增 1），初始为 0。</summary>
    public int RunCount { get; set; }
    /// <summary>任务备注说明，可选，最长 256 字符。</summary>
    public string? Remark { get; set; }
    /// <summary>创建任务的操作人账号。</summary>
    public string CreateBy { get; set; } = string.Empty;
    /// <summary>任务创建时间。</summary>
    public DateTime CreateTime { get; set; }
    /// <summary>任务最近更新时间；未修改过时为 null。</summary>
    public DateTime? UpdateTime { get; set; }
}

/// <summary>
/// 新建或编辑定时任务请求体，对应 <c>POST api/system/jobs</c> 与 <c>PUT api/system/jobs/{id}</c>。
/// 服务端会校验 Handler 已注册、Cron 表达式可解析且未来 5 年内存在可执行时间；
/// 状态为启用时自动计算 NextRunTime，暂停时清空 NextRunTime。
/// </summary>
public class SaveJobRequest
{
    /// <summary>任务名称，必填，最长 64 字符。</summary>
    [Required(ErrorMessage = "任务名称不能为空")]
    [StringLength(64, ErrorMessage = "任务名称长度不能超过 64")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 调度方式，可选：cron（默认，5 段 Cron 表达式）或 interval（固定间隔秒数）；不支持其他取值。
    /// </summary>
    [StringLength(16, ErrorMessage = "调度方式长度不能超过 16")]
    public string ScheduleType { get; set; } = "cron";

    /// <summary>
    /// 固定间隔秒数，范围 1-86400；仅 scheduleType=interval 时必填，Cron 模式忽略。
    /// </summary>
    [Range(1, 86400, ErrorMessage = "执行间隔秒数必须在 1-86400 之间")]
    public int? IntervalSeconds { get; set; }

    /// <summary>
    /// 5 段 Cron 表达式（分 时 日 月 周），最长 128 字符；仅 cron 模式必填，格式非法或未来 5 年无可执行时间会抛出业务异常。
    /// </summary>
    [StringLength(128, ErrorMessage = "Cron 表达式长度不能超过 128")]
    public string Cron { get; set; } = string.Empty;

    /// <summary>
    /// 任务处理器名称，必填，最长 64 字符，默认 <c>"noop"</c>；必须存在于已注册 ITaskHandler 集合中
    /// （忽略大小写匹配），否则创建/更新被拒绝。
    /// </summary>
    [Required(ErrorMessage = "任务处理器不能为空")]
    [StringLength(64, ErrorMessage = "任务处理器长度不能超过 64")]
    public string Handler { get; set; } = "noop";

    /// <summary>
    /// 任务业务参数，推荐 JSON 文本；http-request、sql、workflow、plugin 等配置化处理器使用各自 JSON 结构，
    /// 可选，最长 8000 字符；空白内容保存为 null。
    /// </summary>
    [StringLength(8000, ErrorMessage = "任务参数长度不能超过 8000")]
    public string? Payload { get; set; }

    /// <summary>任务状态：0=暂停，1=启用，仅支持这两个值，默认 1；启用时计算下次执行时间。</summary>
    [Range(0, 1, ErrorMessage = "状态仅支持 0（暂停）或 1（启用）")]
    public int Status { get; set; } = 1;

    /// <summary>任务备注，可选，最长 256 字符。</summary>
    [StringLength(256, ErrorMessage = "备注长度不能超过 256")]
    public string? Remark { get; set; }
}

/// <summary>
/// 定时任务执行日志分页查询参数，对应 <c>GET api/system/jobs/logs</c>。
/// 继承 PagedQuery 的分页字段，Keyword 可模糊匹配任务名称、处理器、执行结果或错误信息。
/// </summary>
public class JobLogQuery : PagedQuery
{
    /// <summary>按定时任务编号筛选执行日志，可选；为 null 时不筛选。</summary>
    public long? JobId { get; set; }
    /// <summary>按执行结果筛选，可选：1=成功，0=失败；为 null 时不筛选。</summary>
    public int? Status { get; set; }
}

/// <summary>
/// 定时任务执行日志响应 DTO（SysJobLog），用于执行日志列表查询，
/// 也作为 <c>POST api/system/jobs/{id}/run</c> 立即执行接口的返回体。
/// </summary>
public class JobLogDto
{
    /// <summary>执行日志主键编号。</summary>
    public long Id { get; set; }
    /// <summary>关联的定时任务主键编号（SysJob.Id）。</summary>
    public long JobId { get; set; }
    /// <summary>执行时的任务名称快照，避免任务后续改名影响历史日志可读性。</summary>
    public string JobName { get; set; } = string.Empty;
    /// <summary>本次实际执行的处理器名称。</summary>
    public string Handler { get; set; } = string.Empty;
    /// <summary>执行结果状态：1=成功，0=失败（处理器缺失或执行抛出异常）。</summary>
    public int Status { get; set; }
    /// <summary>本次执行开始时间。</summary>
    public DateTime StartTime { get; set; }
    /// <summary>本次执行结束时间。</summary>
    public DateTime EndTime { get; set; }
    /// <summary>执行耗时，单位毫秒（由 Stopwatch 测量处理器调用耗时）。</summary>
    public long DurationMs { get; set; }
    /// <summary>处理器返回的结果文本（超过 2000 字符会被截断）；执行失败时为 null。</summary>
    public string? Result { get; set; }
    /// <summary>执行失败时的异常消息（超过 2000 字符会被截断）；成功时为 null。</summary>
    public string? Error { get; set; }
    /// <summary>
    /// 本次执行使用的参数摘要：对 token、密码等敏感字段脱敏并截断到 1000 字符，便于审计排查且不暴露密钥明文。
    /// </summary>
    public string? RequestSummary { get; set; }
}

/// <summary>
/// Cron 表达式校验与预览请求体，对应 <c>POST api/system/jobs/cron/preview</c>，
/// 供任务编辑页在保存前确认表达式合法性与最近执行计划。
/// </summary>
public class CronPreviewRequest
{
    /// <summary>待校验的 5 段 Cron 表达式（分 时 日 月 周），必填，最长 128 字符；无法解析时返回业务异常。</summary>
    [Required(ErrorMessage = "Cron 表达式不能为空")]
    [StringLength(128, ErrorMessage = "Cron 表达式长度不能超过 128")]
    public string Cron { get; set; } = string.Empty;
}

/// <summary>
/// Cron 表达式预览结果 DTO，返回去除首尾空白的表达式及未来 5 次执行时间，
/// 用于校验调度表达式并展示接下来几次触发时间点。
/// </summary>
public class CronPreviewDto
{
    /// <summary>去除首尾空白后的 Cron 表达式原文。</summary>
    public string Cron { get; set; } = string.Empty;
    /// <summary>
    /// 从当前时间起计算的未来最多 5 次执行时间（服务器本地时间）；若表达式格式错误或未来 5 年内
    /// 没有任何可执行时间点，接口会抛出业务异常而不会返回空列表。
    /// </summary>
    public List<DateTime> NextRuns { get; set; } = [];
}

/// <summary>
/// 已注册任务处理器信息 DTO，用于 <c>GET api/system/jobs/handlers</c> 与
/// <c>GET api/monitor/tasks/handlers</c>，帮助管理端选择定时任务 Handler 或后台任务 TaskType。
/// </summary>
public class TaskHandlerDto
{
    /// <summary>
    /// 处理器名称（ITaskHandler.Name），即定时任务 Handler / 后台任务 TaskType 需填写的值，
    /// 如 noop、cleanup-online-sessions、http-request、sql、workflow、plugin、send-email 等（插件处理器带 plugin- 前缀）。
    /// </summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>处理器用途说明；需要参数的处理器会在此描述 Payload JSON 字段结构（如 to/subject/body/isHtml/account）。</summary>
    public string Description { get; set; } = string.Empty;
    /// <summary>处理器分类标签（基础、网络、数据库、编排、扩展等），用于管理端展示与分组。</summary>
    public string Category { get; set; } = "基础";
    /// <summary>风险等级：low=低风险、medium=中风险、high=高风险；高风险处理器需要 system:job:advanced 权限。</summary>
    public string RiskLevel { get; set; } = "low";
    /// <summary>参数 JSON 示例文本；管理端新建任务时用于预填参数表单字段。</summary>
    public string? PayloadExample { get; set; }
    /// <summary>
    /// 参数字段定义列表；为空时管理端回退为原始文本参数输入框，非空时按字段类型动态渲染参数表单。
    /// </summary>
    public List<TaskHandlerFieldDto> Fields { get; set; } = new();
    /// <summary>是否为管理员在页面配置的自定义任务处理器：true 时来自 sys_job_handler，不能作为另一个自定义处理器的基础执行器。</summary>
    public bool IsCustom { get; set; }
}

/// <summary>
/// 配置化任务处理器的参数字段定义 DTO：声明字段键、显示标签、输入类型、是否必填与占位说明，
/// 供定时任务与后台任务新建弹窗动态渲染参数表单并组装 Payload JSON。
/// </summary>
public class TaskHandlerFieldDto
{
    /// <summary>字段键名，对应最终 JSON 参数对象的属性名。</summary>
    public string Key { get; set; } = string.Empty;
    /// <summary>字段显示标签。</summary>
    public string Label { get; set; } = string.Empty;
    /// <summary>字段输入类型：string、textarea、number、boolean、select、json；默认 string。</summary>
    public string Type { get; set; } = "string";
    /// <summary>是否必填：前端表单校验与后端创建校验均会检查必填字段。</summary>
    public bool Required { get; set; }
    /// <summary>输入框占位提示文本，可为空。</summary>
    public string? Placeholder { get; set; }
    /// <summary>选择类型字段的可选项列表；非 select 类型时为空。</summary>
    public List<string>? Options { get; set; }
    /// <summary>字段补充说明，展示在输入控件下方帮助用户正确填写。</summary>
    public string? Help { get; set; }
}

/// <summary>
/// 自定义任务处理器响应 DTO（SysJobHandler）：返回编码、名称、基础执行器、继承的风险等级、参数模板与字段定义，
/// 供定时任务页“处理器管理”列表与编辑弹窗使用。
/// </summary>
public class CustomJobHandlerDto
{
    /// <summary>自定义任务处理器主键编号。</summary>
    public long Id { get; set; }
    /// <summary>处理器编码，创建定时任务时写入 Handler 字段。</summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>处理器显示名称。</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>处理器用途说明。</summary>
    public string? Description { get; set; }
    /// <summary>处理器分类标签。</summary>
    public string Category { get; set; } = "自定义";
    /// <summary>基础执行器名称（内置或插件任务处理器）。</summary>
    public string BaseHandler { get; set; } = string.Empty;
    /// <summary>继承自基础执行器的风险等级：low/medium/high。</summary>
    public string RiskLevel { get; set; } = "low";
    /// <summary>基础执行器参数模板 JSON 文本，支持 {{字段名}} 占位符。</summary>
    public string? PayloadTemplate { get; set; }
    /// <summary>任务参数字段定义列表，用于动态渲染新建任务弹窗的表单。</summary>
    public List<TaskHandlerFieldDto> Fields { get; set; } = new();
    /// <summary>启用状态：1 启用、0 停用。</summary>
    public int Status { get; set; }
    /// <summary>展示排序值。</summary>
    public int Sort { get; set; }
    /// <summary>备注说明。</summary>
    public string? Remark { get; set; }
    /// <summary>创建时间。</summary>
    public DateTime CreateTime { get; set; }
    /// <summary>最后更新时间。</summary>
    public DateTime? UpdateTime { get; set; }
}

/// <summary>
/// 新增或编辑自定义任务处理器请求体：编码仅在新增时可设置且不可与内置/插件处理器重复，
/// 基础执行器必须存在，参数模板与字段定义保存前校验格式；高风险基础执行器需要高级任务权限。
/// </summary>
public class CustomJobHandlerSaveRequest
{
    /// <summary>处理器编码：小写字母开头，仅允许小写字母、数字、下划线和短横线，长度 2-64。</summary>
    [Required(ErrorMessage = "处理器编码不能为空")]
    [StringLength(64, ErrorMessage = "处理器编码长度不能超过 64")]
    [RegularExpression("^[a-z][a-z0-9_-]{1,63}$", ErrorMessage = "处理器编码需以小写字母开头，仅允许小写字母、数字、下划线和短横线")]
    public string Code { get; set; } = string.Empty;
    /// <summary>处理器显示名称，必填，最长 64 字符。</summary>
    [Required(ErrorMessage = "处理器名称不能为空")]
    [StringLength(64, ErrorMessage = "处理器名称长度不能超过 64")]
    public string Name { get; set; } = string.Empty;
    /// <summary>处理器用途说明，可选，最长 256 字符。</summary>
    [StringLength(256, ErrorMessage = "处理器说明长度不能超过 256")]
    public string? Description { get; set; }
    /// <summary>处理器分类标签，可选，最长 32 字符，默认“自定义”。</summary>
    [StringLength(32, ErrorMessage = "分类长度不能超过 32")]
    public string? Category { get; set; }
    /// <summary>基础执行器名称，必填，必须指向内置或插件任务处理器。</summary>
    [Required(ErrorMessage = "基础执行器不能为空")]
    [StringLength(64, ErrorMessage = "基础执行器长度不能超过 64")]
    public string BaseHandler { get; set; } = string.Empty;
    /// <summary>基础执行器参数模板 JSON 文本，可选，支持 {{字段名}} 占位符；留空则直接传递任务参数。</summary>
    [StringLength(12000, ErrorMessage = "参数模板长度不能超过 12000")]
    public string? PayloadTemplate { get; set; }
    /// <summary>任务参数字段定义列表，最多 30 个字段。</summary>
    public List<TaskHandlerFieldDto>? Fields { get; set; }
    /// <summary>启用状态：1 启用、0 停用，默认启用。</summary>
    [Range(0, 1, ErrorMessage = "状态仅支持 0（停用）或 1（启用）")]
    public int Status { get; set; } = 1;
    /// <summary>展示排序值，数值越小越靠前，默认 0。</summary>
    public int Sort { get; set; }
    /// <summary>备注说明，可选，最长 256 字符。</summary>
    [StringLength(256, ErrorMessage = "备注长度不能超过 256")]
    public string? Remark { get; set; }
}

#endregion

#region 后台任务

/// <summary>
/// 后台任务分页查询参数，对应 <c>GET api/monitor/tasks</c>。
/// 继承 PagedQuery 的分页字段，Keyword 可模糊匹配任务类型、负载内容或创建人。
/// </summary>
public class BackgroundTaskQuery : PagedQuery
{
    /// <summary>
    /// 任务状态筛选，可选：0=排队中，1=执行中，2=成功，3=失败，4=已取消；为 null 时不筛选。
    /// </summary>
    public int? Status { get; set; }
    /// <summary>任务类型（处理器名称）精确筛选，可选，如 send-email、cleanup-finished-tasks。</summary>
    public string? TaskType { get; set; }
}

/// <summary>
/// 后台任务响应 DTO（SysBackgroundTask），用于后台任务队列列表与详情展示，
/// 包含任务状态、重试次数、执行结果、错误与起止时间。
/// </summary>
public class BackgroundTaskDto
{
    /// <summary>后台任务主键编号。</summary>
    public long Id { get; set; }
    /// <summary>任务类型，即已注册处理器名称（ITaskHandler.Name），如 noop、send-email、simulate-error。</summary>
    public string TaskType { get; set; } = string.Empty;
    /// <summary>提交任务时的负载文本（通常为 JSON 参数），最长 2000 字符，可为空。</summary>
    public string? Payload { get; set; }
    /// <summary>任务状态编码：0=排队中，1=执行中，2=成功，3=失败，4=已取消。</summary>
    public int Status { get; set; }
    /// <summary>
    /// 已被工作线程抢占执行的累计次数：每次从排队进入执行时加 1（首次执行也计数），
    /// 重试接口会重置回排队状态但不重置该计数。
    /// </summary>
    public int RetryCount { get; set; }
    /// <summary>执行成功时的处理器返回结果（超过 2000 字符会被截断）；未完成或失败时为 null。</summary>
    public string? Result { get; set; }
    /// <summary>执行失败时的错误摘要（超过 2000 字符会被截断）；成功或未完成时为 null。</summary>
    public string? Error { get; set; }
    /// <summary>最近一次开始执行的时间；排队中、待重试或已取消重置时为 null。</summary>
    public DateTime? StartedAt { get; set; }
    /// <summary>到达终态（成功、失败或取消）的时间；仍在排队/执行中时为 null。</summary>
    public DateTime? FinishedAt { get; set; }
    /// <summary>创建/提交任务的用户账号（自动补投任务可能为系统标识）。</summary>
    public string CreateBy { get; set; } = string.Empty;
    /// <summary>任务创建并首次入队的时间。</summary>
    public DateTime CreateTime { get; set; }
}

/// <summary>
/// 手动创建后台任务请求体，对应 <c>POST api/monitor/tasks</c>；
/// 服务端校验 TaskType 必须是已注册的处理器名称，写入排队状态后立即投递到后台任务队列。
/// </summary>
public class CreateBackgroundTaskRequest
{
    /// <summary>
    /// 任务类型（处理器名称），必填，最长 64 字符；需与已注册 ITaskHandler.Name 匹配（忽略大小写），
    /// 如 send-email、send-email-template、cleanup-online-sessions、noop。
    /// </summary>
    [Required(ErrorMessage = "任务类型不能为空")]
    [StringLength(64, ErrorMessage = "任务类型长度不能超过 64")]
    public string TaskType { get; set; } = string.Empty;

    /// <summary>
    /// 任务负载参数，可选，最长 8000 字符；通常为 JSON 文本，具体字段由处理器约定
    /// （如 send-email 需要 to/subject/body/isHtml/account，http-request/sql/workflow/plugin 使用各自 JSON 配置）；空白内容保存为 null。
    /// </summary>
    [StringLength(8000, ErrorMessage = "任务参数长度不能超过 8000")]
    public string? Payload { get; set; }
}

#endregion

#region 服务监控

/// <summary>
/// 单个已就绪磁盘卷的监控指标，属于 ServerMonitorDto.Disks 列表项。
/// 仅统计 IsReady 且总容量大于 0 的驱动器，单位换算按 1 GB = 1024 MB 计算并保留两位小数。
/// </summary>
public class DiskMonitorDto
{
    /// <summary>磁盘卷名/盘符，如 <c>C:\</c>。</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>文件系统格式，如 NTFS、FAT32、ext4。</summary>
    public string? DriveFormat { get; set; }
    /// <summary>磁盘卷总容量，单位 GB（GiB，保留两位小数）。</summary>
    public double TotalGb { get; set; }
    /// <summary>磁盘卷当前可用空间，单位 GB（GiB，保留两位小数）。</summary>
    public double FreeGb { get; set; }
    /// <summary>已用空间占比，单位百分比（0-100，按 1 - 可用/总量 计算，保留两位小数）。</summary>
    public double UsagePercent { get; set; }
}

/// <summary>
/// 当前后端 API 进程所在主机与进程的实时监控快照，对应 <c>GET api/monitor/server</c>
/// （需 Server.View 权限），供后台服务器监控页面轮询展示。
/// </summary>
public class ServerMonitorDto
{
    /// <summary>服务器主机名（Environment.MachineName）。</summary>
    public string MachineName { get; set; } = string.Empty;
    /// <summary>操作系统描述（RuntimeInformation.OSDescription）。</summary>
    public string OsDescription { get; set; } = string.Empty;
    /// <summary>.NET 运行时版本描述（RuntimeInformation.FrameworkDescription）。</summary>
    public string FrameworkDescription { get; set; } = string.Empty;
    /// <summary>主机逻辑处理器核数（Environment.ProcessorCount）。</summary>
    public int ProcessorCount { get; set; }
    /// <summary>当前后端 API 进程的操作系统进程号（PID）。</summary>
    public int ProcessId { get; set; }
    /// <summary>采集快照时的服务器本地时间。</summary>
    public DateTime ServerTime { get; set; }
    /// <summary>当前后端进程的启动时间。</summary>
    public DateTime StartTime { get; set; }
    /// <summary>当前后端进程已运行时长，单位秒（保留 1 位小数）。</summary>
    public double UptimeSeconds { get; set; }
    /// <summary>
    /// 当前进程级 CPU 使用率，单位百分比（0-100，保留两位小数）；通过约 200 毫秒采样窗口内
    /// 进程 CPU 时间增量除以（采样时长 × 逻辑核数）估算并钳制到 0-100。
    /// </summary>
    public double CpuUsagePercent { get; set; }
    /// <summary>进程工作集内存（物理内存占用），单位 MB（保留两位小数）。</summary>
    public double WorkingSetMb { get; set; }
    /// <summary>进程私有内存大小，单位 MB（保留两位小数）。</summary>
    public double PrivateMemoryMb { get; set; }
    /// <summary>当前托管 GC 堆占用内存（GC.GetTotalMemory(false)），单位 MB（保留两位小数）。</summary>
    public double GcHeapMb { get; set; }
    /// <summary>当前进程的活动线程数量。</summary>
    public int ThreadCount { get; set; }
    /// <summary>当前进程感知到的可用物理内存总量（GC.GetGCMemoryInfo().TotalAvailableMemoryBytes 换算），单位 MB。</summary>
    public long TotalAvailableMemoryMb { get; set; }
    /// <summary>本机所有已就绪磁盘卷的监控指标列表；不可访问或未挂载的驱动器会被跳过。</summary>
    public List<DiskMonitorDto> Disks { get; set; } = [];
}

#endregion

#region 敏感词

/// <summary>
/// 敏感词分页查询参数，对应 <c>GET api/system/sensitive-words</c>。
/// 继承 PagedQuery 的分页字段，Keyword 可模糊匹配敏感词、分类或备注。
/// </summary>
public class SensitiveWordQuery : PagedQuery
{
    /// <summary>状态筛选，可选：1=启用（参与检测），0=禁用；为 null 时不筛选。</summary>
    public int? Status { get; set; }
    /// <summary>分类精确筛选，可选；提交值会去除首尾空白后参与比较（如“广告”“辱骂”等自定义分类）。</summary>
    public string? Category { get; set; }
}

/// <summary>
/// 敏感词词条响应 DTO（SysSensitiveWord），用于词库列表与详情展示；
/// 仅未删除且启用的词条参与内容检测与发布拦截。
/// </summary>
public class SensitiveWordDto
{
    /// <summary>敏感词词条主键编号。</summary>
    public long Id { get; set; }
    /// <summary>敏感词文本，最长 64 字符；在未删除词条中唯一，匹配时不区分大小写。</summary>
    public string Word { get; set; } = string.Empty;
    /// <summary>自定义分类（如广告、辱骂、政治等），可为空，最长 64 字符。</summary>
    public string? Category { get; set; }
    /// <summary>词条状态：1=启用，0=禁用；仅启用词条参与检测与发布/发送拦截。</summary>
    public int Status { get; set; }
    /// <summary>词条备注，可选，最长 256 字符。</summary>
    public string? Remark { get; set; }
    /// <summary>创建词条的操作人账号。</summary>
    public string CreateBy { get; set; } = string.Empty;
    /// <summary>词条创建时间。</summary>
    public DateTime CreateTime { get; set; }
    /// <summary>最近一次更新时间；创建后未修改过则为 null。</summary>
    public DateTime? UpdateTime { get; set; }
}

/// <summary>
/// 新建或编辑敏感词请求体，对应 <c>POST api/system/sensitive-words</c> 与
/// <c>PUT api/system/sensitive-words/{id}</c>；服务端会 Trim 后校验词条非空且未删除范围内唯一。
/// </summary>
public class SaveSensitiveWordRequest
{
    /// <summary>敏感词文本，必填，最长 64 字符；保存前去除首尾空白并与其它未删除词条查重（不区分大小写匹配）。</summary>
    [Required(ErrorMessage = "敏感词不能为空")]
    [StringLength(64, ErrorMessage = "敏感词长度不能超过 64")]
    public string Word { get; set; } = string.Empty;

    /// <summary>分类标签，可选，最长 64 字符；纯空白内容保存为 null。</summary>
    [StringLength(64, ErrorMessage = "分类长度不能超过 64")]
    public string? Category { get; set; }

    /// <summary>词条状态：0=禁用，1=启用，仅支持这两个值，默认 1（启用）。</summary>
    [Range(0, 1, ErrorMessage = "状态仅支持 0（禁用）或 1（启用）")]
    public int Status { get; set; } = 1;

    /// <summary>词条备注，可选，最长 256 字符。</summary>
    [StringLength(256, ErrorMessage = "备注长度不能超过 256")]
    public string? Remark { get; set; }
}

/// <summary>
/// 敏感词文本检测请求体，对应 <c>POST api/system/sensitive-words/check</c>，
/// 使用全部启用且未删除词条进行不区分大小写的子串匹配，不修改任何数据。
/// </summary>
public class SensitiveCheckRequest
{
    /// <summary>待检测文本，必填，最长 10000 字符。</summary>
    [Required(ErrorMessage = "检测文本不能为空")]
    [StringLength(10000, ErrorMessage = "检测文本长度不能超过 10000")]
    public string Text { get; set; } = string.Empty;
}

/// <summary>
/// 敏感词文本检测结果 DTO，返回是否命中、命中词列表及掩码过滤后的文本，
/// 供内容编辑页提示或预览合规过滤效果。
/// </summary>
public class SensitiveCheckResultDto
{
    /// <summary>原始待检测文本（原样返回）。</summary>
    public string Text { get; set; } = string.Empty;
    /// <summary>是否命中至少一个启用的敏感词。</summary>
    public bool Hit { get; set; }
    /// <summary>命中的启用敏感词列表（去重，不区分大小写匹配）。</summary>
    public List<string> MatchedWords { get; set; } = [];
    /// <summary>将命中敏感词按词长从长到短依次替换为 <c>***</c>（不区分大小写）后的文本。</summary>
    public string FilteredText { get; set; } = string.Empty;
}

#endregion

#region 小工具

/// <summary>
/// 文本类小工具通用请求体，用于 <c>POST api/tools/base64/encode</c>、base64/decode、
/// url/encode、url/decode 接口。
/// </summary>
public class ToolTextRequest
{
    /// <summary>
    /// 待处理的输入文本，必填，最长 20000 字符：编码接口传入原文，解码接口传入 Base64 或 URL 编码字符串
    /// （解码前会去除首尾空白）。
    /// </summary>
    [Required(ErrorMessage = "文本不能为空")]
    [StringLength(20000, ErrorMessage = "文本长度不能超过 20000")]
    public string Text { get; set; } = string.Empty;
}

/// <summary>
/// 摘要哈希计算请求体，对应 <c>POST api/tools/hash</c>。
/// </summary>
public class ToolHashRequest
{
    /// <summary>待计算摘要的原文，必填，最长 20000 字符；服务端按 UTF-8 编码为字节后计算哈希。</summary>
    [Required(ErrorMessage = "文本不能为空")]
    [StringLength(20000, ErrorMessage = "文本长度不能超过 20000")]
    public string Text { get; set; } = string.Empty;

    /// <summary>
    /// 哈希算法名称，必填，最长 16 字符，默认 <c>"SHA256"</c>；支持 MD5、SHA1、SHA256、SHA512，
    /// 忽略大小写和连字符（如 sha-256 等价于 SHA256），其他值抛出业务异常。
    /// </summary>
    [Required(ErrorMessage = "哈希算法不能为空")]
    [StringLength(16, ErrorMessage = "哈希算法长度不能超过 16")]
    public string Algorithm { get; set; } = "SHA256";
}

/// <summary>
/// 文本类小工具（Base64/URL 编解码）统一响应 DTO。
/// </summary>
public class ToolTextResultDto
{
    /// <summary>处理后的结果文本（编码后的字符串或解码还原的明文）。</summary>
    public string Result { get; set; } = string.Empty;
}

/// <summary>
/// 摘要哈希计算结果响应 DTO，对应 <c>POST api/tools/hash</c>。
/// </summary>
public class ToolHashResultDto
{
    /// <summary>规范化后的算法名称（去除空白与连字符并转大写），如 MD5、SHA1、SHA256、SHA512。</summary>
    public string Algorithm { get; set; } = string.Empty;
    /// <summary>摘要结果的小写十六进制字符串，长度由算法决定（MD5 32 位、SHA1 40 位、SHA256 64 位、SHA512 128 位）。</summary>
    public string Result { get; set; } = string.Empty;
}

#endregion
