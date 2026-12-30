// ------------------------------------------------------------
// 文件说明：集成与运维能力相关 DTO 集合，供 DomainEventsController（api/monitor/events）、
//           EmailsController（api/system/emails）、EmailTemplatesController（api/system/email-templates）、
//           IpLocationsController（api/system/ip-locations）、BackupsController（api/monitor/backups）、
//           LogsController（api/system/logs）及对应应用服务与进程内事件总线使用。
// 内容分组：
//   1. 领域事件日志与登录/消息/后台任务/定时任务/邮件等领域事件载荷；
//   2. 邮件发送日志、当前邮件配置与直接发送请求；
//   3. 邮件模板维护、占位符预览渲染与按模板发送请求；
//   4. IPv4 CIDR 归属地规则维护与 IP 查询结果；
//   5. SQLite 数据库备份记录与创建请求；
//   6. 登录/操作日志归档请求、查询与归档记录。
// ------------------------------------------------------------
using System.ComponentModel.DataAnnotations;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Core.Dtos;

#region 领域事件

/// <summary>
/// 领域事件记录分页查询参数，对应 <c>GET api/monitor/events</c>。
/// 服务端会合并所有已存在的月度事件分表并按当前租户过滤，继承 PagedQuery 的分页字段，
/// Keyword 可同时模糊匹配事件名、事件载荷与错误信息。
/// </summary>
public class DomainEventQuery : PagedQuery
{
    /// <summary>事件名筛选，可选，按 LIKE 模糊匹配（如 LoginSucceededEvent、MessageSentEvent）。</summary>
    public string? EventName { get; set; }
    /// <summary>事件处理状态筛选，可选：1=成功，0=失败；为 null 时不筛选。</summary>
    public int? Status { get; set; }
}

/// <summary>
/// 领域事件记录响应 DTO（SysDomainEvent），用于运维监控页面展示事件总线落库的事件名称、
/// 载荷快照、处理结果与异常信息。
/// </summary>
public class DomainEventDto
{
    /// <summary>事件记录主键编号（月度分表内自增，跨分表不保证全局唯一）。</summary>
    public long Id { get; set; }
    /// <summary>事件类型名称，通常为领域事件类名，最长 128 字符。</summary>
    public string EventName { get; set; } = string.Empty;
    /// <summary>事件载荷 JSON 字符串，保存发布时的事件字段快照，可为空。</summary>
    public string? Payload { get; set; }
    /// <summary>事件处理状态：1=成功，0=失败。</summary>
    public int Status { get; set; }
    /// <summary>事件处理失败时的错误摘要，最长 1000 字符；成功时为 null。</summary>
    public string? Error { get; set; }
    /// <summary>事件发生时间（业务时间），默认在事件记录创建时写入服务器本地时间。</summary>
    public DateTime OccurredAt { get; set; }
    /// <summary>事件记录落库时间。</summary>
    public DateTime CreateTime { get; set; }
}

/// <summary>
/// 登录成功领域事件载荷：本地账号密码、LDAP、OAuth、扫码等所有登录方式成功后由 AuthService 发布。
/// 当前由 LoginSucceededEventHandler 消费并输出结构化审计日志，同时由事件总线写入领域事件表，
/// 后续可扩展站内消息、统计等订阅方。
/// </summary>
public class LoginSucceededEvent
{
    /// <summary>登录成功的用户主键编号（SysUser.Id）。</summary>
    public long UserId { get; set; }
    /// <summary>登录用户账号。</summary>
    public string Account { get; set; } = string.Empty;
    /// <summary>本次登录来源客户端 IP（由请求上下文解析，可为空）。</summary>
    public string? Ip { get; set; }
    /// <summary>登录成功时间（服务器本地时间）。</summary>
    public DateTime LoginTime { get; set; }
}

/// <summary>
/// 站内消息发送领域事件载荷：MessageService 发送新消息或重新发送历史消息后发布，
/// 记录发送标题、实际接收人数与发送人，供审计、统计等订阅方消费。
/// </summary>
public class MessageSentEvent
{
    /// <summary>所发送站内消息的标题。</summary>
    public string Title { get; set; } = string.Empty;
    /// <summary>本次实际生成消息的接收人数（群发为去重后的有效接收人数，重新发送为 1）。</summary>
    public int ReceiverCount { get; set; }
    /// <summary>发送人用户编号（发送接口为当前登录用户，重新发送接口同样为当前操作者）。</summary>
    public long SenderId { get; set; }
    /// <summary>消息发送/重发完成时间。</summary>
    public DateTime SentTime { get; set; }
}

