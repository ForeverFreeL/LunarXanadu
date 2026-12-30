// ------------------------------------------------------------
// 运维监控 · 服务器监控控制器
// 提供当前后端服务所在主机与进程的实时运行指标查询，用于后台服务器监控面板展示。
// 路由前缀：api/monitor/server；接口要求登录并校验 Server.View 权限点。
// ------------------------------------------------------------
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

/// <summary>
/// 服务器监控控制器（运维监控模块）。
/// 对外暴露单个监控快照接口，由 ServerMonitorService 采样当前服务进程的 CPU、内存、GC 堆、线程数，
/// 以及主机名、操作系统与 .NET 运行时信息、各磁盘容量与使用率，供监控页面轮询展示。
/// </summary>
[ApiController]
[Route("api/monitor/server")]
[Authorize]
public class ServerMonitorController : ControllerBase
{
    /// <summary>服务器监控业务服务：负责在短时间窗口内采样当前进程 CPU 占用，并汇总内存、GC、线程和磁盘等主机运行指标。</summary>
    private readonly ServerMonitorService _serverMonitorService;

    /// <summary>
    /// 注入服务器监控业务服务，由其在每次请求时实时读取当前进程与主机磁盘状态并组装监控快照。
    /// </summary>
    public ServerMonitorController(ServerMonitorService serverMonitorService)
    {
        _serverMonitorService = serverMonitorService;
    }

    /// <summary>
    /// 获取当前后端服务所在服务器的实时监控快照。
    /// 服务通过约 200ms 的进程 CPU 时间片差值估算 CPU 使用率，并返回机器名、操作系统与 .NET 运行时描述、
    /// 处理器数、进程 ID、服务启动时间与运行时长、工作集/私有内存/GC 堆大小、线程数、可用内存总量，
    /// 以及各就绪磁盘的盘符、文件系统、总容量、剩余空间和使用率；cancellationToken 用于在采样等待期间取消请求。
    /// </summary>
    [HttpGet]
    [Permission(PermissionCodes.Server.View)]
    public async Task<ApiResult<ServerMonitorDto>> Get(CancellationToken cancellationToken)
        => ApiResult<ServerMonitorDto>.Ok(await _serverMonitorService.GetAsync(cancellationToken));
}
