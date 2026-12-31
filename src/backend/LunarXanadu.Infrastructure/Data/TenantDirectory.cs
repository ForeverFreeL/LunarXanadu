// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Infrastructure/Data/TenantDirectory.cs
// 主要职责：实现 ITenantDirectory 抽象，集中读取主库 sys_tenant 租户清单、跨共享库与独立库按账号检索用户，
//           并为指定租户创建对应数据库连接的 SqlSugar 客户端。供登录租户解析、账号+密码全局唯一校验
//           以及超级管理员跨租户维护账号使用，避免业务层直接接触连接串与独立库路径解析细节。
// ------------------------------------------------------------
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Infrastructure.Data;

/// <summary>
/// 租户目录实现：以主库为租户元数据来源，结合独立库 DbPath 在各租户数据库中查询账号。
/// 所有客户端均通过 SqlSugarSetup.CreateClientForTenant 按目标租户创建，调用完成后立即释放；
/// 查询用户时使用 ClearFilter 取消全局租户过滤，以便一次获取同一账号在各租户下的全部候选记录。
/// </summary>
public class TenantDirectory : ITenantDirectory
{
    /// <summary>平台默认租户固定主键：主库中 tenant_id=1 的数据均为默认平台租户。</summary>
    private const long DefaultTenantId = 1;

    /// <summary>应用配置，读取数据库类型、默认连接串与 TenantDatabase:RootPath 等租户库配置。</summary>
    private readonly IConfiguration _configuration;

    /// <summary>Web 托管环境，提供内容根目录并判断是否开发环境以决定 SqlSugar 调试日志。</summary>
    private readonly IWebHostEnvironment _environment;

    /// <summary>日志工厂，透传给 SqlSugarSetup 创建 SqlSugar 日志器。</summary>
    private readonly ILoggerFactory _loggerFactory;

    /// <summary>目录自身日志器，记录读取某个独立库失败时跳过该租户的告警，避免单个坏库影响全部登录与校验。</summary>
    private readonly ILogger<TenantDirectory> _logger;

    /// <summary>
    /// 注入配置、托管环境与日志工厂；构造阶段不访问数据库，也不缓存租户清单，
    /// 保证租户新增、停用或切换独立库后下次查询立即可见。
    /// </summary>
    public TenantDirectory(
        IConfiguration configuration,
        IWebHostEnvironment environment,
        ILoggerFactory loggerFactory,
        ILogger<TenantDirectory> logger)
    {
        _configuration = configuration;
        _environment = environment;
        _loggerFactory = loggerFactory;
        _logger = logger;
    }

    /// <summary>
    /// 读取平台默认租户与主库 sys_tenant 中全部未删除租户（包含停用与已过期租户），按主键升序返回。
    /// 即使历史库中缺少 id=1 的默认租户记录，也会在结果最前面补入内存中的默认租户描述，避免租户 1 数据无法登录。
    /// </summary>
    public async Task<List<TenantDescriptor>> GetAllTenantsAsync()
    {
        using var main = CreateClient(DefaultTenantId);
        var rows = await main.Queryable<SysTenant>()
            .Where(x => !x.IsDeleted)
            .OrderBy(x => x.Id)
            .ToListAsync();

        var result = rows.Select(ToDescriptor).ToList();
        if (result.All(x => x.Id != DefaultTenantId))
        {
            result.Insert(0, DefaultTenantDescriptor());
        }
        return result;
    }

    /// <summary>
    /// 按租户主键查询单个未删除租户信息：租户 1 即使主库缺少记录也返回内置默认租户描述；
    /// 其他租户不存在或已软删除时返回 null，供登录/创建账号校验目标租户是否可用。
    /// </summary>
    public async Task<TenantDescriptor?> GetTenantAsync(long tenantId)
    {
        if (tenantId <= 0) return null;
        using var main = CreateClient(DefaultTenantId);
        var row = await main.Queryable<SysTenant>()
            .Where(x => x.Id == tenantId && !x.IsDeleted)
            .FirstAsync();
        if (row is not null) return ToDescriptor(row);
        return tenantId == DefaultTenantId ? DefaultTenantDescriptor() : null;
    }