/// <summary>
/// 后台任务完成领域事件载荷：BackgroundTaskService 在任务到达成功或失败终态后发布，
/// 携带任务编号、类型、结果与完成时间，供监控告警或统计订阅方感知异步任务结果。
/// </summary>
public class BackgroundTaskFinishedEvent
{
    /// <summary>后台任务主键编号（SysBackgroundTask.Id）。</summary>
    public long TaskId { get; set; }
    /// <summary>任务类型，即处理器名称（如 noop、send-email、send-email-template、simulate-error 等）。</summary>
    public string TaskType { get; set; } = string.Empty;
    /// <summary>任务是否执行成功：true=成功（状态 2），false=失败（状态 3）。</summary>
    public bool Success { get; set; }
    /// <summary>失败时的错误摘要；成功时为 null。</summary>
    public string? Error { get; set; }
    /// <summary>任务到达终态的时间。</summary>
    public DateTime FinishedTime { get; set; }
}

/// <summary>
/// 定时任务执行领域事件载荷：JobService 每次手动立即执行或到期调度执行后发布，
/// 无论成功失败都会发布，供审计、告警或统计订阅方消费。
/// </summary>
public class JobExecutedEvent
{
    /// <summary>定时任务主键编号（SysJob.Id）。</summary>
    public long JobId { get; set; }
    /// <summary>任务名称。</summary>
    public string JobName { get; set; } = string.Empty;
    /// <summary>实际执行的任务处理器名称（ITaskHandler.Name）。</summary>
    public string Handler { get; set; } = string.Empty;
    /// <summary>执行结果：true=成功（执行日志状态 1），false=失败（执行日志状态 0）。</summary>
    public bool Success { get; set; }
    /// <summary>失败时的异常消息；成功时为 null。</summary>
    public string? Error { get; set; }
    /// <summary>本次执行结束时间。</summary>
    public DateTime ExecutedTime { get; set; }
}

/// <summary>
/// 邮件发送领域事件载荷：EmailService 每次发送邮件后（无论成功失败、Smtp 真实发送或 Log 模拟发送）
/// 都会发布，日志落库后用于审计、通知等订阅方感知发送结果。
/// </summary>
public class EmailSentEvent
{
    /// <summary>对应的邮件发送日志主键编号（SysEmailLog.Id）。</summary>
    public long EmailId { get; set; }
    /// <summary>收件人邮箱地址（规范化后的单个地址）。</summary>
    public string ToAddress { get; set; } = string.Empty;
    /// <summary>邮件主题。</summary>
    public string Subject { get; set; } = string.Empty;
    /// <summary>是否发送成功：true=成功，false=失败；Log 模式模拟发送也视为成功。</summary>
    public bool Success { get; set; }
    /// <summary>发送失败时的错误摘要（最多 2000 字符）；成功时为 null。</summary>
    public string? Error { get; set; }
    /// <summary>本次发送处理完成时间（成功时为实际 SentTime，失败时同样记录用于审计）。</summary>
    public DateTime SentTime { get; set; }
}

#endregion

#region 邮件

/// <summary>
/// 邮件发送日志分页查询参数，对应 <c>GET api/system/emails</c>。
/// 继承 PagedQuery 的分页字段，Keyword 可模糊匹配收件人地址、主题或正文。
/// </summary>
public class EmailLogQuery : PagedQuery
{
    /// <summary>发送状态筛选，可选：1=成功，0=失败；为 null 时不筛选。</summary>
    public int? Status { get; set; }
}

