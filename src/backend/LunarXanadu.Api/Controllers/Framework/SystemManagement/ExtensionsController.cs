// 扩展能力管理控制器：统一管理多租户（含租户独立 SQLite 数据库初始化与切换）、租户套餐、插件启停以及存储/MQ/Elasticsearch 等集成配置。
// 独立库初始化会基于主库默认连接串派生租户专属 .db 文件，执行完整迁移与各版本幂等种子后再把相对路径写回租户记录。
using System.Data.Common;
using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SqlSugar;
using StackExchange.Redis;
using LunarXanadu.Api.Filters;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Infrastructure.Cache;
using LunarXanadu.Infrastructure.Data;

namespace LunarXanadu.Api.Controllers.Framework.SystemManagement;

/// <summary>
/// 扩展能力控制器，挂载在 <c>api/system/extensions</c> 路由下，是系统管理模块中负责平台可扩展能力的综合入口。
/// 覆盖四类业务：1）多租户的增删改查、租户独立数据库的在线初始化与停用；2）租户套餐的查询与维护（套餐绑定菜单集合，被租户引用时不可删除）；
/// 3）内置插件的同步列表与启停切换（同步更新运行时插件状态）；4）集成配置（storage、mq、elasticsearch 分类）的维护，
/// 同一分类下激活配置互斥。所有写操作均记录当前操作人并写入对应操作日志。
/// </summary>
[ApiController]
[Route("api/system/extensions")]
[Authorize]
public class ExtensionsController : ControllerBase
{
    // 租户服务：负责租户分页与详情、租户及套餐的增删改（含编码唯一校验与权限缓存失效），以及写回租户独立数据库相对路径。
    private readonly TenantService _tenantService;
    // 插件服务：负责同步内置插件及其初始版本记录、返回插件列表，并在启停切换时通知插件运行时更新内存状态。
    private readonly PluginService _pluginService;
    // 集成配置服务：校验配置分类与 JSON 合法性，维护同分类仅一个启用配置的互斥关系，并提供按分类读取激活配置的能力。
    private readonly IntegrationConfigService _integrationService;
    // 当前登录用户访问器：为租户、套餐、插件与集成配置的变更提供操作人账号，用于审计字段和独立库归属记录。
    private readonly ICurrentUser _currentUser;
    // 应用配置：读取主库数据库类型 Database:DbType、默认连接串 ConnectionStrings:Default 以及租户库根目录 TenantDatabase:RootPath。
    private readonly IConfiguration _configuration;
    // Web 托管环境：提供内容根目录，用于在未配置租户库根目录时解析默认的 .db 文件存放位置。
    private readonly IWebHostEnvironment _environment;
    // 密码哈希器：初始化租户独立数据库时传给种子流程，为默认管理员等初始账号生成安全密码哈希。
    private readonly IPasswordHasher _passwordHasher;
    // 日志工厂：为独立租户数据库初始化创建具名日志器，输出迁移与种子执行过程以便排查建库问题。
    private readonly ILoggerFactory _loggerFactory;

    /// <summary>
    /// 注入扩展能力控制器所需依赖：<paramref name="tenantService"/> 承载租户与套餐业务，<paramref name="pluginService"/> 承载插件同步与启停，
    /// <paramref name="integrationService"/> 承载集成配置维护；<paramref name="currentUser"/> 提供操作人账号，
    /// <paramref name="configuration"/> 与 <paramref name="environment"/> 共同决定租户独立数据库的连接串与存储路径，
    /// <paramref name="passwordHasher"/> 用于初始账号密码种子，<paramref name="loggerFactory"/> 用于创建建库日志器。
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
    /// 分页查询租户：<paramref name="query"/> 支持按状态筛选，并以关键字模糊匹配租户名称、编码或备注；
    /// 返回结果中附带套餐名称、是否已启用独立数据库及独立库相对路径等扩展信息。
    /// </summary>
    [HttpGet("tenants")]
    [Permission(PermissionCodes.Extension.TenantList)]
    public async Task<ApiResult<PageResult<TenantDto>>> GetTenants([FromQuery] TenantQuery query)
        => ApiResult<PageResult<TenantDto>>.Ok(await _tenantService.GetPageAsync(query));

