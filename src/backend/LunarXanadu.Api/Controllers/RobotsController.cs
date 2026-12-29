using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

[ApiController]
[Route("api/system/robots")]
[Authorize]
public class RobotsController : ControllerBase
{
    private readonly RobotNotifyService _robotService;

    public RobotsController(RobotNotifyService robotService) => _robotService = robotService;

    [HttpGet("config")]
    [Permission(PermissionCodes.Robot.List)]
    public ApiResult<RobotConfigDto> GetConfig() => ApiResult<RobotConfigDto>.Ok(_robotService.GetConfig());

    [HttpPost("test")]
    [Permission(PermissionCodes.Robot.Send)]
    [OperationLog("机器人通知", "发送测试消息")]
    public async Task<ApiResult<RobotTestResultDto>> Test([FromBody] RobotTestRequest request)
        => ApiResult<RobotTestResultDto>.Ok(await _robotService.SendAsync(request), "发送成功");
}
