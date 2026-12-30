// ------------------------------------------------------------
// MQTT 集成模块 API 控制器（路由前缀：api/system/mqtt）。
// 负责查询 MQTT 集成配置与运行模式状态，以及以 Log 模拟或 Real 真实 Broker 模式发布消息并记录领域事件。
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
/// MQTT 集成模块的控制器，用于观察和验证系统的 MQTT 消息通道。
/// 状态接口返回当前配置是否启用、运行模式、Broker 地址端口、发布/订阅主题及配置完整性；
/// 发布接口支持在 Log 模拟模式下仅写入领域事件，或在 Real 模式下通过 TCP 执行 MQTT 3.1.1 连接与发布，
/// 两种模式都会把本次发布记录为领域事件，便于集成联调和审计。
/// 状态查询需要集成查看权限，发布操作需要集成管理权限并记录操作日志。
/// </summary>
[ApiController]
[Route("api/system/mqtt")]
[Authorize]
public class MqttController : ControllerBase
{
    /// <summary>
    /// MQTT 业务服务：读取 MQTT 配置生成状态视图；执行发布前的启用状态、Broker 配置与主题校验，
    /// 在 Real 模式调用 MQTT 客户端发布，Log 模式仅模拟发布，并统一写入领域事件日志。
    /// </summary>
    private readonly MqttService _mqttService;

    /// <summary>
    /// 当前请求的登录用户信息：发布消息时提供当前登录账号，作为写入领域事件的创建人 CreateBy。
    /// </summary>
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：注入 MQTT 业务服务（配置状态读取、消息发布与领域事件落库）和当前用户上下文（获取发布操作账号）。
    /// </summary>
    public MqttController(MqttService mqttService, ICurrentUser currentUser)
    {
        _mqttService = mqttService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 查询当前 MQTT 集成配置状态，不主动连接 Broker。返回配置是否启用、运行模式（仅当配置为 Real 时返回 Real，否则为 Log）、
    /// Broker 主机与端口、默认发布主题、订阅主题，以及 Broker 是否已配置（Host 非空且 Port 大于 0）。
    /// 需要集成查看权限，供集成配置页展示当前 MQTT 通道状态。
    /// </summary>
    [HttpGet("status")]
    [Permission(PermissionCodes.Extension.IntegrationList)]
    public ApiResult<MqttStatusDto> GetStatus() => ApiResult<MqttStatusDto>.Ok(_mqttService.GetStatus());

    /// <summary>
    /// 通过 MQTT 集成发布一条消息。request.Topic 为空时使用配置的默认发布主题，EventName 为空时默认记为 MqttPublished，
    /// Payload 为消息内容（最长 4000 字符）；服务层先确认 MQTT 已启用，在 Real 模式下要求 Broker 配置完整并连接 Broker 发布，
    /// 在 Log 模式下仅模拟发布；发布成功或模拟完成后都会写入领域事件日志（超出 4000 字符的 Payload 截断保存，创建人取当前账号）。
    /// 返回实际运行模式、使用的主题、事件名和发布结果说明；需要集成管理权限，并写入“MQTT/发布消息”操作日志。
    /// </summary>
    [HttpPost("publish")]
    [Permission(PermissionCodes.Extension.IntegrationManage)]
    [OperationLog("MQTT", "发布消息")]
    public async Task<ApiResult<MqttPublishResultDto>> Publish([FromBody] MqttPublishRequest request)
        => ApiResult<MqttPublishResultDto>.Ok(await _mqttService.PublishAsync(request, _currentUser.Account), "发布成功");
}
