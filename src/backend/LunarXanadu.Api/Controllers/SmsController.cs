// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/SmsController.cs（Web API 控制器、中间件、过滤器与后台服务）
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
/// SmsController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/SmsController.cs）
/// </summary>
[ApiController]
[Route("api/system/sms")]
[Authorize]
public class SmsController : ControllerBase
{
    private readonly SmsService _smsService;
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：初始化 SmsController 实例及其依赖
    /// </summary>
    public SmsController(SmsService smsService, ICurrentUser currentUser)
    {
        _smsService = smsService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 获取配置（SmsController.GetConfig）
    /// </summary>
    [HttpGet("config")]
    [Permission(PermissionCodes.Sms.List)]
    public ApiResult<SmsConfigDto> GetConfig() => ApiResult<SmsConfigDto>.Ok(_smsService.GetConfig());

    /// <summary>
    /// 分页查询（SmsController.GetPage）
    /// </summary>
    [HttpGet]
    [Permission(PermissionCodes.Sms.List)]
    public async Task<ApiResult<PageResult<SmsLogDto>>> GetPage([FromQuery] SmsLogQuery query)
        => ApiResult<PageResult<SmsLogDto>>.Ok(await _smsService.GetPageAsync(query));

    /// <summary>
    /// 发送（SmsController.Send）
    /// </summary>
    [HttpPost("send")]
    [Permission(PermissionCodes.Sms.Send)]
    [OperationLog("短信发送", "发送短信")]
    public async Task<ApiResult<SmsLogDto>> Send([FromBody] SendSmsRequest request)
        => ApiResult<SmsLogDto>.Ok(await _smsService.SendAsync(request, _currentUser.Account), "发送成功");
}
