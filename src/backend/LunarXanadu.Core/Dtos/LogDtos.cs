// ------------------------------------------------------------
// 文件说明：系统日志与仪表盘统计 DTO 集合，供 LogsController（路由 api/system/logs）、
//           DashboardController（路由 api/dashboard）以及 LogService、DashboardService 使用。
// 内容分组：
//   1. 登录日志查询条件与输出记录（LoginLogQuery、LoginLogDto）；
//   2. 操作日志查询条件与输出记录（OperationLogQuery、OperationLogDto）；
//   3. 后台首页仪表盘汇总指标（DashboardSummaryDto）。
// ------------------------------------------------------------
using LunarXanadu.Core.Common;

namespace LunarXanadu.Core.Dtos;

/// <summary>
/// 登录日志分页查询参数，对应 <c>GET api/system/logs/login</c> 与 CSV 导出接口
/// <c>GET api/system/logs/login/export</c>。继承 PagedQuery 的分页字段，
/// Keyword 可模糊匹配账号、用户姓名或 IP。
/// </summary>
public class LoginLogQuery : PagedQuery
{
    /// <summary>登录结果筛选，可选：true=仅成功记录，false=仅失败记录；为 null 时不过滤。</summary>
    public bool? Success { get; set; }
    /// <summary>登录时间范围下界（含），可选；按 LoginTime 大于等于该时间过滤。</summary>
    public DateTime? StartTime { get; set; }
    /// <summary>登录时间范围上界（含），可选；按 LoginTime 小于等于该时间过滤。</summary>
    public DateTime? EndTime { get; set; }
}

/// <summary>
/// 登录日志响应 DTO（SysLoginLog），用于后台登录审计查询、CSV 导出（最多前 200 条）
/// 以及仪表盘最近登录动态展示。
/// </summary>
public class LoginLogDto
{
    /// <summary>登录日志主键编号。</summary>
    public long Id { get; set; }
    /// <summary>尝试登录时提交的账号（最长 64 字符；账号不存在时保留用户输入值）。</summary>
    public string? Account { get; set; }
    /// <summary>账号对应的用户姓名（账号不存在或未匹配到用户时为 null）。</summary>
    public string? UserName { get; set; }
    /// <summary>客户端来源 IP 地址（最长 64 字符，由请求上下文/转发头解析得到）。</summary>
    public string? Ip { get; set; }
    /// <summary>
    /// 由已启用 IP 归属地规则解析得到的登录地点描述（如“中国-北京”）；查询登录日志时服务端批量回填，
    /// 未命中规则、IP 为空或未配置归地段时为 null（不落库，仅查询时计算）。
    /// </summary>
    public string? IpLocation { get; set; }
    /// <summary>客户端 User-Agent 请求头原文（最长 512 字符），用于识别浏览器/设备。</summary>
    public string? UserAgent { get; set; }
    /// <summary>本次登录是否成功：true=成功，false=失败（验证码错误、密码错误、账号锁定或禁用、动态码错误等）。</summary>
    public bool Success { get; set; }
    /// <summary>登录结果说明或失败原因（如“登录成功”“账号已锁定”“动态验证码错误”），最长 256 字符。</summary>
    public string? Message { get; set; }
    /// <summary>登录发生时间（服务器本地时间）。</summary>
    public DateTime LoginTime { get; set; }
    /// <summary>链路追踪标识（最长 64 字符），用于将本次登录与请求日志、操作日志关联排查。</summary>
    public string? TraceId { get; set; }
}

/// <summary>
/// 操作日志分页查询参数，对应 <c>GET api/system/logs/operation</c> 与 CSV 导出接口
/// <c>GET api/system/logs/operation/export</c>。继承 PagedQuery 的分页字段，
/// Keyword 可模糊匹配账号、模块、动作或请求路径。
/// </summary>
public class OperationLogQuery : PagedQuery
{
    /// <summary>业务模块名称精确筛选（如“用户管理”“公告管理”“认证”），可选。</summary>
    public string? Module { get; set; }
    /// <summary>操作结果筛选，可选：true=仅成功记录，false=仅失败记录；为 null 时不过滤。</summary>
    public bool? Success { get; set; }
}

