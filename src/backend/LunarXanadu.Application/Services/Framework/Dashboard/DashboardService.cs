// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/Dashboard/DashboardService.cs
// 主要职责：负责管理后台仪表盘首页统计数据的汇总，包括用户、角色、岗位、菜单、组织等
//           基础数据数量，今日登录与操作次数，以及最近登录动态列表。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Framework.Dashboard;

/// <summary>
/// 仪表盘统计应用服务：为管理后台首页聚合展示数据，统计未删除的用户、角色、岗位、菜单、组织数量，
/// 今日自然日范围内的登录与操作次数，以及最近 5 条登录记录。
/// </summary>
[DynamicApi("dashboard")]
public class DashboardService
{
    /// <summary>SqlSugar 数据库客户端，用于执行各基础数据与日志表的统计查询。</summary>
    private readonly ISqlSugarClient _db;

    /// <summary>注入数据库客户端，供汇总查询读取用户、角色、岗位、菜单、组织及日志数据。</summary>
    public DashboardService(ISqlSugarClient db)
    {
        _db = db;
    }

    /// <summary>
    /// 汇总仪表盘首页指标：统计未删除的用户、角色、岗位、菜单、组织总数；
    /// 以“今天 0 点至明天 0 点”为自然日区间统计今日登录日志与操作日志条数；
    /// 并按登录时间与主键倒序取最近 5 条登录日志，转换为 DTO 后一并返回。
    /// </summary>
    /// <returns>仪表盘汇总 DTO，包含各项基础统计、今日计数与最近登录列表。</returns>
    [DynamicApiMethod(PermissionCodes.DashboardView)]
    public async Task<DashboardSummaryDto> GetSummaryAsync()
    {
        var today = DateTime.Today;
        var tomorrow = today.AddDays(1);

        // 今日统计统一使用 [today, tomorrow) 半开区间，避免依赖数据库日期函数。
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

        // 最近登录动态按登录时间倒序、主键倒序取前 5 条，用于首页展示最新登录记录。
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
