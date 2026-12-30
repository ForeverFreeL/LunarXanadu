// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/Dashboard/ScreenService.cs
// 主要职责：负责数据可视化大屏的概览数据汇总，包括用户与角色数量、当前在线会话数、
//           今日成功登录数、登录总数、已发布公告数、待处理后台任务数、GoView 大屏地址配置，
//           以及近 7 天每日成功登录趋势。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Framework.Dashboard;

/// <summary>
/// 大屏统计应用服务：为可视化数据大屏聚合概览指标，包括用户/角色规模、实时在线会话数、
/// 今日与历史登录统计、已发布公告数、排队或执行中的后台任务数，读取 GoView 大屏嵌入地址配置，
/// 并生成包含最近 7 天（含当天）的每日成功登录趋势数据。
/// </summary>
[DynamicApi("screen")]
public class ScreenService
{
    /// <summary>SqlSugar 数据库客户端，用于统计各业务表数据并读取系统配置。</summary>
    private readonly ISqlSugarClient _db;

    /// <summary>安全策略配置，读取 Online.IdleMinutes 使大屏在线人数与在线用户页采用同一活跃窗口口径。</summary>
    private readonly SecuritySettings _securitySettings;

    /// <summary>注入数据库客户端与安全策略配置，供大屏概览、实时在线人数与登录趋势统计查询使用。</summary>
    public ScreenService(ISqlSugarClient db, SecuritySettings securitySettings)
    {
        _db = db;
        _securitySettings = securitySettings;
    }

    /// <summary>
    /// 汇总数据大屏概览数据：统计未删除的用户数与角色数、当前在线会话数（未过期且最近活跃时间在
    /// Online.IdleMinutes 活跃窗口内，与在线用户页“当前在线”口径一致）、今天 0 点起的成功登录次数、
    /// 登录日志总条数、未删除且已发布（Status=1）的公告数，以及未删除且处于排队中或执行中
    /// （Status 为 0 或 1）的后台任务数；从 sys_config 读取键 screen.goview.url 作为大屏嵌入地址，
    /// 空白值返回 null；最后按自然日统计从 6 天前到今天共 7 天的成功登录次数，生成登录趋势列表。
    /// </summary>
    /// <returns>大屏概览 DTO，包含各项计数、GoView 地址与近 7 天登录趋势。</returns>
    [DynamicApiMethod(PermissionCodes.Screen.View)]
    public async Task<ScreenOverviewDto> GetOverviewAsync()
    {
        var today = DateTime.Today;
        var now = DateTime.Now;
        var onlineCutoff = now.AddMinutes(-Math.Max(1, _securitySettings.Online.IdleMinutes));
        var dto = new ScreenOverviewDto
        {
            UserCount = await _db.Queryable<SysUser>().Where(x => !x.IsDeleted).CountAsync(),
            RoleCount = await _db.Queryable<SysRole>().Where(x => !x.IsDeleted).CountAsync(),
            // 仅统计会话未过期且最近活跃时间在活跃窗口内的真实在线会话，排除超过心跳窗口的离线会话。
            OnlineCount = await _db.Queryable<SysOnlineSession>()
                .Where(x => x.ExpiresAt > now && x.LastActiveTime > onlineCutoff)
                .CountAsync(),
            // 今日登录仅统计成功且发生在今天 0 点之后的登录记录。
            TodayLoginCount = await _db.Queryable<SysLoginLog>().Where(x => x.Success && x.LoginTime >= today).CountAsync(),
            LoginTotal = await _db.Queryable<SysLoginLog>().CountAsync(),
            // 公告只统计未删除且状态为 1（已发布）的记录。
            NoticeCount = await _db.Queryable<SysNotice>().Where(x => !x.IsDeleted && x.Status == 1).CountAsync(),
            // 后台任务状态 0 表示排队中、1 表示执行中，两者合并为待处理任务数。
            PendingTaskCount = await _db.Queryable<SysBackgroundTask>().Where(x => !x.IsDeleted && (x.Status == 0 || x.Status == 1)).CountAsync()
        };
        // 从系统配置读取 GoView 大屏嵌入地址，配置不存在或为空白时统一返回 null。
        var config = await _db.Queryable<SysConfig>()
            .Where(x => x.ConfigKey == "screen.goview.url" && !x.IsDeleted)
            .FirstAsync();
        dto.GoviewUrl = string.IsNullOrWhiteSpace(config?.ConfigValue) ? null : config.ConfigValue.Trim();

        // 从 6 天前依次遍历到今天，共生成 7 个自然日的成功登录趋势点。
        for (var offset = 6; offset >= 0; offset--)
        {
            var day = today.AddDays(-offset);
            var next = day.AddDays(1);
            // 使用 [day, next) 半开区间统计当天成功登录次数，避免跨库日期函数差异。
            var count = await _db.Queryable<SysLoginLog>()
                .Where(x => x.Success && x.LoginTime >= day && x.LoginTime < next)
                .CountAsync();
            dto.LoginTrend.Add(new ScreenDailyCountDto { Date = day.ToString("MM-dd"), Count = count });
        }

        return dto;
    }
}
