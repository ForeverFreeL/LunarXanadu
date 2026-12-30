using SqlSugar;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

public class ScreenService
{
    private readonly ISqlSugarClient _db;

    public ScreenService(ISqlSugarClient db) => _db = db;

    public async Task<ScreenOverviewDto> GetOverviewAsync()
    {
        var today = DateTime.Today;
        var now = DateTime.Now;
        var dto = new ScreenOverviewDto
        {
            UserCount = await _db.Queryable<SysUser>().Where(x => !x.IsDeleted).CountAsync(),
            RoleCount = await _db.Queryable<SysRole>().Where(x => !x.IsDeleted).CountAsync(),
            OnlineCount = await _db.Queryable<SysOnlineSession>().Where(x => x.ExpiresAt > now).CountAsync(),
            TodayLoginCount = await _db.Queryable<SysLoginLog>().Where(x => x.Success && x.LoginTime >= today).CountAsync(),
            LoginTotal = await _db.Queryable<SysLoginLog>().CountAsync(),
            NoticeCount = await _db.Queryable<SysNotice>().Where(x => !x.IsDeleted && x.Status == 1).CountAsync(),
            PendingTaskCount = await _db.Queryable<SysBackgroundTask>().Where(x => !x.IsDeleted && (x.Status == 0 || x.Status == 1)).CountAsync()
        };
        var config = await _db.Queryable<SysConfig>()
            .Where(x => x.ConfigKey == "screen.goview.url" && !x.IsDeleted)
            .FirstAsync();
        dto.GoviewUrl = string.IsNullOrWhiteSpace(config?.ConfigValue) ? null : config.ConfigValue.Trim();

        for (var offset = 6; offset >= 0; offset--)
        {
            var day = today.AddDays(-offset);
            var next = day.AddDays(1);
            var count = await _db.Queryable<SysLoginLog>()
                .Where(x => x.Success && x.LoginTime >= day && x.LoginTime < next)
                .CountAsync();
            dto.LoginTrend.Add(new ScreenDailyCountDto { Date = day.ToString("MM-dd"), Count = count });
        }

        return dto;
    }
}
