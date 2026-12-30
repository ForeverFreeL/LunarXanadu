// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/EcosystemController.cs（Web API 控制器、中间件、过滤器与后台服务）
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
/// EcosystemController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/EcosystemController.cs）
/// </summary>
[ApiController]
[Route("api/system")]
[Authorize]
public class EcosystemController : ControllerBase
{
    private readonly K3CloudService _k3CloudService;
    private readonly ReZeroService _reZeroService;

    /// <summary>
    /// 构造函数：初始化 EcosystemController 实例及其依赖
    /// </summary>
    public EcosystemController(K3CloudService k3CloudService, ReZeroService reZeroService)
    {
        _k3CloudService = k3CloudService;
        _reZeroService = reZeroService;
    }

    /// <summary>
    /// K3 状态（EcosystemController.K3Status）
    /// </summary>
    [HttpGet("k3cloud/status")]
    [Permission(PermissionCodes.Extension.IntegrationList)]
    public ApiResult<K3CloudStatusDto> K3Status() => ApiResult<K3CloudStatusDto>.Ok(_k3CloudService.GetStatus());

    /// <summary>
    /// K3 测试（EcosystemController.K3Test）
    /// </summary>
    [HttpPost("k3cloud/test")]
    [Permission(PermissionCodes.Extension.IntegrationManage)]
    [OperationLog("生态集成", "金蝶连接测试")]
    public async Task<ApiResult<K3ExecuteResultDto>> K3Test()
        => ApiResult<K3ExecuteResultDto>.Ok(await _k3CloudService.TestConnectionAsync());

    /// <summary>
    /// K3 执行（EcosystemController.K3Execute）
    /// </summary>
    [HttpPost("k3cloud/execute")]
    [Permission(PermissionCodes.Extension.IntegrationManage)]
    [OperationLog("生态集成", "金蝶服务调用")]
    public async Task<ApiResult<K3ExecuteResultDto>> K3Execute([FromBody] K3ExecuteRequest request)
        => ApiResult<K3ExecuteResultDto>.Ok(await _k3CloudService.ExecuteAsync(request));

    /// <summary>
    /// Report 状态（EcosystemController.ReportStatus）
    /// </summary>
    [HttpGet("reports/status")]
    [Permission(PermissionCodes.Extension.IntegrationList)]
    public ApiResult<ReZeroStatusDto> ReportStatus() => ApiResult<ReZeroStatusDto>.Ok(_reZeroService.GetStatus());

    /// <summary>
    /// Report 列表（EcosystemController.ReportList）
    /// </summary>
    [HttpGet("reports/list")]
    [Permission(PermissionCodes.Extension.IntegrationList)]
    public async Task<ApiResult<ReportListDto>> ReportList()
        => ApiResult<ReportListDto>.Ok(await _reZeroService.GetReportsAsync());

    /// <summary>
    /// Report 渲染（EcosystemController.ReportRender）
    /// </summary>
    [HttpPost("reports/render")]
    [Permission(PermissionCodes.Extension.IntegrationList)]
    public async Task<ApiResult<ReportRenderResultDto>> ReportRender([FromBody] ReportRenderRequest request)
        => ApiResult<ReportRenderResultDto>.Ok(await _reZeroService.RenderAsync(request));
}