    /// <summary>
    /// 跨全部租户按登录账号检索未删除用户，返回候选列表：
    /// 1）先在主库使用 ClearFilter 取消租户过滤，查出共享库中所有同名账号，并按候选用户 TenantId 匹配未删除租户
    ///    （tenant_id=1 视为平台默认租户）；若对应租户已配置独立库则忽略主库中的残留行，以独立库查询结果为准；
    /// 2）再逐个打开已配置独立库的租户数据库，按 TenantId 与账号精确查询该租户自己的账号；
    ///    单个独立库文件缺失或打开失败时记录告警并跳过，不阻断其他租户的登录与唯一性校验。
    /// 结果按租户编号与用户编号去重后返回，调用方负责按租户启停、到期与密码匹配筛选。
    /// </summary>
    public async Task<List<TenantAccountCandidate>> FindAccountsAsync(string account)
    {
        var tenants = await GetAllTenantsAsync();
        var tenantMap = tenants.ToDictionary(x => x.Id);
        var candidates = new Dictionary<(long TenantId, long UserId), TenantAccountCandidate>();

        // 主库：覆盖平台默认租户（1）与未配置独立库的共享库租户；ClearFilter 取消 SqlSugar 全局 tenant_id 条件。
        using (var main = CreateClient(DefaultTenantId))
        {
            var mainUsers = await main.Queryable<SysUser>()
                .ClearFilter()
                .Where(x => x.Account == account && !x.IsDeleted)
                .ToListAsync();
            foreach (var user in mainUsers)
            {
                var tenantId = user.TenantId <= 0 ? DefaultTenantId : user.TenantId;
                if (!tenantMap.TryGetValue(tenantId, out var tenant)) continue;
                // 独立库租户的账号只存在于其独立数据库文件中，主库残留行不参与候选，避免泄露出错数据。
                if (tenant.IndependentDatabase) continue;
                candidates[(tenantId, user.Id)] = new TenantAccountCandidate(tenant, user);
            }
        }

        // 独立库：逐个打开租户数据库按账号与租户编号查询，坏库只跳过当前租户并记录告警。
        foreach (var tenant in tenants.Where(x => x.IndependentDatabase))
        {
            try
            {
                using var db = CreateClient(tenant.Id);
                var users = await db.Queryable<SysUser>()
                    .ClearFilter()
                    .Where(x => x.Account == account && x.TenantId == tenant.Id && !x.IsDeleted)
                    .ToListAsync();
                foreach (var user in users)
                {
                    candidates[(tenant.Id, user.Id)] = new TenantAccountCandidate(tenant, user);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "检索独立库租户 {TenantId} 账号失败，已跳过该租户", tenant.Id);
            }
        }

        return candidates.Values.ToList();
    }

    /// <summary>
    /// 为指定租户创建对应数据库连接的 SqlSugar 客户端（默认租户/共享租户连接主库，独立库租户连接各自文件）。
    /// 返回的客户端由调用方释放；查询过滤与写入归属仍由当前 TenantContext 决定，跨租户调用时需配合 TenantContext.BeginScope。
    /// </summary>
    public Task<ISqlSugarClient> CreateClientAsync(long tenantId) => Task.FromResult<ISqlSugarClient>(CreateClient(tenantId));

    /// <summary>
    /// 使用 SqlSugarSetup 按租户解析连接串并创建 SqlSugarClient，统一复用连接串校验与 AOP 配置。
    /// </summary>
    private SqlSugarClient CreateClient(long tenantId)
        => SqlSugarSetup.CreateClientForTenant(_configuration, _environment, _loggerFactory, tenantId);

    /// <summary>将主库 SysTenant 实体映射为租户描述，独立库标记按 DbPath 或加密连接串非空判断。</summary>
    private static TenantDescriptor ToDescriptor(SysTenant tenant)
        => new(tenant.Id, tenant.Name, tenant.Code, !string.IsNullOrWhiteSpace(tenant.DbPath) || !string.IsNullOrWhiteSpace(tenant.DbConnection), tenant.Status, tenant.ExpireTime);

    /// <summary>构造平台默认租户描述（id=1），用于主库缺少默认租户记录时的兜底展示与解析。</summary>
    private static TenantDescriptor DefaultTenantDescriptor()
        => new(DefaultTenantId, "平台默认租户", "default", false, 1, null);
}
