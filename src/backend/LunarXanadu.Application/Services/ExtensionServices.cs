using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

public class TenantService
{
    private readonly ISqlSugarClient _db;
    private readonly PermissionService _permissionService;
    public TenantService(ISqlSugarClient db, PermissionService permissionService)
    {
        _db = db;
        _permissionService = permissionService;
    }

    public async Task<PageResult<TenantDto>> GetPageAsync(TenantQuery q)
    {
        var keyword = q.Keyword?.Trim();
        RefAsync<int> total = 0;
        var list = await _db.Queryable<SysTenant>().Where(x => !x.IsDeleted)
            .WhereIF(q.Status.HasValue, x => x.Status == q.Status!.Value)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x => x.Name.Contains(keyword!) || x.Code.Contains(keyword!) || (x.Remark != null && x.Remark.Contains(keyword!)))
            .OrderBy(x => x.Id, OrderByType.Desc).ToPageListAsync(q.NormalizedPageIndex, q.NormalizedPageSize, total);
        var pkgIds = list.Where(x => x.PackageId.HasValue).Select(x => x.PackageId!.Value).Distinct().ToList();
        var pkgs = pkgIds.Count == 0 ? [] : await _db.Queryable<SysTenantPackage>().Where(x => pkgIds.Contains(x.Id)).ToListAsync();
        return new PageResult<TenantDto>
        {
            Items = list.Select(x => new TenantDto
            {
                Id = x.Id, Name = x.Name, Code = x.Code, PackageId = x.PackageId,
                PackageName = pkgs.FirstOrDefault(p => p.Id == x.PackageId)?.Name,
                Status = x.Status, ExpireTime = x.ExpireTime, Remark = x.Remark,
                IndependentDatabase = !string.IsNullOrWhiteSpace(x.DbPath), DatabasePath = x.DbPath,
                CreateBy = x.CreateBy, CreateTime = x.CreateTime
            }).ToList(),
            Total = total, PageIndex = q.NormalizedPageIndex, PageSize = q.NormalizedPageSize
        };
    }

    public async Task<long> CreateTenantAsync(SaveTenantRequest r, string account)
    {
        var code = r.Code.Trim();
        if (await _db.Queryable<SysTenant>().AnyAsync(x => !x.IsDeleted && x.Code == code)) throw new BusinessException("租户编码已存在");
        var id = await _db.Insertable(new SysTenant { Name = r.Name.Trim(), Code = code, PackageId = r.PackageId, Status = r.Status, ExpireTime = r.ExpireTime, Remark = r.Remark?.Trim(), CreateBy = account, CreateTime = DateTime.Now }).ExecuteReturnBigIdentityAsync();
        await _permissionService.InvalidateAllAsync();
        return id;
    }

    public async Task UpdateTenantAsync(long id, SaveTenantRequest r, string account)
    {
        var e = await _db.Queryable<SysTenant>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync() ?? throw new BusinessException("租户不存在", 404);
        var code = r.Code.Trim();
        if (await _db.Queryable<SysTenant>().AnyAsync(x => !x.IsDeleted && x.Code == code && x.Id != id)) throw new BusinessException("租户编码已存在");
        e.Name = r.Name.Trim(); e.Code = code; e.PackageId = r.PackageId; e.Status = r.Status; e.ExpireTime = r.ExpireTime; e.Remark = r.Remark?.Trim(); e.UpdateBy = account; e.UpdateTime = DateTime.Now;
        await _db.Updateable(e).ExecuteCommandAsync();
        await _permissionService.InvalidateAllAsync();
    }

    public async Task DeleteTenantAsync(long id, string account)
    {
        await _db.Updateable<SysTenant>().SetColumns(x => new SysTenant { IsDeleted = true, UpdateBy = account, UpdateTime = DateTime.Now }).Where(x => x.Id == id && !x.IsDeleted).ExecuteCommandAsync();
        await _permissionService.InvalidateAllAsync();
    }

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
            IndependentDatabase = !string.IsNullOrWhiteSpace(x.DbPath), DatabasePath = x.DbPath,
            CreateBy = x.CreateBy, CreateTime = x.CreateTime
        };
    }

    public async Task SetIndependentDatabaseAsync(long id, string? databasePath, string account)
    {
        var entity = await _db.Queryable<SysTenant>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync() ?? throw new BusinessException("租户不存在", 404);
        entity.DbPath = databasePath;
        entity.UpdateBy = account;
        entity.UpdateTime = DateTime.Now;
        await _db.Updateable(entity).ExecuteCommandAsync();
    }

    public async Task<List<TenantPackageDto>> GetPackagesAsync()
        => (await _db.Queryable<SysTenantPackage>().Where(x => !x.IsDeleted).OrderBy(x => x.Id).ToListAsync())
            .Select(x => new TenantPackageDto { Id = x.Id, Name = x.Name, Code = x.Code, Description = x.Description, MenuIds = ParseMenuIds(x.MenuIds), Status = x.Status, CreateTime = x.CreateTime }).ToList();

    public async Task<long> CreatePackageAsync(SaveTenantPackageRequest r, string account)
    {
        var code = r.Code.Trim();
        if (await _db.Queryable<SysTenantPackage>().AnyAsync(x => !x.IsDeleted && x.Code == code)) throw new BusinessException("套餐编码已存在");
        var id = await _db.Insertable(new SysTenantPackage { Name = r.Name.Trim(), Code = code, Description = r.Description?.Trim(), MenuIds = SerializeMenuIds(r.MenuIds), Status = r.Status, CreateBy = account, CreateTime = DateTime.Now }).ExecuteReturnBigIdentityAsync();
        await _permissionService.InvalidateAllAsync();
        return id;
    }

    public async Task UpdatePackageAsync(long id, SaveTenantPackageRequest r, string account)
    {
        var e = await _db.Queryable<SysTenantPackage>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync() ?? throw new BusinessException("套餐不存在", 404);
        var code = r.Code.Trim();
        if (await _db.Queryable<SysTenantPackage>().AnyAsync(x => !x.IsDeleted && x.Code == code && x.Id != id)) throw new BusinessException("套餐编码已存在");
        e.Name = r.Name.Trim(); e.Code = code; e.Description = r.Description?.Trim(); e.MenuIds = SerializeMenuIds(r.MenuIds); e.Status = r.Status; e.UpdateBy = account; e.UpdateTime = DateTime.Now;
        await _db.Updateable(e).ExecuteCommandAsync();
        await _permissionService.InvalidateAllAsync();
    }

    private static string SerializeMenuIds(IEnumerable<long>? ids)
        => string.Join(',', (ids ?? []).Where(x => x > 0).Distinct());

    private static List<long> ParseMenuIds(string? value)
        => string.IsNullOrWhiteSpace(value) ? [] : value.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => long.TryParse(x, out var id) ? id : 0).Where(x => x > 0).ToList();

    public async Task DeletePackageAsync(long id, string account)
    {
        if (await _db.Queryable<SysTenant>().AnyAsync(x => !x.IsDeleted && x.PackageId == id)) throw new BusinessException("套餐已被租户使用，无法删除");
        await _db.Updateable<SysTenantPackage>().SetColumns(x => new SysTenantPackage { IsDeleted = true, UpdateBy = account, UpdateTime = DateTime.Now }).Where(x => x.Id == id && !x.IsDeleted).ExecuteCommandAsync();
        await _permissionService.InvalidateAllAsync();
    }
}

