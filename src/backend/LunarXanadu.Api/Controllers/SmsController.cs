// ------------------------------------------------------------
// 系统管理 · 短信管理控制器
// 提供短信通道配置查看、短信发送记录分页查询，以及按当前配置模式向指定手机号发送短信的能力。
// 路由前缀：api/system/sms；接口要求登录并校验 Sms 权限点，发送操作记录操作日志。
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
/// 短信管理控制器（系统管理模块）。
/// 负责短信通道运行配置的只读展示、SysSmsLog 短信发送日志的分页检索，以及短信发送入口；
/// 实际发送由 SmsService 按配置模式（log、http、aliyun、tencent）落库并调用对应通道，同时回写发送状态与失败原因。
/// </summary>
[ApiController]
[Route("api/system/sms")]
[Authorize]
public class SmsController : ControllerBase
{
    /// <summary>短信业务服务：读取归一化后的通道配置、分页查询短信日志，并执行发送、结果回写与失败异常转换。</summary>
    private readonly SmsService _smsService;

    /// <summary>当前登录用户访问器：提供操作人账号，用于写入短信日志的发送人和最后修改人字段。</summary>
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 注入短信业务服务与当前登录用户访问器：前者负责配置读取、日志查询和短信发送，
    /// 后者提供当前登录账号作为短信记录的操作审计人。
    /// </summary>
    public SmsController(SmsService smsService, ICurrentUser currentUser)
    {
        _smsService = smsService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 获取当前生效的短信发送配置。
    /// 返回归一化后的发送模式名称（如 log、http、aliyun、tencent）、HTTP 网关地址和短信签名，
    /// 不返回 AccessKey、Secret、SdkAppId 等任何敏感凭据，供前端展示当前通道类型。
    /// </summary>
    [HttpGet("config")]
    [Permission(PermissionCodes.Sms.List)]
    public ApiResult<SmsConfigDto> GetConfig() => ApiResult<SmsConfigDto>.Ok(_smsService.GetConfig());

    /// <summary>
    /// 分页查询未删除的短信发送日志。
    /// 支持按发送状态（0 未成功、1 成功）筛选，并可按关键字模糊匹配手机号、短信内容或模板编码；
    /// 按主键倒序返回手机号、模板编码、带签名的短信内容、通道提供方、状态、失败原因、发送时间及操作人。
    /// </summary>
    [HttpGet]
    [Permission(PermissionCodes.Sms.List)]
    public async Task<ApiResult<PageResult<SmsLogDto>>> GetPage([FromQuery] SmsLogQuery query)
        => ApiResult<PageResult<SmsLogDto>>.Ok(await _smsService.GetPageAsync(query));

    /// <summary>
    /// 向指定手机号发送一条短信。
    /// 请求体包含手机号（6-20 位纯数字）、可选模板编码、短信正文（必填，最长 500 字符）及可选模板参数列表；
    /// 服务会为正文拼接短信签名，先以未成功状态写入 SysSmsLog，再按配置模式调用 HTTP 网关、阿里云或腾讯云
    /// （log 模式仅记录不实际外发），成功时置状态为 1 并记录发送时间，失败时保存错误信息并抛出业务异常。
    /// 发送成功返回本次短信日志 DTO，当前登录账号作为创建人与修改人写入日志。
    /// </summary>
    [HttpPost("send")]
    [Permission(PermissionCodes.Sms.Send)]
    [OperationLog("短信发送", "发送短信")]
    public async Task<ApiResult<SmsLogDto>> Send([FromBody] SendSmsRequest request)
        => ApiResult<SmsLogDto>.Ok(await _smsService.SendAsync(request, _currentUser.Account), "发送成功");
}
