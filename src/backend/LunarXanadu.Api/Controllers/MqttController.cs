using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

[ApiController]
[Route("api/system/mqtt")]
[Authorize]
public class MqttController : ControllerBase
{
    private readonly MqttService _mqttService;
    private readonly ICurrentUser _currentUser;

    public MqttController(MqttService mqttService, ICurrentUser currentUser)
    {
        _mqttService = mqttService;
        _currentUser = currentUser;
    }

    [HttpGet("status")]
    [Permission(PermissionCodes.Extension.IntegrationList)]
    public ApiResult<MqttStatusDto> GetStatus() => ApiResult<MqttStatusDto>.Ok(_mqttService.GetStatus());

    [HttpPost("publish")]
    [Permission(PermissionCodes.Extension.IntegrationManage)]
    [OperationLog("MQTT", "发布消息")]
    public async Task<ApiResult<MqttPublishResultDto>> Publish([FromBody] MqttPublishRequest request)
        => ApiResult<MqttPublishResultDto>.Ok(await _mqttService.PublishAsync(request, _currentUser.Account), "发布成功");
}