/// <summary>
/// 邮件发送日志响应 DTO（SysEmailLog），用于发送记录分页与详情展示，
/// 同时作为直接发送、按模板发送接口成功后的返回体。
/// </summary>
public class EmailLogDto
{
    /// <summary>邮件发送日志主键编号。</summary>
    public long Id { get; set; }
    /// <summary>收件人邮箱地址（单个地址，最长 256 字符）。</summary>
    public string ToAddress { get; set; } = string.Empty;
    /// <summary>邮件主题，最长 256 字符。</summary>
    public string Subject { get; set; } = string.Empty;
    /// <summary>邮件正文内容，最长 4000 字符，可为纯文本或 HTML。</summary>
    public string Body { get; set; } = string.Empty;
    /// <summary>正文是否为 HTML：true=按 HTML 发送/展示，false=纯文本。</summary>
    public bool IsHtml { get; set; }
    /// <summary>
    /// 发送状态：1=发送成功，0=失败；记录创建时先写入 0，发送处理完成后回写结果，
    /// 因此失败记录与进行中的记录均为 0。
    /// </summary>
    public int Status { get; set; }
    /// <summary>发送失败时的错误信息（异常消息截断至 2000 字符）；成功时为 null。</summary>
    public string? Error { get; set; }
    /// <summary>实际生效的发送模式：Smtp=通过 SMTP 服务器真实投递，Log=仅记录日志的模拟发送。</summary>
    public string? Mode { get; set; }
    /// <summary>发送完成时间；发送成功时写入实际完成时间，失败记录或尚未处理完成时可能为 null。</summary>
    public DateTime? SentTime { get; set; }
    /// <summary>触发发送的操作人账号（后台任务发送时为任务指定的 account 或 task-queue）。</summary>
    public string CreateBy { get; set; } = string.Empty;
    /// <summary>邮件发送日志创建时间（发送发起时间）。</summary>
    public DateTime CreateTime { get; set; }
}

/// <summary>
/// 当前生效的邮件发送配置只读视图，对应 <c>GET api/system/emails/config</c>；
/// 来自启动时绑定的 EmailSettings，故意不返回 SMTP 用户名与密码等敏感凭据。
/// </summary>
public class EmailConfigDto
{
    /// <summary>
    /// 发送模式：Smtp=通过 SMTP 服务器真实发送，Log=仅写日志模拟发送；运行时只有忽略大小写等于 Smtp
    /// 才执行真实投递，其他任意值一律按 Log 降级处理。
    /// </summary>
    public string Mode { get; set; } = "Log";
    /// <summary>SMTP 服务器主机名或 IP（仅 Smtp 模式使用），未配置时为空字符串。</summary>
    public string Host { get; set; } = string.Empty;
    /// <summary>SMTP 服务器端口号（常见如 25、465、587）。</summary>
    public int Port { get; set; }
    /// <summary>是否启用 SSL/TLS 加密连接（对应 SmtpClient.EnableSsl）。</summary>
    public bool UseSsl { get; set; }
    /// <summary>默认发件人邮箱地址。</summary>
    public string FromAddress { get; set; } = string.Empty;
    /// <summary>默认发件人显示名称。</summary>
    public string FromName { get; set; } = string.Empty;
    /// <summary>SMTP 发送超时时间，单位秒；实际发送时会被钳制在 1-120 秒并换算为毫秒。</summary>
    public int TimeoutSeconds { get; set; }
}

/// <summary>
/// 直接发送邮件请求体，对应 <c>POST api/system/emails/send</c>；
/// 后台任务处理器（send-email / send-email-template）构造邮件参数时也复用该 DTO。
/// </summary>
public class SendEmailRequest
{
    /// <summary>收件人邮箱地址，必填，需符合邮箱格式且最长 256 字符；仅支持单个收件人。</summary>
    [Required(ErrorMessage = "收件人不能为空")]
    [EmailAddress(ErrorMessage = "收件人邮箱格式不正确")]
    [StringLength(256, ErrorMessage = "收件人长度不能超过 256")]
    public string To { get; set; } = string.Empty;

    /// <summary>邮件主题，必填，最长 256 字符；保存前会去除首尾空白。</summary>
    [Required(ErrorMessage = "邮件主题不能为空")]
    [StringLength(256, ErrorMessage = "邮件主题长度不能超过 256")]
    public string Subject { get; set; } = string.Empty;

    /// <summary>邮件正文，必填，最长 4000 字符；为纯文本还是 HTML 由 IsHtml 决定。</summary>
    [Required(ErrorMessage = "邮件内容不能为空")]
    [StringLength(4000, ErrorMessage = "邮件内容长度不能超过 4000")]
    public string Body { get; set; } = string.Empty;

    /// <summary>正文是否为 HTML 格式：true=按 HTML 渲染发送，false（默认）=按纯文本发送。</summary>
    public bool IsHtml { get; set; }
}

#endregion

#region 邮件模板

