// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Modules/Platform/ExtensionServices.cs
// 主要职责：平台扩展能力应用服务集合。包含 TenantService（多租户与租户套餐管理、独立库路径维护）、
//           PluginService（内置插件目录同步与启停切换并联动运行时状态）、
//           IntegrationConfigService（storage/mq/elasticsearch 集成配置的校验、分类内激活互斥与查询）。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Modules.Platform;

/// <summary>
/// 多租户与租户套餐管理服务：负责租户的分页/详情/创建/更新/软删除、租户编码唯一性校验、
/// 独立数据库路径（DbPath）的设置与清空，以及租户套餐的列表、创建、更新、删除和菜单编号集合的
/// 序列化/反序列化。租户或套餐变更后会失效权限服务缓存，使租户状态与套餐菜单授权即时生效；
/// 套餐仍被未删除租户引用时禁止删除。软删除租户不会删除其独立数据库文件。
/// </summary>
public class TenantService
{
    /// <summary>SqlSugar 数据库客户端：读写租户表 SysTenant、租户套餐表 SysTenantPackage。</summary>
    private readonly ISqlSugarClient _db;
    /// <summary>权限服务：租户/套餐变更后调用 InvalidateAllAsync 清理全量权限缓存，保证新的租户状态与套餐菜单即时生效。</summary>
    private readonly PermissionService _permissionService;
    /// <summary>
    /// 注入数据库客户端与权限服务，供租户及套餐的持久化与权限缓存失效使用。
    /// </summary>
    public TenantService(ISqlSugarClient db, PermissionService permissionService)
    {
        _db = db;
        _permissionService = permissionService;
    }

    /// <summary>
    /// 分页查询未删除租户，按主键倒序返回租户 DTO 列表：支持按启用状态筛选，
    /// 关键字模糊匹配租户名称、编码或备注；结果会批量补全关联套餐名称，
    /// 并以 DbPath 是否非空计算 IndependentDatabase 标记与数据库路径。
    /// 分页使用查询对象归一化后的页码和页大小。
    /// </summary>
    public async Task<PageResult<TenantDto>> GetPageAsync(TenantQuery q)
    {
        var keyword = q.Keyword?.Trim();
        RefAsync<int> total = 0;
        var list = await _db.Queryable<SysTenant>().Where(x => !x.IsDeleted)
            .WhereIF(q.Status.HasValue, x => x.Status == q.Status!.Value)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x => x.Name.Contains(keyword!) || x.Code.Contains(keyword!) || (x.Remark != null && x.Remark.Contains(keyword!)))
            .OrderBy(x => x.Id, OrderByType.Desc).ToPageListAsync(q.NormalizedPageIndex, q.NormalizedPageSize, total);
        // 先收集当前页涉及的套餐 Id 再一次性查询，避免逐行访问数据库造成 N+1 查询。
        var pkgIds = list.Where(x => x.PackageId.HasValue).Select(x => x.PackageId!.Value).Distinct().ToList();
        var pkgs = pkgIds.Count == 0 ? [] : await _db.Queryable<SysTenantPackage>().Where(x => pkgIds.Contains(x.Id)).ToListAsync();
        return new PageResult<TenantDto>
        {
            Items = list.Select(x => new TenantDto
            {
                Id = x.Id, Name = x.Name, Code = x.Code, PackageId = x.PackageId,
                PackageName = pkgs.FirstOrDefault(p => p.Id == x.PackageId)?.Name,
                Status = x.Status, ExpireTime = x.ExpireTime, Remark = x.Remark,
                // SQLite 以 DbPath 判定，MySQL/PostgreSQL/SQLServer 以加密连接串判定；类型供前端展示。
                IndependentDatabase = !string.IsNullOrWhiteSpace(x.DbPath) || !string.IsNullOrWhiteSpace(x.DbConnection),
                DatabaseType = string.IsNullOrWhiteSpace(x.DbType) ? (string.IsNullOrWhiteSpace(x.DbPath) ? null : "Sqlite") : x.DbType,
                DatabasePath = x.DbPath,
                RedisMode = string.IsNullOrWhiteSpace(x.RedisMode) ? "shared" : x.RedisMode,
                DedicatedRedis = string.Equals(x.RedisMode, "dedicated", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(x.RedisConnection),
                CreateBy = x.CreateBy, CreateTime = x.CreateTime
            }).ToList(),
            Total = total, PageIndex = q.NormalizedPageIndex, PageSize = q.NormalizedPageSize
        };
    }

