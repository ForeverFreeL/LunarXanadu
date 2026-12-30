// 生态集成控制器：对外提供金蝶 K3Cloud 与 ReZero 报表两类第三方生态的配置状态查询、连通性测试与服务调用入口。
// 该控制器只负责权限校验与 HTTP 协议适配，具体的 K3Cloud WebAPI 调用、ReZero 报表列表拉取与报表渲染由对应应用服务完成。
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

/// <summary>
/// 生态集成控制器，挂载在 <c>api/system</c> 路由下，是系统管理模块中第三方生态对接的统一入口。
/// 负责金蝶 K3Cloud 的状态探查、Mock/Real 连接测试与业务服务调用，以及 ReZero 报表插件的状态查询、报表清单获取与按报表编码渲染结果；
/// 所有接口均要求登录，并按集成查看/管理权限区分只读查询与写操作。
/// </summary>
[ApiController]
[Route("api/system")]
[Authorize]
public class EcosystemController : ControllerBase
{
    // 金蝶 K3Cloud 集成服务：负责判断插件是否启用与配置完整，并在 Mock 或真实模式下完成登录校验和业务服务调用。
    private readonly K3CloudService _k3CloudService;
    // ReZero 报表集成服务：负责读取报表插件开关与地址，拉取可用报表清单，并按报表编码与参数渲染表格数据。
    private readonly ReZeroService _reZeroService;

    /// <summary>
    /// 注入生态集成控制器所需的两个外部系统适配服务：<paramref name="k3CloudService"/> 承担金蝶云星空侧的连接与调用，
    /// <paramref name="reZeroService"/> 承担 ReZero 报表侧的清单与渲染，两者均按配置在 Mock 与真实模式间切换。
    /// </summary>
    public EcosystemController(K3CloudService k3CloudService, ReZeroService reZeroService)
    {
        _k3CloudService = k3CloudService;
        _reZeroService = reZeroService;
    }

    /// <summary>
    /// 查询金蝶 K3Cloud 集成的当前配置状态：返回插件是否启用、运行模式（Mock 或 Real）、BaseUrl 与 AcctId 是否已配置完成以及服务地址。
    /// 该接口不发起远程请求，仅用于前端展示集成配置概况，需要集成列表查看权限。
    /// </summary>
    [HttpGet("k3cloud/status")]
    [Permission(PermissionCodes.Extension.IntegrationList)]
    public ApiResult<K3CloudStatusDto> K3Status() => ApiResult<K3CloudStatusDto>.Ok(_k3CloudService.GetStatus());

    /// <summary>
    /// 测试金蝶 K3Cloud 连接是否可用：未启用插件时直接报错；Mock 模式返回模拟成功提示；
    /// Real 模式使用已配置的 BaseUrl、AcctId、用户名与密码调用 ValidateUser 登录校验，并返回原始响应体供排查。
    /// 该操作会实际访问外部系统，需要集成管理权限并记录“生态集成/金蝶连接测试”操作日志。
    /// </summary>
    [HttpPost("k3cloud/test")]
    [Permission(PermissionCodes.Extension.IntegrationManage)]
    [OperationLog("生态集成", "金蝶连接测试")]
    public async Task<ApiResult<K3ExecuteResultDto>> K3Test()
        => ApiResult<K3ExecuteResultDto>.Ok(await _k3CloudService.TestConnectionAsync());

    /// <summary>
    /// 调用金蝶 K3Cloud 的指定业务服务（如保存单据、查询表单等）：<paramref name="request"/> 中的 ServiceName 为目标服务名
    /// （仅允许字母、数字、点和下划线），ParametersJson 为可选的服务参数 JSON。
    /// Mock 模式会回显参数并标记为模拟成功；Real 模式先登录换取会话 Cookie，再 POST 到对应 <c>.common.kdsvc</c> 接口，
    /// 返回包含模式、成功标记、服务名、提示信息与截断后原始响应的执行结果。该操作需要集成管理权限并记录操作日志。
    /// </summary>
    [HttpPost("k3cloud/execute")]
    [Permission(PermissionCodes.Extension.IntegrationManage)]
    [OperationLog("生态集成", "金蝶服务调用")]
    public async Task<ApiResult<K3ExecuteResultDto>> K3Execute([FromBody] K3ExecuteRequest request)
        => ApiResult<K3ExecuteResultDto>.Ok(await _k3CloudService.ExecuteAsync(request));

    /// <summary>
    /// 查询 ReZero 报表插件的当前配置状态：返回是否启用、运行模式（Mock 或 Real）、BaseUrl 是否已配置以及服务地址。
    /// 仅用于前端判断报表功能可用性，不访问远端服务，需要集成列表查看权限。
    /// </summary>
    [HttpGet("reports/status")]
    [Permission(PermissionCodes.Extension.IntegrationList)]
    public ApiResult<ReZeroStatusDto> ReportStatus() => ApiResult<ReZeroStatusDto>.Ok(_reZeroService.GetStatus());

    /// <summary>
    /// 获取 ReZero 报表插件可用的报表清单：Mock 模式返回内置的三张示例报表（用户统计、登录趋势、审批概览）；
    /// Real 模式携带 API Key 请求配置的报表列表地址，并兼容数组或 data/items/reports/result 包装结构解析出编码、名称与描述，
    /// 响应无法解析为标准报表结构时保留原始响应体返回。
    /// </summary>
    [HttpGet("reports/list")]
    [Permission(PermissionCodes.Extension.IntegrationList)]
    public async Task<ApiResult<ReportListDto>> ReportList()
        => ApiResult<ReportListDto>.Ok(await _reZeroService.GetReportsAsync());

    /// <summary>
    /// 按报表编码渲染报表数据：<paramref name="request"/> 的 Code 指定报表编码（会统一转为小写），Params 为可选查询参数字典。
    /// Mock 模式下基于本地用户、登录日志、审批实例表生成示例表格（含列与行）；Real 模式调用 ReZero 渲染接口并返回原始结果，
    /// 编码不存在或插件未启用时返回业务异常。
    /// </summary>
    [HttpPost("reports/render")]
    [Permission(PermissionCodes.Extension.IntegrationList)]
    public async Task<ApiResult<ReportRenderResultDto>> ReportRender([FromBody] ReportRenderRequest request)
        => ApiResult<ReportRenderResultDto>.Ok(await _reZeroService.RenderAsync(request));
}