/// <summary>
/// 邮件模板分页查询参数，对应 <c>GET api/system/email-templates</c>。
/// 继承 PagedQuery 的分页字段，Keyword 可模糊匹配模板编码、名称或主题。
/// </summary>
public class EmailTemplateQuery : PagedQuery
{
    /// <summary>模板状态筛选，可选：1=启用，0=禁用；为 null 时不筛选。</summary>
    public int? Status { get; set; }
}

/// <summary>
/// 邮件模板响应 DTO（SysEmailTemplate），返回模板的编码、名称、主题、正文及变量占位符定义，
/// 支持通过 <c>{{变量名}}</c> 形式在发送前动态替换内容。
/// </summary>
public class EmailTemplateDto
{
    /// <summary>模板主键编号。</summary>
    public long Id { get; set; }
    /// <summary>模板唯一业务编码（字母、数字、下划线、中划线，长度 2-64）；未删除模板中唯一，用于按编码取用模板。</summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>模板名称，最长 128 字符。</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>邮件主题模板，最长 256 字符，可包含 <c>{{变量名}}</c> 占位符。</summary>
    public string Subject { get; set; } = string.Empty;
    /// <summary>邮件正文模板，最长 4000 字符，可包含 <c>{{变量名}}</c> 占位符。</summary>
    public string Body { get; set; } = string.Empty;
    /// <summary>模板正文是否为 HTML：true=HTML 邮件，false=纯文本邮件；按模板发送时会继承该标记。</summary>
    public bool IsHtml { get; set; }
    /// <summary>模板状态：1=启用（允许按模板发送），0=禁用。</summary>
    public int Status { get; set; }
    /// <summary>模板备注，可选，最长 256 字符。</summary>
    public string? Remark { get; set; }
    /// <summary>创建模板的操作人账号。</summary>
    public string CreateBy { get; set; } = string.Empty;
    /// <summary>模板创建时间。</summary>
    public DateTime CreateTime { get; set; }
    /// <summary>最近一次更新时间；创建后未修改过则为 null。</summary>
    public DateTime? UpdateTime { get; set; }
}

/// <summary>
/// 新建或编辑邮件模板请求体，对应 <c>POST api/system/email-templates</c> 与
/// <c>PUT api/system/email-templates/{id}</c>；服务端会裁剪必填文本并校验模板编码在未删除模板中唯一。
/// </summary>
public class SaveEmailTemplateRequest
{
    /// <summary>
    /// 模板编码，必填；仅支持字母、数字、下划线和中划线，长度 2-64，需在未删除模板中唯一。
    /// 业务模块可按编码通过 EmailTemplateService.GetByCodeAsync 取用模板。
    /// </summary>
    [Required(ErrorMessage = "模板编码不能为空")]
    [RegularExpression(@"^[a-zA-Z0-9_-]{2,64}$", ErrorMessage = "模板编码仅支持字母、数字、下划线和中划线，长度 2-64")]
    public string Code { get; set; } = string.Empty;

    /// <summary>模板名称，必填，最长 128 字符。</summary>
    [Required(ErrorMessage = "模板名称不能为空")]
    [StringLength(128, ErrorMessage = "模板名称长度不能超过 128")]
    public string Name { get; set; } = string.Empty;

    /// <summary>邮件主题模板，必填，最长 256 字符，可包含 <c>{{变量名}}</c> 占位符。</summary>
    [Required(ErrorMessage = "邮件主题不能为空")]
    [StringLength(256, ErrorMessage = "邮件主题长度不能超过 256")]
    public string Subject { get; set; } = string.Empty;

    /// <summary>邮件正文模板，必填，最长 4000 字符，可包含 <c>{{变量名}}</c> 占位符。</summary>
    [Required(ErrorMessage = "邮件正文不能为空")]
    [StringLength(4000, ErrorMessage = "邮件正文长度不能超过 4000")]
    public string Body { get; set; } = string.Empty;

    /// <summary>正文是否为 HTML：true=HTML 模板，false（默认）=纯文本模板。</summary>
    public bool IsHtml { get; set; }

    /// <summary>模板状态：0=禁用，1=启用，仅支持这两个值，默认 1（启用）。</summary>
    [Range(0, 1, ErrorMessage = "状态仅支持 0（禁用）或 1（启用）")]
    public int Status { get; set; } = 1;

    /// <summary>模板备注，可选，最长 256 字符；纯空白会归一为 null。</summary>
    [StringLength(256, ErrorMessage = "备注长度不能超过 256")]
    public string? Remark { get; set; }
}