    /// <summary>
    /// 新建租户：<paramref name="request"/> 指定租户名称与唯一编码、可选关联套餐、启用状态、到期时间及备注。
    /// 创建前校验未删除租户中编码唯一，成功后失效权限缓存并返回新租户编号；新租户默认使用共享库，独立库需另行初始化。
    /// 该操作需要租户管理权限并记录“多租户/新增租户”操作日志。
    /// </summary>
    [HttpPost("tenants")]
    [Permission(PermissionCodes.Extension.TenantManage)]
    [OperationLog("多租户", "新增租户")]
    public async Task<ApiResult<long>> CreateTenant([FromBody] SaveTenantRequest request)
        => ApiResult<long>.Ok(await _tenantService.CreateTenantAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 编辑租户：根据 <paramref name="id"/> 定位存在的租户，并用 <paramref name="request"/> 更新名称、唯一编码、套餐、状态、到期时间与备注，
    /// 编码查重时排除自身；保存后失效权限缓存以让租户相关授权即时生效。
    /// 该操作需要租户管理权限并记录“多租户/编辑租户”操作日志。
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
    /// 软删除租户：根据 <paramref name="id"/> 将租户标记为已删除并记录操作人，同时失效权限缓存；不会删除该租户已有的独立数据库文件。
    /// 该操作需要租户管理权限并记录“多租户/删除租户”操作日志。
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
    /// 为指定租户在线初始化独立 SQLite 数据库：根据路径参数 <paramref name="id"/> 确认租户存在，校验当前主库配置为 SQLite 且存在默认连接串，
    /// 以租户编码过滤后的安全字符生成 <c>Data/tenants/tenant_{id}_{code}.db</c> 相对路径（根目录取 TenantDatabase:RootPath，否则取应用内容根目录，并防目录穿越），
    /// 派生独立连接串后执行完整数据库迁移、基础种子及各版本幂等菜单权限种子。建库成功后把相对路径写入租户 DbPath，
    /// 返回租户编号、路径、初始化标记与提示，此后该租户登录将读写独立库。该操作需要租户管理权限并记录操作日志。
    /// </summary>
    /// <summary>
    /// 测试租户数据库连接：按前端提交的数据库类型与连接参数构造连接并执行 SELECT 1；
    /// 支持 SQLite/MySql/PostgreSQL/SqlServer，连接失败以 success=false 返回详细原因，不落库也不修改租户配置。
    /// </summary>
    [HttpPost("tenants/{id:long}/database/test")]
    [Permission(PermissionCodes.Extension.TenantManage)]
    public async Task<ApiResult<TenantDatabaseTestResultDto>> TestTenantDatabase(long id, [FromBody] SaveTenantDatabaseRequest request)
    {
        _ = await _tenantService.GetAsync(id);
        var typeName = TenantDatabaseConfigHelper.Canonicalize(request.DatabaseType);
        var stopwatch = Stopwatch.StartNew();
        if (typeName == "Sqlite")
        {
            return ApiResult<TenantDatabaseTestResultDto>.Ok(new TenantDatabaseTestResultDto
            {
                Success = true,
                DatabaseType = typeName,
                Message = "SQLite 为本地文件数据库，无需远程连接，可直接保存并初始化基础表",
                ElapsedMs = stopwatch.ElapsedMilliseconds
            });
        }

        try
        {
            var connectionString = TenantDatabaseConfigHelper.BuildConnectionString(request, typeName);
            var dbType = TenantDatabaseConfigHelper.ParseDbType(typeName);
            using var client = SqlSugarSetup.CreateClient(connectionString, dbType, false, _loggerFactory.CreateLogger("TenantDatabaseTest"));
            await client.Ado.GetScalarAsync("SELECT 1");
            return ApiResult<TenantDatabaseTestResultDto>.Ok(new TenantDatabaseTestResultDto
            {
                Success = true,
                DatabaseType = typeName,
                Message = "连接成功",
                ElapsedMs = stopwatch.ElapsedMilliseconds
            });
        }
        catch (BusinessException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return ApiResult<TenantDatabaseTestResultDto>.Ok(new TenantDatabaseTestResultDto
            {
                Success = false,
                DatabaseType = typeName,
                Message = $"连接失败：{ex.Message}",
                ElapsedMs = stopwatch.ElapsedMilliseconds
            });
        }
    }

    [HttpPost("tenants/{id:long}/database/init")]
    [Permission(PermissionCodes.Extension.TenantManage)]
    [OperationLog("多租户", "初始化租户独立数据库")]
    public async Task<ApiResult<TenantDatabaseInitDto>> InitTenantDatabase(
        long id,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] SaveTenantDatabaseRequest? request = null)
    {
        var tenant = await _tenantService.GetAsync(id);
        // 兼容旧客户端不传请求体：默认走 SQLite 自动路径；新前端可显式提交数据库类型与连接参数。
        var typeName = request is null || string.IsNullOrWhiteSpace(request.DatabaseType)
            ? "Sqlite"
            : TenantDatabaseConfigHelper.Canonicalize(request.DatabaseType);
        var dbType = TenantDatabaseConfigHelper.ParseDbType(typeName);
        string? relativePath = null;
        string? encryptedConnection = null;
        string connectionString;

        if (typeName == "Sqlite")
        {
            var location = TenantDatabaseConfigHelper.BuildSqliteLocation(
                id,
                tenant.Code,
                _environment.ContentRootPath,
                _configuration["TenantDatabase:RootPath"]);
            relativePath = location.RelativePath;
            var directory = Path.GetDirectoryName(location.FullPath);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            connectionString = location.ConnectionString;
        }
        else
        {
            connectionString = TenantDatabaseConfigHelper.BuildConnectionString(request!, typeName);
            encryptedConnection = TenantSecretProtector.Protect(_configuration, connectionString);
        }

        var logger = _loggerFactory.CreateLogger("TenantDatabase");
        try
        {
            await DbInitializer.InitializeIndependentTenantDatabaseAsync(
                id, connectionString, dbType, _environment, _passwordHasher, logger);
        }
        catch (BusinessException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new BusinessException($"初始化租户数据库失败：{ex.Message}");
        }

        await _tenantService.SetIndependentDatabaseConfigAsync(id, relativePath, _currentUser.Account, typeName, encryptedConnection);
        var initialAdminPassword = DbInitializer.BuildInitialTenantAdminPassword(id);
        return ApiResult<TenantDatabaseInitDto>.Ok(new TenantDatabaseInitDto
        {
            TenantId = id,
            DatabasePath = relativePath ?? string.Empty,
            DatabaseType = typeName,
            Initialized = true,
            Message = typeName == "Sqlite"
                ? "独立 SQLite 数据库已初始化，该租户登录后将读写独立数据库文件"
                : $"独立 {typeName} 数据库已初始化并生成基础表，该租户登录后将连接该数据库",
            InitialAdminAccount = DbInitializer.DefaultAdminAccount,
            InitialAdminPassword = initialAdminPassword
        }, "初始化成功");
    }