public class PluginService
{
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
    private readonly ISqlSugarClient _db;
    private readonly PluginRuntimeService _pluginRuntime;
    public PluginService(ISqlSugarClient db, PluginRuntimeService pluginRuntime)
    {
        _db = db;
        _pluginRuntime = pluginRuntime;
    }

    public async Task SyncAsync()
    {
        foreach (var p in BuiltIns)
        {
            if (!await _db.Queryable<SysPlugin>().AnyAsync(x => x.Code == p.Code))
            {
                await _db.Insertable(new SysPlugin { Code = p.Code, Name = p.Name, Version = p.Version, Description = p.Description, Enabled = true, CreateBy = "system", CreateTime = DateTime.Now }).ExecuteCommandAsync();
            }
        }

        var plugins = await _db.Queryable<SysPlugin>().Where(x => !x.IsDeleted).ToListAsync();
        foreach (var plugin in plugins)
        {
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

    public async Task ToggleAsync(long id, bool enabled, string account)
    {
        var e = await _db.Queryable<SysPlugin>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync() ?? throw new BusinessException("插件不存在", 404);
        e.Enabled = enabled; e.UpdateBy = account; e.UpdateTime = DateTime.Now;
        await _db.Updateable(e).ExecuteCommandAsync();
        _pluginRuntime.SetEnabled(e, enabled);
    }
}

public class IntegrationConfigService
{
    private static readonly HashSet<string> Categories = new(StringComparer.OrdinalIgnoreCase) { "storage", "mq", "elasticsearch" };
    private readonly ISqlSugarClient _db;
    public IntegrationConfigService(ISqlSugarClient db) => _db = db;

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

    public async Task<IntegrationDto?> GetActiveAsync(string category)
    {
        var row = await _db.Queryable<SysIntegrationConfig>()
            .Where(x => !x.IsDeleted && x.Status == 1 && x.Category == category)
            .OrderBy(x => x.Id, OrderByType.Desc)
            .FirstAsync();
        return row is null ? null : ToDto(row);
    }

    public async Task<long> CreateAsync(SaveIntegrationRequest r, string account)
    {
        Validate(r);
        var category = r.Category.Trim().ToLowerInvariant();
        if (r.Status == 1)
        {
            await _db.Updateable<SysIntegrationConfig>().SetColumns(x => new SysIntegrationConfig { Status = 0 }).Where(x => !x.IsDeleted && x.Status == 1 && x.Category == category).ExecuteCommandAsync();
        }

        return await _db.Insertable(new SysIntegrationConfig { Name = r.Name.Trim(), Category = category, Provider = r.Provider.Trim(), ConfigJson = r.ConfigJson.Trim(), Status = r.Status, Remark = r.Remark?.Trim(), CreateBy = account, CreateTime = DateTime.Now }).ExecuteReturnBigIdentityAsync();
    }

    public async Task UpdateAsync(long id, SaveIntegrationRequest r, string account)
    {
        Validate(r);
        var e = await _db.Queryable<SysIntegrationConfig>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync() ?? throw new BusinessException("集成配置不存在", 404);
        var category = r.Category.Trim().ToLowerInvariant();
        if (r.Status == 1)
        {
            await _db.Updateable<SysIntegrationConfig>().SetColumns(x => new SysIntegrationConfig { Status = 0 }).Where(x => !x.IsDeleted && x.Id != id && x.Status == 1 && x.Category == category).ExecuteCommandAsync();
        }

        e.Name = r.Name.Trim(); e.Category = category; e.Provider = r.Provider.Trim(); e.ConfigJson = r.ConfigJson.Trim(); e.Status = r.Status; e.Remark = r.Remark?.Trim(); e.UpdateBy = account; e.UpdateTime = DateTime.Now;
        await _db.Updateable(e).ExecuteCommandAsync();
    }

    public async Task DeleteAsync(long id, string account)
        => await _db.Updateable<SysIntegrationConfig>().SetColumns(x => new SysIntegrationConfig { IsDeleted = true, UpdateBy = account, UpdateTime = DateTime.Now }).Where(x => x.Id == id && !x.IsDeleted).ExecuteCommandAsync();

    private static void Validate(SaveIntegrationRequest r)
    {
        if (!Categories.Contains(r.Category.Trim())) throw new BusinessException("配置分类仅支持 storage、mq、elasticsearch");
        try { using var _ = System.Text.Json.JsonDocument.Parse(r.ConfigJson); }
        catch { throw new BusinessException("配置内容不是合法的 JSON"); }
    }

    private static IntegrationDto ToDto(SysIntegrationConfig x) => new()
    {
        Id = x.Id, Name = x.Name, Category = x.Category, Provider = x.Provider, ConfigJson = x.ConfigJson, Status = x.Status, Remark = x.Remark, CreateBy = x.CreateBy, CreateTime = x.CreateTime
    };
}