/// <summary>
/// 邮件模板渲染预览请求体，对应 <c>POST api/system/email-templates/preview</c>；
/// 直接对传入的主题与正文做变量替换并返回结果，不读取也不修改模板库中的任何记录。
/// </summary>
public class EmailTemplatePreviewRequest
{
    /// <summary>待预览渲染的主题模板文本，必填，最长 256 字符，可包含 <c>{{变量名}}</c> 占位符。</summary>
    [Required(ErrorMessage = "邮件主题不能为空")]
    [StringLength(256, ErrorMessage = "邮件主题长度不能超过 256")]
    public string Subject { get; set; } = string.Empty;

    /// <summary>待预览渲染的正文模板文本，必填，最长 4000 字符，可包含 <c>{{变量名}}</c> 占位符。</summary>
    [Required(ErrorMessage = "邮件正文不能为空")]
    [StringLength(4000, ErrorMessage = "邮件正文长度不能超过 4000")]
    public string Body { get; set; } = string.Empty;

    /// <summary>
    /// 占位符变量字典：键为 <c>{{变量名}}</c> 中的变量名（仅字母、数字、下划线、点、中划线），
    /// 值为替换文本；未提供的变量保留原始占位符，值为 null 时替换为空串。
    /// </summary>
    public Dictionary<string, string> Variables { get; set; } = [];
}

/// <summary>
/// 邮件模板渲染结果 DTO，返回完成占位符替换后的主题与正文，
/// 用于模板预览响应及按模板发送时的实际邮件内容。
/// </summary>
public class EmailTemplateRenderDto
{
    /// <summary>渲染后的邮件主题。</summary>
    public string Subject { get; set; } = string.Empty;
    /// <summary>渲染后的邮件正文。</summary>
    public string Body { get; set; } = string.Empty;
}

/// <summary>
/// 按邮件模板发送邮件请求体，对应 <c>POST api/system/emails/send-template</c>；
/// 服务端按模板编码加载启用模板，用 Variables 渲染主题与正文后继承模板 IsHtml 发送。
/// </summary>
public class SendTemplateEmailRequest
{
    /// <summary>邮件模板编码，必填，最长 64 字符；模板必须存在且处于启用状态，否则拒绝发送。</summary>
    [Required(ErrorMessage = "模板编码不能为空")]
    [StringLength(64, ErrorMessage = "模板编码长度不能超过 64")]
    public string TemplateCode { get; set; } = string.Empty;

    /// <summary>收件人邮箱地址，必填，需符合邮箱格式且最长 256 字符。</summary>
    [Required(ErrorMessage = "收件人不能为空")]
    [EmailAddress(ErrorMessage = "收件人邮箱格式不正确")]
    [StringLength(256, ErrorMessage = "收件人长度不能超过 256")]
    public string To { get; set; } = string.Empty;

    /// <summary>
    /// 模板变量字典，键为模板中 <c>{{变量名}}</c> 的变量名，值用于替换主题与正文中的对应占位符；
    /// 未提供的变量保持原样。
    /// </summary>
    public Dictionary<string, string> Variables { get; set; } = [];
}

#endregion

#region IP 归属地

/// <summary>
/// IP 归属地规则分页查询参数，对应 <c>GET api/system/ip-locations</c>。
/// 继承 PagedQuery 的分页字段，Keyword 可模糊匹配 CIDR、归属地、运营商或备注。
/// </summary>
public class IpLocationQuery : PagedQuery
{
    /// <summary>规则状态筛选，可选：1=启用，0=禁用；为 null 时不筛选。仅启用且未删除的规则参与 IP 解析。</summary>
    public int? Status { get; set; }
}