    /// <summary>
    /// 创建租户：去除名称/编码/备注两端空白，先校验未删除租户中编码唯一，再写入 SysTenant 并返回新主键。
    /// 新建租户初始 DbPath 为空，即默认使用共享库，独立库需另行初始化；创建成功后失效全量权限缓存。
    /// 编码重复时抛出业务异常。
    /// </summary>
    public async Task<long> CreateTenantAsync(SaveTenantRequest r, string account)
    {
        var code = r.Code.Trim();
        if (await _db.Queryable<SysTenant>().AnyAsync(x => !x.IsDeleted && x.Code == code)) throw new BusinessException("租户编码已存在");
        var id = await _db.Insertable(new SysTenant { Name = r.Name.Trim(), Code = code, PackageId = r.PackageId, Status = r.Status, ExpireTime = r.ExpireTime, Remark = r.Remark?.Trim(), CreateBy = account, CreateTime = DateTime.Now }).ExecuteReturnBigIdentityAsync();
        // 租户集合变化会影响权限/租户缓存，统一失效全部权限缓存以立即生效。
        await _permissionService.InvalidateAllAsync();
        return id;
    }

    /// <summary>
    /// 更新租户：按主键查找未删除租户（不存在抛 404），在排除自身的前提下校验租户编码全局唯一，
    /// 更新名称、编码、关联套餐、状态、到期时间、备注及修改人/修改时间，成功后失效全量权限缓存。
    /// 不修改 DbPath，独立数据库配置由 SetIndependentDatabaseAsync 单独维护。
    /// </summary>
    public async Task UpdateTenantAsync(long id, SaveTenantRequest r, string account)
    {
        var e = await _db.Queryable<SysTenant>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync() ?? throw new BusinessException("租户不存在", 404);
        var code = r.Code.Trim();
        if (await _db.Queryable<SysTenant>().AnyAsync(x => !x.IsDeleted && x.Code == code && x.Id != id)) throw new BusinessException("租户编码已存在");
        e.Name = r.Name.Trim(); e.Code = code; e.PackageId = r.PackageId; e.Status = r.Status; e.ExpireTime = r.ExpireTime; e.Remark = r.Remark?.Trim(); e.UpdateBy = account; e.UpdateTime = DateTime.Now;
        await _db.Updateable(e).ExecuteCommandAsync();
        await _permissionService.InvalidateAllAsync();
    }

    /// <summary>
    /// 软删除租户：按主键将未删除租户标记 IsDeleted 并记录操作人/时间，随后失效全量权限缓存。
    /// 仅做逻辑删除，不删除该租户关联的独立数据库文件，便于审计或恢复；若租户不存在则条件更新影响 0 行且不报错。
    /// </summary>
    public async Task DeleteTenantAsync(long id, string account)
    {
        if (!DeleteModeContext.UseSoftDelete)
        {
            await _db.Deleteable<SysTenant>().Where(x => x.Id == id).ExecuteCommandAsync();
            await _permissionService.InvalidateAllAsync();
            return;
        }
        await _db.Updateable<SysTenant>().SetColumns(x => new SysTenant { IsDeleted = true, UpdateBy = account, UpdateTime = DateTime.Now }).Where(x => x.Id == id && !x.IsDeleted).ExecuteCommandAsync();
        await _permissionService.InvalidateAllAsync();
    }