/// <summary>
/// 操作日志响应 DTO（SysOperationLog），记录由 OperationLogAttribute 动作过滤器自动采集的
/// 写操作审计信息，并同步索引到 Elasticsearch 供检索。
/// </summary>
public class OperationLogDto
{
    /// <summary>操作日志主键编号。</summary>
    public long Id { get; set; }
    /// <summary>操作用户编号（未登录或匿名操作时可能为 null）。</summary>
    public long? UserId { get; set; }
    /// <summary>操作用户账号（可为空）。</summary>
    public string? Account { get; set; }
    /// <summary>业务模块名称（如“用户管理”“公告管理”），由操作日志特性标注的 Module 写入，最长 64 字符。</summary>
    public string? Module { get; set; }
    /// <summary>具体业务动作名称（如“新增用户”“发送站内消息”），最长 64 字符。</summary>
    public string? Action { get; set; }
    /// <summary>HTTP 请求方法（GET/POST/PUT/DELETE 等），最长 16 字符。</summary>
    public string? HttpMethod { get; set; }
    /// <summary>请求路径（如 <c>/api/system/users</c>），最长 256 字符。</summary>
    public string? Path { get; set; }
    /// <summary>
    /// 请求参数摘要，仅记录动作参数键名（如“参数键：request”）而不序列化参数值，避免密码、密钥等敏感入参落库，
    /// 最长 1024 字符；无参数时为 null。
    /// </summary>
    public string? RequestSummary { get; set; }
    /// <summary>操作是否成功：仅当全程无异常且最终状态码为 2xx/3xx 时为 true。</summary>
    public bool Success { get; set; }
    /// <summary>最终状态码：业务异常 Code 在 400-599 时取该值，否则业务异常记 400，系统异常记 500，正常取响应状态码。</summary>
    public int StatusCode { get; set; }
    /// <summary>本次控制器动作的完整执行耗时，单位毫秒（由 Stopwatch 测量）。</summary>
    public long DurationMs { get; set; }
    /// <summary>客户端来源 IP 地址（最长 64 字符）。</summary>
    public string? Ip { get; set; }
    /// <summary>失败时的异常消息摘要（最长 1024 字符）；成功时为 null。</summary>
    public string? ErrorMessage { get; set; }
    /// <summary>链路追踪标识（最长 64 字符），用于关联同一次请求的日志与登录/事件记录。</summary>
    public string? TraceId { get; set; }
    /// <summary>操作发生/日志记录时间（服务器本地时间）。</summary>
    public DateTime CreateTime { get; set; }
}

/// <summary>
/// 后台首页仪表盘汇总响应 DTO，对应 <c>GET api/dashboard/summary</c>（需 dashboard:view 权限）。
/// 汇总未删除基础数据数量、当日登录与操作活跃度，以及最近 5 条登录动态。
/// </summary>
public class DashboardSummaryDto
{
    /// <summary>未删除用户总数（SysUser）。</summary>
    public long UserCount { get; set; }
    /// <summary>未删除角色总数（SysRole）。</summary>
    public long RoleCount { get; set; }
    /// <summary>未删除职位/岗位总数（SysPosition）。</summary>
    public long PositionCount { get; set; }
    /// <summary>未删除菜单总数（SysMenu），包含目录、菜单与按钮。</summary>
    public long MenuCount { get; set; }
    /// <summary>未删除机构/组织总数（SysOrg）。</summary>
    public long OrgCount { get; set; }
    /// <summary>今日（服务器本地自然日 [今天 0 点, 明天 0 点)）登录日志条数，包含成功与失败记录。</summary>
    public long TodayLoginCount { get; set; }
    /// <summary>今日（服务器本地自然日 [今天 0 点, 明天 0 点)）操作日志条数。</summary>
    public long TodayOperationCount { get; set; }
    /// <summary>
    /// 最近 5 条登录日志（按 LoginTime 倒序、Id 倒序），字段结构同 LoginLogDto，
    /// 但仪表盘聚合查询不回填 IpLocation。
    /// </summary>
    public List<LoginLogDto> RecentLogins { get; set; } = [];
}