/// <summary>
/// IPv4 归属地 CIDR 规则响应 DTO（SysIpLocation），用于规则分页、详情回显及批量解析结果；
/// 不暴露实体内部的 StartIp/EndIp 整数区间字段。
/// </summary>
public class IpLocationDto
{
    /// <summary>规则主键编号。</summary>
    public long Id { get; set; }
    /// <summary>
    /// 规范化后的 IPv4 CIDR 网段（格式为“网络地址/前缀长度”，如 192.168.1.0/24）；
    /// 在未删除规则中唯一，保存时会由服务端按掩码修正为网络地址。
    /// </summary>
    public string Cidr { get; set; } = string.Empty;
    /// <summary>归属地描述（如“中国-北京”），最长 128 字符，必填。</summary>
    public string Location { get; set; } = string.Empty;
    /// <summary>运营商名称（如“电信”“联通”“移动”），可为空，最长 64 字符。</summary>
    public string? Isp { get; set; }
    /// <summary>规则状态：1=启用（参与 IP 匹配），0=禁用。</summary>
    public int Status { get; set; }
    /// <summary>规则备注，可选，最长 256 字符。</summary>
    public string? Remark { get; set; }
    /// <summary>创建规则的操作人账号。</summary>
    public string CreateBy { get; set; } = string.Empty;
    /// <summary>规则创建时间。</summary>
    public DateTime CreateTime { get; set; }
    /// <summary>最近一次更新时间；未修改过时为 null。</summary>
    public DateTime? UpdateTime { get; set; }
}

/// <summary>
/// 新建或编辑 IP 归属地规则请求体，对应 <c>POST api/system/ip-locations</c> 与
/// <c>PUT api/system/ip-locations/{id}</c>；服务端仅接受 IPv4 CIDR（前缀 0-32），
/// 解析规范化后预计算起止 IP 整数区间，并校验未删除规则中归一化 CIDR 唯一。
/// </summary>
public class SaveIpLocationRequest
{
    /// <summary>
    /// IPv4 CIDR 网段，必填，最长 64 字符，格式如 <c>192.168.1.0/24</c>；仅支持 IPv4 与 0-32 前缀，
    /// 非法格式抛出业务异常，保存后统一归一化为网络起始地址形式。
    /// </summary>
    [Required(ErrorMessage = "CIDR 不能为空")]
    [StringLength(64, ErrorMessage = "CIDR 长度不能超过 64")]
    public string Cidr { get; set; } = string.Empty;

    /// <summary>归属地描述，必填，最长 128 字符，保存时去除首尾空白。</summary>
    [Required(ErrorMessage = "归属地不能为空")]
    [StringLength(128, ErrorMessage = "归属地长度不能超过 128")]
    public string Location { get; set; } = string.Empty;

    /// <summary>运营商名称，可选，最长 64 字符；纯空白会归一为 null。</summary>
    [StringLength(64, ErrorMessage = "运营商长度不能超过 64")]
    public string? Isp { get; set; }

    /// <summary>规则状态：0=禁用，1=启用，仅支持这两个值，默认 1（启用）。</summary>
    [Range(0, 1, ErrorMessage = "状态仅支持 0（禁用）或 1（启用）")]
    public int Status { get; set; } = 1;

    /// <summary>规则备注，可选，最长 256 字符；纯空白会归一为 null。</summary>
    [StringLength(256, ErrorMessage = "备注长度不能超过 256")]
    public string? Remark { get; set; }
}

/// <summary>
/// 单个 IP 归属地查询结果 DTO，对应 <c>GET api/system/ip-locations/lookup?ip=...</c>；
/// 仅在启用且未删除的规则中匹配，多个网段重叠时取范围最窄（最精确）的一条。
/// </summary>
public class IpLookupResultDto
{
    /// <summary>查询的 IP 原文（去除首尾空白后），空或非法输入时可能为空字符串。</summary>
    public string Ip { get; set; } = string.Empty;
    /// <summary>
    /// 是否命中归属地规则；空值、非法地址、纯 IPv6 地址（不支持）或未命中任何启用规则时均为 false。
    /// </summary>
    public bool Found { get; set; }
    /// <summary>命中的归属地描述；未命中时保留默认值 <c>"未知"</c>。</summary>
    public string Location { get; set; } = "未知";
    /// <summary>命中的运营商名称；未命中时为 null。</summary>
    public string? Isp { get; set; }
    /// <summary>命中的最精确 CIDR 网段；未命中时为 null。</summary>
    public string? Cidr { get; set; }
}

#endregion

#region 数据库备份

/// <summary>
/// 数据库备份记录分页查询参数，对应 <c>GET api/monitor/backups</c>。
/// 继承 PagedQuery 的分页字段，Keyword 可模糊匹配备份文件名、备注或创建人。
/// </summary>
public class DbBackupQuery : PagedQuery
{
}

