// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/ExtensionsController.cs（Web API 控制器、中间件、过滤器与后台服务）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.Data.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SqlSugar;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Infrastructure.Data;

namespace LunarXanadu.Api.Controllers;

/// <summary>
/// ExtensionsController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/ExtensionsController.cs）
/// </summary>
[ApiController]
[Route("api/system/extensions")]
[Authorize]
public class ExtensionsController : ControllerBase
{
    private readonly TenantService _tenantService;
    private readonly PluginService _pluginService;
    private readonly IntegrationConfigService _integrationService;
    private readonly ICurrentUser _currentUser;
    private readonly IConfiguration _configuration;
    private readonly IWebHostEnvironment _environment;
    private readonly IPasswordHasher _passwordHasher;
    private readonly ILoggerFactory _loggerFactory;

    /// <summary>
    /// 构造函数：初始化 ExtensionsController 实例及其依赖
    /// </summary>
    public ExtensionsController(
        TenantService tenantService,
        PluginService pluginService,
        IntegrationConfigService integrationService,
        ICurrentUser currentUser,
        IConfiguration configuration,
        IWebHostEnvironment environment,
        IPasswordHasher passwordHasher,
        ILoggerFactory loggerFactory)
    {
        _tenantService = tenantService;
        _pluginService = pluginService;
        _integrationService = integrationService;
        _currentUser = currentUser;
        _configuration = configuration;
        _environment = environment;
        _passwordHasher = passwordHasher;
        _loggerFactory = loggerFactory;
    }

    /// <summary>
    /// 获取租户（ExtensionsController.GetTenants）
    /// </summary>
    [HttpGet("tenants")]
    [Permission(PermissionCodes.Extension.TenantList)]
    public async Task<ApiResult<PageResult<TenantDto>>> GetTenants([FromQuery] TenantQuery query)
        => ApiResult<PageResult<TenantDto>>.Ok(await _tenantService.GetPageAsync(query));

