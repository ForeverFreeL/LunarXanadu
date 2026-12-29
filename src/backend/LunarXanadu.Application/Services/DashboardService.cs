using SqlSugar;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

public class DashboardService
{
    private readonly ISqlSugarClient _db;

    public DashboardService(ISqlSugarClient db)
    {
        _db = db;
    }

    public async Task<DashboardSummaryDto> GetSummaryAsync()
    {
        var today = DateTime.Today;
        var tomorrow = today.AddDays(1);

        var userCount = await _db.Queryable<SysUser>().Where(x => !x.IsDeleted).CountAsync();
        var roleCount = await _db.Queryable<SysRole>().Where(x => !x.IsDeleted).CountAsync();
        var positionCount = await _db.Queryable<SysPosition>().Where(x => !x.IsDeleted).CountAsync();
        var menuCount = await _db.Queryable<SysMenu>().Where(x => !x.IsDeleted).CountAsync();
        var orgCount = await _db.Queryable<SysOrg>().Where(x => !x.IsDeleted).CountAsync();
        var todayLoginCount = await _db.Queryable<SysLoginLog>()
            .Where(x => x.LoginTime >= today && x.LoginTime < tomorrow)
            .CountAsync();
        var todayOperationCount = await _db.Queryable<SysOperationLog>()
            .Where(x => x.CreateTime >= today && x.CreateTime < tomorrow)
            .CountAsync();

        var recentLogins = await _db.Queryable<SysLoginLog>()
            .OrderBy(x => x.LoginTime, OrderByType.Desc)
            .OrderBy(x => x.Id, OrderByType.Desc)
            .Take(5)
            .ToListAsync();

        return new DashboardSummaryDto
        {
            UserCount = userCount,
            RoleCount = roleCount,
            PositionCount = positionCount,
            MenuCount = menuCount,
            OrgCount = orgCount,
            TodayLoginCount = todayLoginCount,
            TodayOperationCount = todayOperationCount,
            RecentLogins = recentLogins.Select(LogService.ToLoginLogDto).ToList()
        };
    }
}
