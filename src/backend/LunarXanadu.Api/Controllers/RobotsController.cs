// 机器人通知控制器：查看钉钉/企业微信机器人通知的运行模式与渠道配置状态，
// 并支持向指定渠道发送测试文本消息以验证 Webhook 与签名配置是否可用。
// 路由前缀：api/system/robots
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

/// <summary>
/// 系统管理模块下的机器人通知接口控制器，用于读取机器人通知配置摘要和发送测试消息。
/// 业务范围覆盖：GET config（查询通知模式及钉钉、企业微信渠道是否已配置 Webhook）、
/// POST test（按指定渠道发送测试文本消息并返回发送结果或错误信息）。
/// </summary>
[ApiController]
[Route("api/system/robots")]
[Authorize]
public class RobotsController : ControllerBase
{
    /// <summary>
    /// 机器人通知服务，负责读取日志模式/HTTP 模式等配置摘要，
    /// 并在测试发送时校验渠道与消息内容、按模式模拟发送或实际调用钉钉/企业微信 Webhook。
    /// </summary>
    private readonly RobotNotifyService _robotService;

    /// <summary>
    /// 注入机器人通知服务，由其为配置查询提供模式与渠道配置状态，并为测试接口执行消息发送。
    /// </summary>
    public RobotsController(RobotNotifyService robotService) => _robotService = robotService;

    /// <summary>
    /// 获取机器人通知配置摘要，不返回 Webhook 地址和签名密钥等敏感信息。
    /// 返回内容包含当前发送模式 Mode（Log 表示仅记录模拟消息，Http 表示真实发送）、
    /// 钉钉 Webhook 是否已配置 DingTalkConfigured，以及企业微信 Webhook 是否已配置 WeComConfigured。
    /// </summary>
    [HttpGet("config")]
    [Permission(PermissionCodes.Robot.List)]
    public ApiResult<RobotConfigDto> GetConfig() => ApiResult<RobotConfigDto>.Ok(_robotService.GetConfig());

    /// <summary>
    /// 发送机器人测试消息。请求体中的 Channel 仅支持 dingtalk 或 wecom，Content 为待发送的文本内容；
    /// Log 模式下不发出真实网络请求，只返回模拟发送结果，Http 模式下会向对应渠道 Webhook 发送文本消息
    /// （钉钉配置密钥时自动附加时间戳和 HMAC-SHA256 签名），并校验 HTTP 状态与返回的 errcode。
    /// 返回结果包含实际渠道、发送模式及成功提示或失败原因，接口外层统一返回发送成功消息。
    /// </summary>
    [HttpPost("test")]
    [Permission(PermissionCodes.Robot.Send)]
    [OperationLog("机器人通知", "发送测试消息")]
    public async Task<ApiResult<RobotTestResultDto>> Test([FromBody] RobotTestRequest request)
        => ApiResult<RobotTestResultDto>.Ok(await _robotService.SendAsync(request), "发送成功");
}