    /// <summary>
    /// 创建租户（ExtensionsController.CreateTenant）
    /// </summary>
    [HttpPost("tenants")]
    [Permission(PermissionCodes.Extension.TenantManage)]
    [OperationLog("多租户", "新增租户")]
    public async Task<ApiResult<long>> CreateTenant([FromBody] SaveTenantRequest request)
        => ApiResult<long>.Ok(await _tenantService.CreateTenantAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 更新租户（ExtensionsController.UpdateTenant）
    /// </summary>
    [HttpPut("tenants/{id:long}")]
    [Permission(PermissionCodes.Extension.TenantManage)]
    [OperationLog("多租户", "编辑租户")]
    public async Task<ApiResult<object?>> UpdateTenant(long id, [FromBody] SaveTenantRequest request)
    {
        await _tenantService.UpdateTenantAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    /// <summary>
    /// 删除租户（ExtensionsController.DeleteTenant）
    /// </summary>
    [HttpDelete("tenants/{id:long}")]
    [Permission(PermissionCodes.Extension.TenantManage)]
    [OperationLog("多租户", "删除租户")]
    public async Task<ApiResult<object?>> DeleteTenant(long id)
    {
        await _tenantService.DeleteTenantAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }

    /// <summary>
    /// 初始化租户数据库（ExtensionsController.InitTenantDatabase）
    /// </summary>
    [HttpPost("tenants/{id:long}/database/init")]
    [Permission(PermissionCodes.Extension.TenantManage)]
    [OperationLog("多租户", "初始化租户独立数据库")]
    public async Task<ApiResult<TenantDatabaseInitDto>> InitTenantDatabase(long id)
    {
        var tenant = await _tenantService.GetAsync(id);
        var dbTypeText = _configuration["Database:DbType"] ?? "Sqlite";
        if (!Enum.TryParse<DbType>(dbTypeText, ignoreCase: true, out var dbType))
        {
            throw new BusinessException($"不支持的数据库类型：{dbTypeText}");
        }

        if (dbType != DbType.Sqlite)
        {
            throw new BusinessException("当前在线初始化仅支持 SQLite 独立库文件；其他数据库类型请扩展租户连接串配置");
        }

        var baseConnection = _configuration.GetConnectionString("Default");
        if (string.IsNullOrWhiteSpace(baseConnection)) throw new BusinessException("缺少默认数据库连接串");
        var safeCode = string.Concat(tenant.Code.Where(ch => char.IsLetterOrDigit(ch) || ch is '_' or '-'));
        if (safeCode.Length == 0) safeCode = "tenant";
        var relativePath = $"Data/tenants/tenant_{id}_{safeCode}.db";
        var configuredRoot = _configuration["TenantDatabase:RootPath"];
        var root = string.IsNullOrWhiteSpace(configuredRoot)
            ? Path.GetFullPath(_environment.ContentRootPath)
            : Path.GetFullPath(configuredRoot);
        var fullPath = Path.GetFullPath(Path.Combine(root, relativePath));
        if (!fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new BusinessException("租户独立数据库路径不合法");
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        var builder = new DbConnectionStringBuilder { ConnectionString = baseConnection };
        builder["Data Source"] = fullPath;
        var logger = _loggerFactory.CreateLogger("TenantDatabase");
        await DbInitializer.InitializeIndependentTenantDatabaseAsync(
            id, builder.ConnectionString, dbType, _environment, _passwordHasher, logger);
        await _tenantService.SetIndependentDatabaseAsync(id, relativePath, _currentUser.Account);
        return ApiResult<TenantDatabaseInitDto>.Ok(new TenantDatabaseInitDto
        {
            TenantId = id,
            DatabasePath = relativePath,
            Initialized = true,
            Message = "独立数据库已初始化，该租户登录后将读写独立数据库文件"
        }, "初始化成功");
    }

    /// <summary>
    /// 禁用租户数据库（ExtensionsController.DisableTenantDatabase）
    /// </summary>
    [HttpDelete("tenants/{id:long}/database")]
    [Permission(PermissionCodes.Extension.TenantManage)]
    [OperationLog("多租户", "关闭租户独立数据库")]
    public async Task<ApiResult<object?>> DisableTenantDatabase(long id)
    {
        await _tenantService.SetIndependentDatabaseAsync(id, null, _currentUser.Account);
        return ApiResult.Ok(null, "已关闭独立数据库配置（数据文件保留）");
    }

    /// <summary>
    /// 获取套餐（ExtensionsController.GetPackages）
    /// </summary>
    [HttpGet("packages")]
    [Permission(PermissionCodes.Extension.TenantList)]
    public async Task<ApiResult<List<TenantPackageDto>>> GetPackages()
        => ApiResult<List<TenantPackageDto>>.Ok(await _tenantService.GetPackagesAsync());

    /// <summary>
    /// 创建套餐（ExtensionsController.CreatePackage）
    /// </summary>
    [HttpPost("packages")]
    [Permission(PermissionCodes.Extension.TenantManage)]
    [OperationLog("多租户", "新增套餐")]
    public async Task<ApiResult<long>> CreatePackage([FromBody] SaveTenantPackageRequest request)
        => ApiResult<long>.Ok(await _tenantService.CreatePackageAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 更新套餐（ExtensionsController.UpdatePackage）
    /// </summary>
    [HttpPut("packages/{id:long}")]
    [Permission(PermissionCodes.Extension.TenantManage)]
    [OperationLog("多租户", "编辑套餐")]
    public async Task<ApiResult<object?>> UpdatePackage(long id, [FromBody] SaveTenantPackageRequest request)
    {
        await _tenantService.UpdatePackageAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    /// <summary>
    /// 删除套餐（ExtensionsController.DeletePackage）
    /// </summary>
    [HttpDelete("packages/{id:long}")]
    [Permission(PermissionCodes.Extension.TenantManage)]
    [OperationLog("多租户", "删除套餐")]
    public async Task<ApiResult<object?>> DeletePackage(long id)
    {
        await _tenantService.DeletePackageAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }

    /// <summary>
    /// 获取插件（ExtensionsController.GetPlugins）
    /// </summary>
    [HttpGet("plugins")]
    [Permission(PermissionCodes.Extension.PluginList)]
    public async Task<ApiResult<PageResult<PluginDto>>> GetPlugins([FromQuery] PluginQuery query)
        => ApiResult<PageResult<PluginDto>>.Ok(await _pluginService.GetPageAsync(query));

    /// <summary>
    /// 切换插件（ExtensionsController.TogglePlugin）
    /// </summary>
    [HttpPost("plugins/{id:long}/toggle")]
    [Permission(PermissionCodes.Extension.PluginUpdate)]
    [OperationLog("插件管理", "切换插件状态")]
    public async Task<ApiResult<object?>> TogglePlugin(long id, [FromBody] TogglePluginRequest request)
    {
        await _pluginService.ToggleAsync(id, request.Enabled, _currentUser.Account);
        return ApiResult.Ok(null, "操作成功");
    }

    /// <summary>
    /// 获取集成（ExtensionsController.GetIntegrations）
    /// </summary>
    [HttpGet("integrations")]
    [Permission(PermissionCodes.Extension.IntegrationList)]
    public async Task<ApiResult<PageResult<IntegrationDto>>> GetIntegrations([FromQuery] IntegrationQuery query)
        => ApiResult<PageResult<IntegrationDto>>.Ok(await _integrationService.GetPageAsync(query));

    /// <summary>
    /// 创建集成（ExtensionsController.CreateIntegration）
    /// </summary>
    [HttpPost("integrations")]
    [Permission(PermissionCodes.Extension.IntegrationManage)]
    [OperationLog("集成配置", "新增配置")]
    public async Task<ApiResult<long>> CreateIntegration([FromBody] SaveIntegrationRequest request)
        => ApiResult<long>.Ok(await _integrationService.CreateAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 更新集成（ExtensionsController.UpdateIntegration）
    /// </summary>
    [HttpPut("integrations/{id:long}")]
    [Permission(PermissionCodes.Extension.IntegrationManage)]
    [OperationLog("集成配置", "编辑配置")]
    public async Task<ApiResult<object?>> UpdateIntegration(long id, [FromBody] SaveIntegrationRequest request)
    {
        await _integrationService.UpdateAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    /// <summary>
    /// 删除集成（ExtensionsController.DeleteIntegration）
    /// </summary>
    [HttpDelete("integrations/{id:long}")]
    [Permission(PermissionCodes.Extension.IntegrationManage)]
    [OperationLog("集成配置", "删除配置")]
    public async Task<ApiResult<object?>> DeleteIntegration(long id)
    {
        await _integrationService.DeleteAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }
}