    /// <summary>
    /// 按主键查询单个未删除租户详情：不存在时抛出 404 业务异常；若绑定套餐则额外查询套餐名称，
    /// 返回包含独立数据库标记（DbPath 非空）与路径的完整租户 DTO。供后台编辑回显及独立库初始化前校验使用。
    /// </summary>
    public async Task<TenantDto> GetAsync(long id)
    {
        var x = await _db.Queryable<SysTenant>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync() ?? throw new BusinessException("租户不存在", 404);
        var packageName = x.PackageId.HasValue
            ? (await _db.Queryable<SysTenantPackage>().Where(p => p.Id == x.PackageId.Value).FirstAsync())?.Name
            : null;
        return new TenantDto
        {
            Id = x.Id, Name = x.Name, Code = x.Code, PackageId = x.PackageId, PackageName = packageName,
            Status = x.Status, ExpireTime = x.ExpireTime, Remark = x.Remark,
            IndependentDatabase = !string.IsNullOrWhiteSpace(x.DbPath) || !string.IsNullOrWhiteSpace(x.DbConnection),
            DatabaseType = string.IsNullOrWhiteSpace(x.DbType) ? (string.IsNullOrWhiteSpace(x.DbPath) ? null : "Sqlite") : x.DbType,
            DatabasePath = x.DbPath,
            RedisMode = string.IsNullOrWhiteSpace(x.RedisMode) ? "shared" : x.RedisMode,
            DedicatedRedis = string.Equals(x.RedisMode, "dedicated", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(x.RedisConnection),
            CreateBy = x.CreateBy, CreateTime = x.CreateTime
        };
    }

    /// <summary>
    /// 设置或清空租户独立数据库路径：查找未删除租户（不存在抛 404），把 DbPath 更新为传入的相对路径
    /// （传 null 或空表示关闭独立库、后续登录回退共享库）并写入操作人与更新时间。
    /// 只更新租户表配置，不创建/删除磁盘数据库文件，也不主动清理权限缓存。
    /// </summary>
    public async Task SetIndependentDatabaseAsync(long id, string? databasePath, string account)
    {
        var entity = await _db.Queryable<SysTenant>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync() ?? throw new BusinessException("租户不存在", 404);
        entity.DbPath = databasePath;
        entity.DbType = string.IsNullOrWhiteSpace(databasePath) ? null : "Sqlite";
        entity.DbConnection = null;
        entity.UpdateBy = account;
        entity.UpdateTime = DateTime.Now;
        await _db.Updateable(entity).ExecuteCommandAsync();
    }

    /// <summary>
    /// 保存租户独立数据库完整配置：databasePath 用于 SQLite 相对路径，databaseType 记录数据库类型，
    /// encryptedConnection 保存非 SQLite 的加密连接串；三项同时为空表示关闭独立库并回退共享主库。
    /// </summary>
    /// <param name="id">租户主键。</param>
    /// <param name="databasePath">SQLite 数据库相对路径，非 SQLite 时为 null。</param>
    /// <param name="account">操作人账号。</param>
    /// <param name="databaseType">数据库类型（Sqlite/MySql/PostgreSQL/SqlServer）。</param>
    /// <param name="encryptedConnection">加密后的数据库连接串，SQLite 时为 null。</param>
    public async Task SetIndependentDatabaseConfigAsync(
        long id,
        string? databasePath,
        string account,
        string? databaseType,
        string? encryptedConnection)
    {
        var entity = await _db.Queryable<SysTenant>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync()
            ?? throw new BusinessException("租户不存在", 404);
        entity.DbPath = databasePath;
        entity.DbType = databaseType;
        entity.DbConnection = encryptedConnection;
        entity.UpdateBy = account;
        entity.UpdateTime = DateTime.Now;
        await _db.Updateable(entity).ExecuteCommandAsync();
    }

    /// <summary>
    /// 保存租户级缓存配置：redisMode 为 shared 时清空独立连接串；dedicated 时保存加密后的 Redis 连接串；
    /// 不修改租户其他字段，并记录操作人与更新时间。
    /// </summary>
    /// <param name="id">租户主键。</param>
    /// <param name="redisMode">缓存模式 shared/dedicated。</param>
    /// <param name="encryptedConnection">加密后的 Redis 连接串，shared 时为 null。</param>
    /// <param name="account">操作人账号。</param>
    public async Task SetTenantRedisConfigAsync(long id, string redisMode, string? encryptedConnection, string account)
    {
        var entity = await _db.Queryable<SysTenant>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync()
            ?? throw new BusinessException("租户不存在", 404);
        entity.RedisMode = redisMode;
        entity.RedisConnection = encryptedConnection;
        entity.UpdateBy = account;
        entity.UpdateTime = DateTime.Now;
        await _db.Updateable(entity).ExecuteCommandAsync();
    }

    /// <summary>
    /// 查询全部未删除租户套餐并按主键升序返回 DTO 列表，供租户绑定套餐时选择。
    /// 套餐的 MenuIds 以逗号分隔字符串存储，此处解析为去重后的正整数列表返回。
    /// </summary>
    public async Task<List<TenantPackageDto>> GetPackagesAsync()
        => (await _db.Queryable<SysTenantPackage>().Where(x => !x.IsDeleted).OrderBy(x => x.Id).ToListAsync())
            .Select(x => new TenantPackageDto { Id = x.Id, Name = x.Name, Code = x.Code, Description = x.Description, MenuIds = ParseMenuIds(x.MenuIds), Status = x.Status, CreateTime = x.CreateTime }).ToList();

    /// <summary>
    /// 创建租户套餐：校验未删除套餐中编码唯一，规范化名称/描述并将菜单编号集合去重、过滤非正数后
    /// 序列化为逗号分隔字符串保存，返回新套餐主键。创建成功后失效全量权限缓存，使绑定该套餐的租户菜单权限重新计算。
    /// </summary>
    public async Task<long> CreatePackageAsync(SaveTenantPackageRequest r, string account)
    {
        var code = r.Code.Trim();
        if (await _db.Queryable<SysTenantPackage>().AnyAsync(x => !x.IsDeleted && x.Code == code)) throw new BusinessException("套餐编码已存在");
        var id = await _db.Insertable(new SysTenantPackage { Name = r.Name.Trim(), Code = code, Description = r.Description?.Trim(), MenuIds = SerializeMenuIds(r.MenuIds), Status = r.Status, CreateBy = account, CreateTime = DateTime.Now }).ExecuteReturnBigIdentityAsync();
        await _permissionService.InvalidateAllAsync();
        return id;
    }

    /// <summary>
    /// 更新租户套餐：查找未删除套餐（不存在抛 404），排除自身后校验套餐编码唯一，
    /// 更新名称、编码、描述、菜单编号集合、状态及修改审计字段；随后失效全量权限缓存，
    /// 让使用该套餐的租户立即按新菜单集合计算授权。
    /// </summary>
    public async Task UpdatePackageAsync(long id, SaveTenantPackageRequest r, string account)
    {
        var e = await _db.Queryable<SysTenantPackage>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync() ?? throw new BusinessException("套餐不存在", 404);
        var code = r.Code.Trim();
        if (await _db.Queryable<SysTenantPackage>().AnyAsync(x => !x.IsDeleted && x.Code == code && x.Id != id)) throw new BusinessException("套餐编码已存在");
        e.Name = r.Name.Trim(); e.Code = code; e.Description = r.Description?.Trim(); e.MenuIds = SerializeMenuIds(r.MenuIds); e.Status = r.Status; e.UpdateBy = account; e.UpdateTime = DateTime.Now;
        await _db.Updateable(e).ExecuteCommandAsync();
        await _permissionService.InvalidateAllAsync();
    }

    /// <summary>
    /// 将菜单编号集合序列化为逗号分隔字符串：空集合安全返回空串，并过滤非正数、去重，
    /// 避免无效菜单编号和重复项写入套餐记录。
    /// </summary>
    private static string SerializeMenuIds(IEnumerable<long>? ids)
        => string.Join(',', (ids ?? []).Where(x => x > 0).Distinct());

    /// <summary>
    /// 将套餐中逗号分隔的菜单编号字符串解析为编号列表：空值返回空列表，
    /// 忽略空项、非数字项和非正数，容忍历史脏数据而不抛异常。
    /// </summary>
    private static List<long> ParseMenuIds(string? value)
        => string.IsNullOrWhiteSpace(value) ? [] : value.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => long.TryParse(x, out var id) ? id : 0).Where(x => x > 0).ToList();