    /// <summary>
    /// 停用指定租户的独立数据库配置：根据 <paramref name="id"/> 清空租户的 DbPath 并记录操作人，使该租户后续登录回退到共享库；
    /// 磁盘上已有的独立库数据文件保留不删除，便于后续重新启用。该操作需要租户管理权限并记录“多租户/关闭租户独立数据库”操作日志。
    /// </summary>
    [HttpDelete("tenants/{id:long}/database")]
    [Permission(PermissionCodes.Extension.TenantManage)]
    [OperationLog("多租户", "关闭租户独立数据库")]
    public async Task<ApiResult<object?>> DisableTenantDatabase(long id)
    {
        await _tenantService.SetIndependentDatabaseAsync(id, null, _currentUser.Account);
        return ApiResult.Ok(null, "已关闭独立数据库配置（原有数据保持不变）");
    }

    /// <summary>
    /// 测试租户级 Redis 缓存配置：shared 模式直接返回共享缓存提示；dedicated 模式按给定连接串连接并执行 Ping，
    /// 返回连通性与耗时，不保存任何配置。
    /// </summary>
    [HttpPost("tenants/{id:long}/redis/test")]
    [Permission(PermissionCodes.Extension.TenantManage)]
    public async Task<ApiResult<TenantRedisTestResultDto>> TestTenantRedis(long id, [FromBody] SaveTenantRedisRequest request)
    {
        _ = await _tenantService.GetAsync(id);
        var mode = NormalizeRedisMode(request.RedisMode);
        var stopwatch = Stopwatch.StartNew();
        if (mode == "shared")
        {
            return ApiResult<TenantRedisTestResultDto>.Ok(new TenantRedisTestResultDto
            {
                Success = true,
                RedisMode = mode,
                Message = "使用平台共享缓存（自动按租户键前缀隔离）",
                ElapsedMs = stopwatch.ElapsedMilliseconds
            });
        }

        var connectionString = request.RedisConfiguration?.Trim();
        if (string.IsNullOrWhiteSpace(connectionString)) throw new BusinessException("独立 Redis 连接串不能为空");
        try
        {
            var options = ConfigurationOptions.Parse(connectionString);
            options.AbortOnConnectFail = false;
            options.ConnectTimeout = Math.Min(options.ConnectTimeout <= 0 ? 3000 : options.ConnectTimeout, 5000);
            using var multiplexer = ConnectionMultiplexer.Connect(options);
            await multiplexer.GetDatabase().PingAsync();
            return ApiResult<TenantRedisTestResultDto>.Ok(new TenantRedisTestResultDto
            {
                Success = true,
                RedisMode = mode,
                Message = "Redis 连接成功",
                ElapsedMs = stopwatch.ElapsedMilliseconds
            });
        }
        catch (Exception ex)
        {
            return ApiResult<TenantRedisTestResultDto>.Ok(new TenantRedisTestResultDto
            {
                Success = false,
                RedisMode = mode,
                Message = $"连接失败：{ex.Message}",
                ElapsedMs = stopwatch.ElapsedMilliseconds
            });
        }
    }

