using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

[ApiController]
[Route("api/system/extensions")]
[Authorize]
public class ExtensionsController : ControllerBase
{
    private readonly TenantService _tenantService;
    private readonly PluginService _pluginService;
    private readonly IntegrationConfigService _integrationService;
    private readonly ICurrentUser _currentUser;

    public ExtensionsController(TenantService tenantService, PluginService pluginService, IntegrationConfigService integrationService, ICurrentUser currentUser)
    {
        _tenantService = tenantService;
        _pluginService = pluginService;
        _integrationService = integrationService;
        _currentUser = currentUser;
    }

    [HttpGet("tenants")]
    [Permission(PermissionCodes.Extension.TenantList)]
    public async Task<ApiResult<PageResult<TenantDto>>> GetTenants([FromQuery] TenantQuery query)
        => ApiResult<PageResult<TenantDto>>.Ok(await _tenantService.GetPageAsync(query));

    [HttpPost("tenants")]
    [Permission(PermissionCodes.Extension.TenantManage)]
    [OperationLog("多租户", "新增租户")]
    public async Task<ApiResult<long>> CreateTenant([FromBody] SaveTenantRequest request)
        => ApiResult<long>.Ok(await _tenantService.CreateTenantAsync(request, _currentUser.Account), "新增成功");

    [HttpPut("tenants/{id:long}")]
    [Permission(PermissionCodes.Extension.TenantManage)]
    [OperationLog("多租户", "编辑租户")]
    public async Task<ApiResult<object?>> UpdateTenant(long id, [FromBody] SaveTenantRequest request)
    {
        await _tenantService.UpdateTenantAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    [HttpDelete("tenants/{id:long}")]
    [Permission(PermissionCodes.Extension.TenantManage)]
    [OperationLog("多租户", "删除租户")]
    public async Task<ApiResult<object?>> DeleteTenant(long id)
    {
        await _tenantService.DeleteTenantAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }

    [HttpGet("packages")]
    [Permission(PermissionCodes.Extension.TenantList)]
    public async Task<ApiResult<List<TenantPackageDto>>> GetPackages()
        => ApiResult<List<TenantPackageDto>>.Ok(await _tenantService.GetPackagesAsync());

    [HttpPost("packages")]
    [Permission(PermissionCodes.Extension.TenantManage)]
    [OperationLog("多租户", "新增套餐")]
    public async Task<ApiResult<long>> CreatePackage([FromBody] SaveTenantPackageRequest request)
        => ApiResult<long>.Ok(await _tenantService.CreatePackageAsync(request, _currentUser.Account), "新增成功");

    [HttpPut("packages/{id:long}")]
    [Permission(PermissionCodes.Extension.TenantManage)]
    [OperationLog("多租户", "编辑套餐")]
    public async Task<ApiResult<object?>> UpdatePackage(long id, [FromBody] SaveTenantPackageRequest request)
    {
        await _tenantService.UpdatePackageAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    [HttpDelete("packages/{id:long}")]
    [Permission(PermissionCodes.Extension.TenantManage)]
    [OperationLog("多租户", "删除套餐")]
    public async Task<ApiResult<object?>> DeletePackage(long id)
    {
        await _tenantService.DeletePackageAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }

    [HttpGet("plugins")]
    [Permission(PermissionCodes.Extension.PluginList)]
    public async Task<ApiResult<PageResult<PluginDto>>> GetPlugins([FromQuery] PluginQuery query)
        => ApiResult<PageResult<PluginDto>>.Ok(await _pluginService.GetPageAsync(query));

    [HttpPost("plugins/{id:long}/toggle")]
    [Permission(PermissionCodes.Extension.PluginUpdate)]
    [OperationLog("插件管理", "切换插件状态")]
    public async Task<ApiResult<object?>> TogglePlugin(long id, [FromBody] TogglePluginRequest request)
    {
        await _pluginService.ToggleAsync(id, request.Enabled, _currentUser.Account);
        return ApiResult.Ok(null, "操作成功");
    }

    [HttpGet("integrations")]
    [Permission(PermissionCodes.Extension.IntegrationList)]
    public async Task<ApiResult<PageResult<IntegrationDto>>> GetIntegrations([FromQuery] IntegrationQuery query)
        => ApiResult<PageResult<IntegrationDto>>.Ok(await _integrationService.GetPageAsync(query));

    [HttpPost("integrations")]
    [Permission(PermissionCodes.Extension.IntegrationManage)]
    [OperationLog("集成配置", "新增配置")]
    public async Task<ApiResult<long>> CreateIntegration([FromBody] SaveIntegrationRequest request)
        => ApiResult<long>.Ok(await _integrationService.CreateAsync(request, _currentUser.Account), "新增成功");

    [HttpPut("integrations/{id:long}")]
    [Permission(PermissionCodes.Extension.IntegrationManage)]
    [OperationLog("集成配置", "编辑配置")]
    public async Task<ApiResult<object?>> UpdateIntegration(long id, [FromBody] SaveIntegrationRequest request)
    {
        await _integrationService.UpdateAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    [HttpDelete("integrations/{id:long}")]
    [Permission(PermissionCodes.Extension.IntegrationManage)]
    [OperationLog("集成配置", "删除配置")]
    public async Task<ApiResult<object?>> DeleteIntegration(long id)
    {
        await _integrationService.DeleteAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }
}