    /// <summary>
    /// 软删除租户套餐：先检查是否仍有未删除租户引用该套餐，存在引用则拒绝删除并抛出业务异常；
    /// 否则标记套餐 IsDeleted 并记录操作人/时间，最后失效全量权限缓存。
    /// </summary>
    public async Task DeletePackageAsync(long id, string account)
    {
        if (await _db.Queryable<SysTenant>().AnyAsync(x => !x.IsDeleted && x.PackageId == id)) throw new BusinessException("套餐已被租户使用，无法删除");
        if (!DeleteModeContext.UseSoftDelete)
        {
            await _db.Deleteable<SysTenantPackage>().Where(x => x.Id == id).ExecuteCommandAsync();
            await _permissionService.InvalidateAllAsync();
            return;
        }
        await _db.Updateable<SysTenantPackage>().SetColumns(x => new SysTenantPackage { IsDeleted = true, UpdateBy = account, UpdateTime = DateTime.Now }).Where(x => x.Id == id && !x.IsDeleted).ExecuteCommandAsync();
        await _permissionService.InvalidateAllAsync();
    }
}

/// <summary>
/// 系统插件管理服务：内置插件目录（实时通信、定时任务、邮件、IP 归属地、备份、微信、支付宝、MQTT、
/// 打印模板、金蝶 K3Cloud、ReZero 报表、数据大屏）的幂等同步、列表查询与启停切换。
/// 列表查询前自动把缺失的内置插件定义及其初始版本记录补齐到数据库；启停切换会更新数据库并
/// 同步通知 <see cref="PluginRuntimeService"/> 修改内存/运行时状态，使依赖插件的功能即时生效或下线。
/// </summary>
public class PluginService
{
    /// <summary>
    /// 内置插件清单：编码、名称、版本和说明，作为 SyncAsync 幂等补齐 SysPlugin 与初始 SysPluginVersion 记录的唯一来源。
    /// </summary>
    private static readonly (string Code, string Name, string Version, string Description)[] BuiltIns =
    [
        ("realtime", "实时通信", "3.0.0", "SignalR 通知、在线用户与强制下线"),
        ("jobs", "定时任务", "3.1.0", "Cron 调度与执行日志"),
        ("email", "邮件服务", "3.2.0", "SMTP/Log 邮件发送与模板"),
        ("ip-location", "IP 归属地", "3.3.0", "CIDR 段库与 IP 解析"),
        ("backup", "数据备份", "3.4.0", "SQLite 在线备份与恢复"),
        ("wechat", "微信生态", "4.5.0", "微信登录、公众号签名校验与微信支付"),
        ("alipay", "支付宝支付", "4.5.0", "支付宝 RSA2 预下单与退款"),
        ("mqtt", "MQTT 适配", "4.5.0", "MQTT 3.1.1 发布与订阅适配"),
        ("print", "打印模板", "4.4.0", "打印模板与浏览器打印/PDF"),
        ("k3cloud", "金蝶 K3Cloud", "4.5.0", "金蝶云星空 WebAPI 适配"),
        ("rezero", "ReZero 报表", "4.5.0", "ReZero 报表集成与内置报表示例"),
        ("screen", "数据大屏", "4.5.0", "内置数据大屏与 GoView 嵌入")
    ];
    /// <summary>SqlSugar 数据库客户端：读写插件主表 SysPlugin 与插件版本表 SysPluginVersion。</summary>
    private readonly ISqlSugarClient _db;
    /// <summary>插件运行时服务：启停切换持久化后同步更新运行时内存状态，控制插件相关路由/能力是否可用。</summary>
    private readonly PluginRuntimeService _pluginRuntime;
    /// <summary>
    /// 注入数据库客户端与插件运行时服务，供内置插件同步、列表查询和状态切换使用。
    /// </summary>
    public PluginService(ISqlSugarClient db, PluginRuntimeService pluginRuntime)
    {
        _db = db;
        _pluginRuntime = pluginRuntime;
    }