/// <summary>
/// 数据库备份记录响应 DTO（SysDbBackup），仅暴露备份文件元数据，
/// 刻意隐藏服务器上的物理路径 FilePath；当前备份与恢复仅支持 SQLite。
/// </summary>
public class DbBackupDto
{
    /// <summary>备份记录主键编号。</summary>
    public long Id { get; set; }
    /// <summary>备份文件名，格式为 <c>lunarxanadu_yyyyMMddHHmmss_xxxxxx.db3</c>。</summary>
    public string FileName { get; set; } = string.Empty;
    /// <summary>备份文件大小，单位字节（创建成功时取磁盘实际文件长度）。</summary>
    public long SizeBytes { get; set; }
    /// <summary>备份备注，最长 256 字符，可为空。</summary>
    public string? Remark { get; set; }
    /// <summary>执行备份操作的操作人账号。</summary>
    public string CreateBy { get; set; } = string.Empty;
    /// <summary>备份记录创建时间（备份发起时间）。</summary>
    public DateTime CreateTime { get; set; }
}

/// <summary>
/// 创建数据库备份请求体，对应 <c>POST api/monitor/backups</c>；
/// 服务端会基于 SQLite 在线备份接口复制当前数据库到配置的备份输出目录，失败时回滚记录并清理残留文件。
/// </summary>
public class CreateDbBackupRequest
{
    /// <summary>本次备份的备注说明，可选，最长 256 字符；空白内容归一为 null。</summary>
    [StringLength(256, ErrorMessage = "备注长度不能超过 256")]
    public string? Remark { get; set; }
}

#endregion

#region 日志归档

/// <summary>
/// 日志归档请求体，对应 <c>POST api/system/logs/archive</c>；
/// 将早于指定天数窗口的登录日志或操作日志导出为 JSON 归档文件，写入归档记录并在事务中删除原日志。
/// </summary>
public class ArchiveLogsRequest
{
    /// <summary>
    /// 待归档日志类型，必填，最长 32 字符，默认 <c>"login"</c>；仅支持 <c>login</c>（登录日志，按 LoginTime 判定窗口）
    /// 与 <c>operation</c>（操作日志，按 CreateTime 判定窗口），其他值会被服务端拒绝。
    /// </summary>
    [Required(ErrorMessage = "日志类型不能为空")]
    [StringLength(32, ErrorMessage = "日志类型长度不能超过 32")]
    public string LogType { get; set; } = "login";

    /// <summary>
    /// 归档时间窗口天数，单位天：仅归档早于“当前时间减去该天数”的日志；取值范围 0-3650，默认 30。
    /// 计算截止时间时服务端会再次钳制在 0-3650 之间。
    /// </summary>
    [Range(0, 3650, ErrorMessage = "归档天数范围为 0-3650")]
    public int BeforeDays { get; set; } = 30;
}

/// <summary>
/// 日志归档记录分页查询参数，对应 <c>GET api/system/logs/archives</c>。
/// 继承 PagedQuery 的分页字段，Keyword 可模糊匹配归档文件名或归档人。
/// </summary>
public class LogArchiveQuery : PagedQuery
{
    /// <summary>归档日志类型筛选，可选：login=登录日志，operation=操作日志，按精确值匹配。</summary>
    public string? LogType { get; set; }
}

/// <summary>
/// 日志归档记录响应 DTO（SysLogArchive），不暴露服务器上的物理归档路径，
/// 用于归档记录列表及归档操作成功后的返回。
/// </summary>
public class LogArchiveDto
{
    /// <summary>归档记录主键编号。</summary>
    public long Id { get; set; }
    /// <summary>归档的日志类型：login=登录日志，operation=操作日志。</summary>
    public string LogType { get; set; } = string.Empty;
    /// <summary>归档 JSON 文件名，格式为 <c>{logType}_{yyyyMMddHHmmss}_{6位随机串}.json</c>。</summary>
    public string FileName { get; set; } = string.Empty;
    /// <summary>本次归档包含的日志记录数量。</summary>
    public int RecordCount { get; set; }
    /// <summary>归档内容中日志时间的最小值（登录日志取 LoginTime，操作日志取 CreateTime）；无记录时为空。</summary>
    public DateTime? MinTime { get; set; }
    /// <summary>归档内容中日志时间的最大值（登录日志取 LoginTime，操作日志取 CreateTime）；无记录时为空。</summary>
    public DateTime? MaxTime { get; set; }
    /// <summary>执行归档操作的操作人账号。</summary>
    public string CreateBy { get; set; } = string.Empty;
    /// <summary>归档记录创建时间。</summary>
    public DateTime CreateTime { get; set; }
}

#endregion
