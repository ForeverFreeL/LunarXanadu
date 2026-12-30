using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

[ApiController]
[Route("api/system")]
[Authorize]
public class EcosystemController : ControllerBase
{
    private readonly K3CloudService _k3CloudService;
    private readonly ReZeroService _reZeroService;

    public EcosystemController(K3CloudService k3CloudService, ReZeroService reZeroService)
    {
        _k3CloudService = k3CloudService;
        _reZeroService = reZeroService;
    }

    [HttpGet("k3cloud/status")]
    [Permission(PermissionCodes.Extension.IntegrationList)]
    public ApiResult<K3CloudStatusDto> K3Status() => ApiResult<K3CloudStatusDto>.Ok(_k3CloudService.GetStatus());

    [HttpPost("k3cloud/test")]
    [Permission(PermissionCodes.Extension.IntegrationManage)]
    [OperationLog("生态集成", "金蝶连接测试")]
    public async Task<ApiResult<K3ExecuteResultDto>> K3Test()
        => ApiResult<K3ExecuteResultDto>.Ok(await _k3CloudService.TestConnectionAsync());

    [HttpPost("k3cloud/execute")]
    [Permission(PermissionCodes.Extension.IntegrationManage)]
    [OperationLog("生态集成", "金蝶服务调用")]
    public async Task<ApiResult<K3ExecuteResultDto>> K3Execute([FromBody] K3ExecuteRequest request)
        => ApiResult<K3ExecuteResultDto>.Ok(await _k3CloudService.ExecuteAsync(request));

    [HttpGet("reports/status")]
    [Permission(PermissionCodes.Extension.IntegrationList)]
    public ApiResult<ReZeroStatusDto> ReportStatus() => ApiResult<ReZeroStatusDto>.Ok(_reZeroService.GetStatus());

    [HttpGet("reports/list")]
    [Permission(PermissionCodes.Extension.IntegrationList)]
    public async Task<ApiResult<ReportListDto>> ReportList()
        => ApiResult<ReportListDto>.Ok(await _reZeroService.GetReportsAsync());

    [HttpPost("reports/render")]
    [Permission(PermissionCodes.Extension.IntegrationList)]
    public async Task<ApiResult<ReportRenderResultDto>> ReportRender([FromBody] ReportRenderRequest request)
        => ApiResult<ReportRenderResultDto>.Ok(await _reZeroService.RenderAsync(request));
}