    /// <summary>
    /// 幂等同步插件元数据：遍历内置插件清单，对数据库中尚不存在的 Code 新增一条默认启用的 SysPlugin 记录
    /// （已存在的不更新名称/版本/启停状态，避免覆盖管理员配置或历史版本）；随后扫描所有未删除插件，
    /// 若某插件没有任何未删除的版本记录，则补写一条 IsCurrent=true、变更日志为“内置插件初始版本”的初始版本。
    /// 该操作无返回值，作为列表查询前的自动补齐步骤使用。
    /// </summary>
    public async Task SyncAsync()
    {
        foreach (var p in BuiltIns)
        {
            // 仅补缺不覆盖：按插件编码判存在，保留用户对已存在插件的启停状态与后续升级信息。
            if (!await _db.Queryable<SysPlugin>().AnyAsync(x => x.Code == p.Code))
            {
                await _db.Insertable(new SysPlugin { Code = p.Code, Name = p.Name, Version = p.Version, Description = p.Description, Enabled = true, CreateBy = "system", CreateTime = DateTime.Now }).ExecuteCommandAsync();
            }
        }

        var plugins = await _db.Queryable<SysPlugin>().Where(x => !x.IsDeleted).ToListAsync();
        foreach (var plugin in plugins)
        {
            // 每个插件至少保留一条当前版本记录，供插件详情/版本历史页面展示；已有任意版本记录则跳过以免产生重复初始版本。
            if (await _db.Queryable<SysPluginVersion>().AnyAsync(x => x.PluginCode == plugin.Code && !x.IsDeleted)) continue;
            await _db.Insertable(new SysPluginVersion
            {
                PluginCode = plugin.Code,
                Version = plugin.Version,
                Changelog = "内置插件初始版本",
                IsCurrent = true,
                CreateBy = "system",
                CreateTime = DateTime.Now
            }).ExecuteCommandAsync();
        }
    }