    /// <summary>
    /// 保存租户级 Redis 缓存配置：shared 清空独立连接串，dedicated 校验并加密保存连接串；
    /// 保存后主动失效该租户的 Redis 配置缓存，使其立即生效。
    /// </summary>
    [HttpPut("tenants/{id:long}/redis")]
    [Permission(PermissionCodes.Extension.TenantManage)]
    [OperationLog("多租户", "配置租户缓存")]
    public async Task<ApiResult<object?>> SaveTenantRedis(long id, [FromBody] SaveTenantRedisRequest request)
    {
        _ = await _tenantService.GetAsync(id);
        var mode = NormalizeRedisMode(request.RedisMode);
        string? encrypted = null;
        if (mode == "dedicated")
        {
            var connectionString = request.RedisConfiguration?.Trim();
            if (string.IsNullOrWhiteSpace(connectionString)) throw new BusinessException("独立 Redis 连接串不能为空");
            try { _ = ConfigurationOptions.Parse(connectionString); }
            catch (Exception) { throw new BusinessException("Redis 连接串格式不正确"); }
            encrypted = TenantSecretProtector.Protect(_configuration, connectionString);
        }
        await _tenantService.SetTenantRedisConfigAsync(id, mode, encrypted, _currentUser.Account);
        TenantAwareCacheService.InvalidateTenant(id);
        return ApiResult.Ok(null, mode == "dedicated" ? "已保存独立 Redis 配置并立即生效" : "已切换为平台共享缓存");
    }

    /// <summary>
    /// 规范化租户缓存模式文本：仅接受 shared/dedicated（忽略大小写），其他值抛业务异常。
    /// </summary>
    private static string NormalizeRedisMode(string? mode)
    {
        var value = (mode ?? string.Empty).Trim().ToLowerInvariant();
        if (value is "shared" or "dedicated") return value;
        throw new BusinessException("缓存模式仅支持 shared 或 dedicated");
    }

    /// <summary>
    /// 查询全部未删除的租户套餐：按编号正序返回套餐名称、编码、描述、可访问菜单编号列表与启用状态，供租户绑定套餐时选择。
    /// </summary>
    [HttpGet("packages")]
    [Permission(PermissionCodes.Extension.TenantList)]
    public async Task<ApiResult<List<TenantPackageDto>>> GetPackages()
        => ApiResult<List<TenantPackageDto>>.Ok(await _tenantService.GetPackagesAsync());

