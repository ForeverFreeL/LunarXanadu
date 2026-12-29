using LunarXanadu.Core.Common;

namespace LunarXanadu.Core.Dtos;

public class LoginLogQuery : PagedQuery
{
    public bool? Success { get; set; }
    public DateTime? StartTime { get; set; }
    public DateTime? EndTime { get; set; }
}

public class LoginLogDto
{
    public long Id { get; set; }
    public string? Account { get; set; }
    public string? UserName { get; set; }
    public string? Ip { get; set; }
    public string? IpLocation { get; set; }
    public string? UserAgent { get; set; }
    public bool Success { get; set; }
    public string? Message { get; set; }
    public DateTime LoginTime { get; set; }
    public string? TraceId { get; set; }
}

public class OperationLogQuery : PagedQuery
{
    public string? Module { get; set; }
    public bool? Success { get; set; }
}

public class OperationLogDto
{
    public long Id { get; set; }
    public long? UserId { get; set; }
    public string? Account { get; set; }
    public string? Module { get; set; }
    public string? Action { get; set; }
    public string? HttpMethod { get; set; }
    public string? Path { get; set; }
    public string? RequestSummary { get; set; }
    public bool Success { get; set; }
    public int StatusCode { get; set; }
    public long DurationMs { get; set; }
    public string? Ip { get; set; }
    public string? ErrorMessage { get; set; }
    public string? TraceId { get; set; }
    public DateTime CreateTime { get; set; }
}

public class DashboardSummaryDto
{
    public long UserCount { get; set; }
    public long RoleCount { get; set; }
    public long PositionCount { get; set; }
    public long MenuCount { get; set; }
    public long OrgCount { get; set; }
    public long TodayLoginCount { get; set; }
    public long TodayOperationCount { get; set; }
    public List<LoginLogDto> RecentLogins { get; set; } = [];
}