    /// <summary>
    /// 查询插件列表：先调用 SyncAsync 补齐内置插件与初始版本，再读取全部未删除插件并按主键升序
    /// 映射为包含编码、名称、版本、描述和启停状态的 DTO。当前实现一次性返回全量数据，
    /// 不分页（PageIndex 固定 1、PageSize 为总条数），忽略传入的分页参数。
    /// </summary>
    public async Task<PageResult<PluginDto>> GetPageAsync(PluginQuery q)
    {
        await SyncAsync();
        var list = await _db.Queryable<SysPlugin>().Where(x => !x.IsDeleted).OrderBy(x => x.Id).ToListAsync();
        return new PageResult<PluginDto>
        {
            Items = list.Select(x => new PluginDto { Id = x.Id, Code = x.Code, Name = x.Name, Version = x.Version, Description = x.Description, Enabled = x.Enabled }).ToList(),
            Total = list.Count, PageIndex = 1, PageSize = list.Count
        };
    }

    /// <summary>
    /// 切换指定插件的启用状态：按主键查找未删除插件（不存在抛 404），更新 Enabled 字段及修改人/时间并落库，
    /// 随后调用 <see cref="PluginRuntimeService.SetEnabled"/> 同步运行时状态，使插件启停对依赖功能即时生效。
    /// </summary>
    public async Task ToggleAsync(long id, bool enabled, string account)
    {
        var e = await _db.Queryable<SysPlugin>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync() ?? throw new BusinessException("插件不存在", 404);
        e.Enabled = enabled; e.UpdateBy = account; e.UpdateTime = DateTime.Now;
        await _db.Updateable(e).ExecuteCommandAsync();
        _pluginRuntime.SetEnabled(e, enabled);
    }
}

