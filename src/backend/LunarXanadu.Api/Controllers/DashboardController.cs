// 仪表盘模块 - 后台工作台汇总接口（路由前缀 api/dashboard）
// 为登录后的首页工作台提供基础数据统计：未删除的用户、角色、职位、菜单和机构数量，
// 当日登录与操作日志次数，以及最近 5 条登录记录。
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

/// <summary>
/// 后台仪表盘控制器，挂载路由 api/dashboard。
/// 负责汇总工作台首页所需的运营概览数据：系统基础实体（用户、角色、职位、菜单、机构）数量、
/// 当日登录与操作活跃度统计，以及最近 5 条登录日志，需具备 dashboard:view 权限。
/// </summary>
[ApiController]
[Route("api/dashboard")]
[Authorize]
public class DashboardController : ControllerBase
{
    /// <summary>
    /// 仪表盘统计服务，聚合各系统表的未删除计数、当日登录/操作日志计数，并读取按时间倒序的最近登录记录。
    /// </summary>
    private readonly DashboardService _dashboardService;

    /// <summary>
    /// 构造函数：注入仪表盘统计服务，由其在单次请求内汇总实体计数、当日活跃统计和最近登录日志。
    /// </summary>
    public DashboardController(DashboardService dashboardService)
    {
        _dashboardService = dashboardService;
    }

    /// <summary>
    /// 获取仪表盘汇总数据：统计未删除的用户、角色、职位、菜单、机构总数，今日登录次数与今日操作日志次数，
    /// 并返回按登录时间和 Id 倒序排列的最近 5 条登录日志（含登录人、时间、IP 等信息）。
    /// 需要 dashboard:view 权限，只读查询、不做数据修改。
    /// </summary>
    [HttpGet("summary")]
    [Permission(PermissionCodes.DashboardView)]
    public async Task<ApiResult<DashboardSummaryDto>> GetSummary()
        => ApiResult<DashboardSummaryDto>.Ok(await _dashboardService.GetSummaryAsync());
}