    /// <summary>
    /// 新建租户套餐：<paramref name="request"/> 指定套餐名称、唯一编码、描述、菜单编号集合与状态。
    /// 菜单编号会去重并以逗号拼接存储，创建前校验编码唯一，成功后失效权限缓存并返回套餐编号。
    /// 该操作需要租户管理权限并记录“多租户/新增套餐”操作日志。
    /// </summary>
    [HttpPost("packages")]
    [Permission(PermissionCodes.Extension.TenantManage)]
    [OperationLog("多租户", "新增套餐")]
    public async Task<ApiResult<long>> CreatePackage([FromBody] SaveTenantPackageRequest request)
        => ApiResult<long>.Ok(await _tenantService.CreatePackageAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 编辑租户套餐：根据 <paramref name="id"/> 定位存在的套餐，用 <paramref name="request"/> 更新名称、唯一编码、描述、菜单集合与状态，
    /// 保存后失效权限缓存，使绑定该套餐的租户菜单权限按新配置重新计算。
    /// 该操作需要租户管理权限并记录“多租户/编辑套餐”操作日志。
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
    /// 软删除租户套餐：根据 <paramref name="id"/> 删除套餐，但若仍有未删除租户引用该套餐则拒绝删除并提示业务异常；
    /// 删除成功后失效权限缓存。该操作需要租户管理权限并记录“多租户/删除套餐”操作日志。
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
    /// 查询系统内置插件列表：查询前会先同步内置插件定义及其初始版本记录（实时通信、定时任务、邮件服务、IP 归属地、备份、微信、支付宝、MQTT、
    /// 打印模板、K3Cloud、ReZero、数据大屏），返回各插件的编码、名称、版本、描述与当前启停状态。
    /// </summary>
    [HttpGet("plugins")]
    [Permission(PermissionCodes.Extension.PluginList)]
    public async Task<ApiResult<PageResult<PluginDto>>> GetPlugins([FromQuery] PluginQuery query)
        => ApiResult<PageResult<PluginDto>>.Ok(await _pluginService.GetPageAsync(query));

    /// <summary>
    /// 切换插件启用状态：根据路径参数 <paramref name="id"/> 定位插件，并将 <paramref name="request"/> 指定的 Enabled 状态持久化，
    /// 同时调用插件运行时服务同步更新内存中的启停状态，使依赖该插件的功能即时生效或下线。
    /// 该操作需要插件更新权限并记录“插件管理/切换插件状态”操作日志。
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
    /// 分页查询集成配置：<paramref name="query"/> 支持按状态筛选、按分类（storage 存储、mq 消息队列、elasticsearch 检索）精确筛选，
    /// 并以关键字模糊匹配配置名称、提供方或备注，返回配置内容 JSON、状态与创建信息。
    /// </summary>
    [HttpGet("integrations")]
    [Permission(PermissionCodes.Extension.IntegrationList)]
    public async Task<ApiResult<PageResult<IntegrationDto>>> GetIntegrations([FromQuery] IntegrationQuery query)
        => ApiResult<PageResult<IntegrationDto>>.Ok(await _integrationService.GetPageAsync(query));

    /// <summary>
    /// 新增集成配置：<paramref name="request"/> 指定名称、分类（仅支持 storage、mq、elasticsearch）、提供方、JSON 格式配置内容、状态与备注。
    /// 服务会校验分类合法性及 ConfigJson 可解析；若新配置状态为启用，会先将同分类下其他启用配置自动置为停用，保证分类内激活唯一。
    /// 成功后返回新配置编号，需要集成管理权限并记录“集成配置/新增配置”操作日志。
    /// </summary>
    [HttpPost("integrations")]
    [Permission(PermissionCodes.Extension.IntegrationManage)]
    [OperationLog("集成配置", "新增配置")]
    public async Task<ApiResult<long>> CreateIntegration([FromBody] SaveIntegrationRequest request)
        => ApiResult<long>.Ok(await _integrationService.CreateAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 编辑集成配置：根据 <paramref name="id"/> 定位存在的配置，用 <paramref name="request"/> 更新名称、分类、提供方、配置 JSON、状态与备注；
    /// 保存前同样校验分类与 JSON 合法性，并在状态为启用时将该分类下除自身外的其他启用配置置为停用。
    /// 该操作需要集成管理权限并记录“集成配置/编辑配置”操作日志。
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
    /// 软删除集成配置：根据 <paramref name="id"/> 将配置标记为已删除并记录操作人，删除后对应适配器将不再解析到该配置。
    /// 该操作需要集成管理权限并记录“集成配置/删除配置”操作日志。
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
