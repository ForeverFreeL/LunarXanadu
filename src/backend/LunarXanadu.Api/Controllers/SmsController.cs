using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

[ApiController]
[Route("api/system/sms")]
[Authorize]
public class SmsController : ControllerBase
{
    private readonly SmsService _smsService;
    private readonly ICurrentUser _currentUser;

    public SmsController(SmsService smsService, ICurrentUser currentUser)
    {
        _smsService = smsService;
        _currentUser = currentUser;
    }

    [HttpGet("config")]
    [Permission(PermissionCodes.Sms.List)]
    public ApiResult<SmsConfigDto> GetConfig() => ApiResult<SmsConfigDto>.Ok(_smsService.GetConfig());

    [HttpGet]
    [Permission(PermissionCodes.Sms.List)]
    public async Task<ApiResult<PageResult<SmsLogDto>>> GetPage([FromQuery] SmsLogQuery query)
        => ApiResult<PageResult<SmsLogDto>>.Ok(await _smsService.GetPageAsync(query));

    [HttpPost("send")]
    [Permission(PermissionCodes.Sms.Send)]
    [OperationLog("短信发送", "发送短信")]
    public async Task<ApiResult<SmsLogDto>> Send([FromBody] SendSmsRequest request)
        => ApiResult<SmsLogDto>.Ok(await _smsService.SendAsync(request, _currentUser.Account), "发送成功");
}
