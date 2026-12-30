// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/MqttController.cs（Web API 控制器、中间件、过滤器与后台服务）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

/// <summary>
/// MqttController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/MqttController.cs）
/// </summary>
[ApiController]
[Route("api/system/mqtt")]
[Authorize]
public class MqttController : ControllerBase
{
    private readonly MqttService _mqttService;
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：初始化 MqttController 实例及其依赖
    /// </summary>
    public MqttController(MqttService mqttService, ICurrentUser currentUser)
    {
        _mqttService = mqttService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 获取状态（MqttController.GetStatus）
    /// </summary>
    [HttpGet("status")]
    [Permission(PermissionCodes.Extension.IntegrationList)]
    public ApiResult<MqttStatusDto> GetStatus() => ApiResult<MqttStatusDto>.Ok(_mqttService.GetStatus());

    /// <summary>
    /// 发布（MqttController.Publish）
    /// </summary>
    [HttpPost("publish")]
    [Permission(PermissionCodes.Extension.IntegrationManage)]
    [OperationLog("MQTT", "发布消息")]
    public async Task<ApiResult<MqttPublishResultDto>> Publish([FromBody] MqttPublishRequest request)
        => ApiResult<MqttPublishResultDto>.Ok(await _mqttService.PublishAsync(request, _currentUser.Account), "发布成功");
}
