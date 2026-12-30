// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/DashboardService.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

/// <summary>
/// DashboardService：应用服务/处理器（src/backend/LunarXanadu.Application/Services/DashboardService.cs）
/// </summary>
public class DashboardService
{
    private readonly ISqlSugarClient _db;

    /// <summary>
    /// 构造函数：初始化 DashboardService 实例及其依赖
    /// </summary>
    public DashboardService(ISqlSugarClient db)
    {
        _db = db;
    }

    /// <summary>
    /// 获取汇总（DashboardService.GetSummaryAsync）
    /// </summary>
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
