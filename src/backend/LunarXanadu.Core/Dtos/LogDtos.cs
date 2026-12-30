// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Dtos/LogDtos.cs（核心领域模型、DTO、通用配置与抽象接口）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using LunarXanadu.Core.Common;

namespace LunarXanadu.Core.Dtos;

/// <summary>
/// LoginLogQuery：数据传输对象（src/backend/LunarXanadu.Core/Dtos/LogDtos.cs）
/// </summary>
public class LoginLogQuery : PagedQuery
{
    /// <summary>
    /// Success 属性：成功
    /// </summary>
    public bool? Success { get; set; }
    /// <summary>
    /// StartTime 属性：启动时间
    /// </summary>
    public DateTime? StartTime { get; set; }
    /// <summary>
    /// EndTime 属性：End 时间
    /// </summary>
    public DateTime? EndTime { get; set; }
}

/// <summary>
/// LoginLogDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/LogDtos.cs）
/// </summary>
public class LoginLogDto
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// Account 属性：账号
    /// </summary>
    public string? Account { get; set; }
    /// <summary>
    /// UserName 属性：用户名称
    /// </summary>
    public string? UserName { get; set; }
    /// <summary>
    /// Ip 属性：Ip
    /// </summary>
    public string? Ip { get; set; }
    /// <summary>
    /// IpLocation 属性：ip 位置
    /// </summary>
    public string? IpLocation { get; set; }
    /// <summary>
    /// UserAgent 属性：用户 Agent
    /// </summary>
    public string? UserAgent { get; set; }
    /// <summary>
    /// Success 属性：成功
    /// </summary>
    public bool Success { get; set; }
    /// <summary>
    /// Message 属性：消息
    /// </summary>
    public string? Message { get; set; }
    /// <summary>
    /// LoginTime 属性：登录时间
    /// </summary>
    public DateTime LoginTime { get; set; }
    /// <summary>
    /// TraceId 属性：链路编号
    /// </summary>
    public string? TraceId { get; set; }
}

/// <summary>
/// OperationLogQuery：数据传输对象（src/backend/LunarXanadu.Core/Dtos/LogDtos.cs）
/// </summary>
public class OperationLogQuery : PagedQuery
{
    /// <summary>
    /// Module 属性：Module
    /// </summary>
    public string? Module { get; set; }
    /// <summary>
    /// Success 属性：成功
    /// </summary>
    public bool? Success { get; set; }
}

/// <summary>
/// OperationLogDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/LogDtos.cs）
/// </summary>
public class OperationLogDto
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// UserId 属性：用户编号
    /// </summary>
    public long? UserId { get; set; }
    /// <summary>
    /// Account 属性：账号
    /// </summary>
    public string? Account { get; set; }
    /// <summary>
    /// Module 属性：Module
    /// </summary>
    public string? Module { get; set; }
    /// <summary>
    /// Action 属性：动作
    /// </summary>
    public string? Action { get; set; }
    /// <summary>
    /// HttpMethod 属性：HttpMethod
    /// </summary>
    public string? HttpMethod { get; set; }
    /// <summary>
    /// Path 属性：路径
    /// </summary>
    public string? Path { get; set; }
    /// <summary>
    /// RequestSummary 属性：请求汇总
    /// </summary>
    public string? RequestSummary { get; set; }
    /// <summary>
    /// Success 属性：成功
    /// </summary>
    public bool Success { get; set; }
    /// <summary>
    /// StatusCode 属性：状态编码
    /// </summary>
    public int StatusCode { get; set; }
    /// <summary>
    /// DurationMs 属性：DurationMs
    /// </summary>
    public long DurationMs { get; set; }
    /// <summary>
    /// Ip 属性：Ip
    /// </summary>
    public string? Ip { get; set; }
    /// <summary>
    /// ErrorMessage 属性：错误消息
    /// </summary>
    public string? ErrorMessage { get; set; }
    /// <summary>
    /// TraceId 属性：链路编号
    /// </summary>
    public string? TraceId { get; set; }
    /// <summary>
    /// CreateTime 属性：创建时间
    /// </summary>
    public DateTime CreateTime { get; set; }
}

/// <summary>
/// DashboardSummaryDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/LogDtos.cs）
/// </summary>
public class DashboardSummaryDto
{
    /// <summary>
    /// UserCount 属性：用户数量
    /// </summary>
    public long UserCount { get; set; }
    /// <summary>
    /// RoleCount 属性：角色数量
    /// </summary>
    public long RoleCount { get; set; }
    /// <summary>
    /// PositionCount 属性：Position 数量
    /// </summary>
    public long PositionCount { get; set; }
    /// <summary>
    /// MenuCount 属性：菜单数量
    /// </summary>
    public long MenuCount { get; set; }
    /// <summary>
    /// OrgCount 属性：机构数量
    /// </summary>
    public long OrgCount { get; set; }
    /// <summary>
    /// TodayLoginCount 属性：Today 登录数量
    /// </summary>
    public long TodayLoginCount { get; set; }
    /// <summary>
    /// TodayOperationCount 属性：Today 操作数量
    /// </summary>
    public long TodayOperationCount { get; set; }
    /// <summary>
    /// RecentLogins 属性：RecentLogins
    /// </summary>
    public List<LoginLogDto> RecentLogins { get; set; } = [];
}