/// <summary>
/// 集成配置管理服务：维护 storage（文件存储）、mq（RabbitMQ 消息队列）、elasticsearch（全文检索）
/// 三类外部集成的配置记录，提供分页查询、按分类读取激活配置以及创建/更新/软删除能力。
/// 配置内容以 JSON 文本保存；写入前校验分类白名单与 JSON 合法性；同一分类下状态为启用的配置互斥，
/// 启用新配置时会自动停用同分类其他启用项，供各集成适配器按分类动态解析当前生效参数。
/// </summary>
public class IntegrationConfigService
{
    /// <summary>允许的集成配置分类白名单（忽略大小写）：storage、mq、elasticsearch。</summary>
    private static readonly HashSet<string> Categories = new(StringComparer.OrdinalIgnoreCase) { "storage", "mq", "elasticsearch" };
    /// <summary>SqlSugar 数据库客户端：读写集成配置表 SysIntegrationConfig。</summary>
    private readonly ISqlSugarClient _db;
    /// <summary>
    /// 注入数据库客户端，供集成配置的分页、激活查询、创建、更新和软删除使用。
    /// </summary>
    public IntegrationConfigService(ISqlSugarClient db) => _db = db;

    /// <summary>
    /// 分页查询未删除的集成配置，按主键倒序返回 DTO：支持按状态（0 停用、1 启用）筛选，
    /// 按分类精确匹配（去首尾空白、数据库内为小写存储），关键字模糊匹配名称、提供方或备注。
    /// 返回内容包含 ConfigJson 原文与创建审计信息，分页使用查询对象归一化后的页码和页大小。
    /// </summary>
    public async Task<PageResult<IntegrationDto>> GetPageAsync(IntegrationQuery q)
    {
        var keyword = q.Keyword?.Trim();
        var category = q.Category?.Trim();
        RefAsync<int> total = 0;
        var list = await _db.Queryable<SysIntegrationConfig>().Where(x => !x.IsDeleted)
            .WhereIF(q.Status.HasValue, x => x.Status == q.Status!.Value)
            .WhereIF(!string.IsNullOrWhiteSpace(category), x => x.Category == category)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x => x.Name.Contains(keyword!) || x.Provider.Contains(keyword!) || (x.Remark != null && x.Remark.Contains(keyword!)))
            .OrderBy(x => x.Id, OrderByType.Desc).ToPageListAsync(q.NormalizedPageIndex, q.NormalizedPageSize, total);
        return new PageResult<IntegrationDto> { Items = list.Select(ToDto).ToList(), Total = total, PageIndex = q.NormalizedPageIndex, PageSize = q.NormalizedPageSize };
    }

    /// <summary>
    /// 获取指定分类当前激活（Status=1）的集成配置：按未删除、状态启用、分类精确匹配查询，
    /// 若存在多条则按主键倒序取最新一条（正常情况下创建/更新逻辑保证分类内启用互斥）。
    /// 无匹配时返回 null，供存储、RabbitMQ、Elasticsearch 适配器在运行期解析动态配置。
    /// </summary>
    public async Task<IntegrationDto?> GetActiveAsync(string category)
    {
        var row = await _db.Queryable<SysIntegrationConfig>()
            .Where(x => !x.IsDeleted && x.Status == 1 && x.Category == category)
            .OrderBy(x => x.Id, OrderByType.Desc)
            .FirstAsync();
        return row is null ? null : ToDto(row);
    }

    /// <summary>
    /// 创建集成配置记录并返回新主键：先校验分类合法且 ConfigJson 可解析；
    /// 分类去空白并转小写后保存，名称/提供方/备注去空白。若新配置状态为启用（1），
    /// 先把同分类其他未删除且启用的配置批量置为停用（0），以保证每个分类同时只有一个激活配置。
    /// 两步写操作当前不在显式事务中。
    /// </summary>
    public async Task<long> CreateAsync(SaveIntegrationRequest r, string account)
    {
        Validate(r);
        var category = r.Category.Trim().ToLowerInvariant();
        if (r.Status == 1)
        {
            // 分类内激活互斥：先停用同分类所有当前启用项，再插入新的启用配置。
            await _db.Updateable<SysIntegrationConfig>().SetColumns(x => new SysIntegrationConfig { Status = 0 }).Where(x => !x.IsDeleted && x.Status == 1 && x.Category == category).ExecuteCommandAsync();
        }

        return await _db.Insertable(new SysIntegrationConfig { Name = r.Name.Trim(), Category = category, Provider = r.Provider.Trim(), ConfigJson = r.ConfigJson.Trim(), Status = r.Status, Remark = r.Remark?.Trim(), CreateBy = account, CreateTime = DateTime.Now }).ExecuteReturnBigIdentityAsync();
    }

    /// <summary>
    /// 更新集成配置：校验请求后查找未删除配置（不存在抛 404），规范化分类并更新名称、分类、提供方、
    /// 配置 JSON、状态、备注及修改审计字段。若更新后状态为启用，会先把同分类下除自身外的其他启用配置
    /// 置为停用，确保分类内启用互斥；修改配置 JSON 后下游适配器按签名变化自动重连或重建提供方。
    /// </summary>
    public async Task UpdateAsync(long id, SaveIntegrationRequest r, string account)
    {
        Validate(r);
        var e = await _db.Queryable<SysIntegrationConfig>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync() ?? throw new BusinessException("集成配置不存在", 404);
        var category = r.Category.Trim().ToLowerInvariant();
        if (r.Status == 1)
        {
            // 排除当前正在编辑的记录本身（x.Id != id），避免把本次要启用的配置又置为停用。
            await _db.Updateable<SysIntegrationConfig>().SetColumns(x => new SysIntegrationConfig { Status = 0 }).Where(x => !x.IsDeleted && x.Id != id && x.Status == 1 && x.Category == category).ExecuteCommandAsync();
        }

        e.Name = r.Name.Trim(); e.Category = category; e.Provider = r.Provider.Trim(); e.ConfigJson = r.ConfigJson.Trim(); e.Status = r.Status; e.Remark = r.Remark?.Trim(); e.UpdateBy = account; e.UpdateTime = DateTime.Now;
        await _db.Updateable(e).ExecuteCommandAsync();
    }

    /// <summary>
    /// 软删除集成配置：将指定未删除记录的 IsDeleted 置为 true 并记录操作人与更新时间；
    /// 删除后适配器调用 GetActiveAsync 将不再解析到该配置，并因配置签名变化重建连接。记录不存在时不报错。
    /// </summary>
    public async Task DeleteAsync(long id, string account)
    {
        if (!DeleteModeContext.UseSoftDelete)
        {
            await _db.Deleteable<SysIntegrationConfig>().Where(x => x.Id == id).ExecuteCommandAsync();
            return;
        }
        await _db.Updateable<SysIntegrationConfig>().SetColumns(x => new SysIntegrationConfig { IsDeleted = true, UpdateBy = account, UpdateTime = DateTime.Now }).Where(x => x.Id == id && !x.IsDeleted).ExecuteCommandAsync();
    }

    /// <summary>
    /// 校验保存集成配置请求的业务约束：分类去空白后必须在 storage/mq/elasticsearch 白名单内（忽略大小写），
    /// 且 ConfigJson 必须能被 System.Text.Json 成功解析；任一不满足时抛出业务异常，阻止脏配置落库。
    /// </summary>
    private static void Validate(SaveIntegrationRequest r)
    {
        if (!Categories.Contains(r.Category.Trim())) throw new BusinessException("配置分类仅支持 storage、mq、elasticsearch");
        try { using var _ = System.Text.Json.JsonDocument.Parse(r.ConfigJson); }
        catch { throw new BusinessException("配置内容不是合法的 JSON"); }
    }

    /// <summary>
    /// 将集成配置实体映射为 DTO，携带配置主键、名称、分类、提供方、原始 ConfigJson、状态、备注与创建审计字段，
    /// 供管理页面展示和下游适配器读取连接参数。
    /// </summary>
    private static IntegrationDto ToDto(SysIntegrationConfig x) => new()
    {
        Id = x.Id, Name = x.Name, Category = x.Category, Provider = x.Provider, ConfigJson = x.ConfigJson, Status = x.Status, Remark = x.Remark, CreateBy = x.CreateBy, CreateTime = x.CreateTime
    };
}
