// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/RobotsController.cs（Web API 控制器、中间件、过滤器与后台服务）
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
/// RobotsController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/RobotsController.cs）
/// </summary>
[ApiController]
[Route("api/system/robots")]
[Authorize]
public class RobotsController : ControllerBase
{
    private readonly RobotNotifyService _robotService;

    /// <summary>
    /// 构造函数：初始化 RobotsController 实例及其依赖
    /// </summary>
    public RobotsController(RobotNotifyService robotService) => _robotService = robotService;

    /// <summary>
    /// 获取配置（RobotsController.GetConfig）
    /// </summary>
    [HttpGet("config")]
    [Permission(PermissionCodes.Robot.List)]
    public ApiResult<RobotConfigDto> GetConfig() => ApiResult<RobotConfigDto>.Ok(_robotService.GetConfig());

    /// <summary>
    /// 测试（RobotsController.Test）
    /// </summary>
    [HttpPost("test")]
    [Permission(PermissionCodes.Robot.Send)]
    [OperationLog("机器人通知", "发送测试消息")]
    public async Task<ApiResult<RobotTestResultDto>> Test([FromBody] RobotTestRequest request)
        => ApiResult<RobotTestResultDto>.Ok(await _robotService.SendAsync(request), "发送成功");
}
