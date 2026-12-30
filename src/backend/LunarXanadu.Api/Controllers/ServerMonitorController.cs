// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/ServerMonitorController.cs（Web API 控制器、中间件、过滤器与后台服务）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

/// <summary>
/// ServerMonitorController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/ServerMonitorController.cs）
/// </summary>
[ApiController]
[Route("api/monitor/server")]
[Authorize]
public class ServerMonitorController : ControllerBase
{
    private readonly ServerMonitorService _serverMonitorService;

    /// <summary>
    /// 构造函数：初始化 ServerMonitorController 实例及其依赖
    /// </summary>
    public ServerMonitorController(ServerMonitorService serverMonitorService)
    {
        _serverMonitorService = serverMonitorService;
    }

    /// <summary>
    /// 获取（ServerMonitorController.Get）
    /// </summary>
    [HttpGet]
    [Permission(PermissionCodes.Server.View)]
    public async Task<ApiResult<ServerMonitorDto>> Get(CancellationToken cancellationToken)
        => ApiResult<ServerMonitorDto>.Ok(await _serverMonitorService.GetAsync(cancellationToken));
}
