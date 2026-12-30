// 数据大屏控制器：提供可视化大屏所需的全局概览统计数据，包括用户/角色/在线会话、
// 登录统计与近七天登录趋势、有效公告数、待处理后台任务数以及 GoView 大屏嵌入地址。
// 路由前缀：api/screen
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

/// <summary>
/// 数据大屏接口控制器，负责汇总展示系统运行概况数据供大屏页面轮询展示。
/// 业务范围覆盖：GET overview（获取用户数、角色数、在线人数、今日及累计登录次数、
/// 有效公告数、待处理任务数、最近七天每日登录趋势和 GoView 大屏地址配置）。
/// </summary>
[ApiController]
[Route("api/screen")]
[Authorize]
public class ScreenController : ControllerBase
{
    /// <summary>
    /// 大屏概览统计服务，负责从用户、角色、在线会话、登录日志、公告、后台任务和系统配置表
    /// 聚合计算大屏展示所需的各项指标与近七天登录趋势。
    /// </summary>
    private readonly ScreenService _screenService;

    /// <summary>
    /// 注入大屏概览统计服务，由 Overview 接口调用其聚合查询并返回实时统计结果。
    /// </summary>
    public ScreenController(ScreenService screenService) => _screenService = screenService;

    /// <summary>
    /// 获取数据大屏全局概览统计。返回未删除用户数与角色数、未过期在线会话数、今日成功登录次数
    /// 与历史登录总数、启用中的公告数量、状态为待处理或处理中的后台任务数量、最近七天按日
    /// 统计的成功登录趋势，以及系统配置项 screen.goview.url 指定的 GoView 大屏访问地址（未配置则为空）。
    /// </summary>
    [HttpGet("overview")]
    [Permission(PermissionCodes.Screen.View)]
    public async Task<ApiResult<ScreenOverviewDto>> Overview()
        => ApiResult<ScreenOverviewDto>.Ok(await _screenService.GetOverviewAsync());
}
