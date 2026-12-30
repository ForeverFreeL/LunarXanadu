// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/PluginMarketService.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

/// <summary>
/// PluginMarketService：应用服务/处理器（src/backend/LunarXanadu.Application/Services/PluginMarketService.cs）
/// </summary>
public class PluginMarketService
{
    /// <summary>
    /// 只读（PluginMarketService.readonly）
    /// </summary>
    private static readonly (string Code, string Name, string Category, string Author, string Description, string Baseline, string Latest, string Changelog)[] BuiltIns =
    [
        ("approval-suite", "审批流增强包", "协同办公", "LunarXanadu", "审批流扩展：条件分支、比例会签、转交加签与可视化设计器", "1.0.0", "1.2.0", "1.2.0 新增比例通过与条件分支；1.1.0 新增转交/加签"),
        ("wechat-suite", "微信生态套件", "第三方集成", "LunarXanadu", "微信登录、公众号签名校验与微信支付 V3 适配", "1.0.0", "1.1.0", "1.1.0 支持微信支付回调验签与 AES-GCM 解密"),
        ("k3cloud-connector", "金蝶 K3Cloud 连接器", "企业集成", "LunarXanadu", "金蝶云星空 WebAPI 登录验证与业务服务调用", "1.0.0", "1.0.0", "初始版本"),
        ("rezero-report", "ReZero 报表中心", "数据报表", "LunarXanadu", "ReZero 报表列表与渲染代理，内置 Mock 报表示例", "1.0.0", "1.0.0", "初始版本"),
        ("mqtt-bridge", "MQTT 消息桥接", "消息集成", "LunarXanadu", "MQTT 3.1.1 发布/订阅与领域事件桥接", "1.0.0", "1.0.0", "初始版本"),
        ("data-screen", "数据大屏套件", "数据可视化", "LunarXanadu", "运营指标大屏、登录趋势图与 GoView 大屏嵌入", "1.0.0", "1.0.0", "初始版本")
    ];

    private readonly ISqlSugarClient _db;

    /// <summary>
    /// 构造函数：初始化 PluginMarketService 实例及其依赖
    /// </summary>
    public PluginMarketService(ISqlSugarClient db) => _db = db;

    /// <summary>
    /// 确保市场（PluginMarketService.EnsureMarketAsync）
    /// </summary>
    public async Task EnsureMarketAsync()
    {
        var now = DateTime.Now;
        foreach (var item in BuiltIns)
        {
            var existing = await _db.Queryable<SysPluginMarket>().Where(x => x.Code == item.Code && !x.IsDeleted).FirstAsync();
            if (existing is null)
            {
                await _db.Insertable(new SysPluginMarket
                {
                    Code = item.Code,
                    Name = item.Name,
                    Category = item.Category,
                    Author = item.Author,
                    Description = item.Description,
                    BaselineVersion = item.Baseline,
                    LatestVersion = item.Latest,
                    Changelog = item.Changelog,
                    Status = 1,
                    CreateBy = "system",
                    CreateTime = now
                }).ExecuteCommandAsync();
            }
            else if (existing.LatestVersion != item.Latest || existing.BaselineVersion != item.Baseline
                     || existing.Description != item.Description || existing.Changelog != item.Changelog)
            {
                existing.Name = item.Name;
                existing.Category = item.Category;
                existing.Description = item.Description;
                existing.BaselineVersion = item.Baseline;
                existing.LatestVersion = item.Latest;
                existing.Changelog = item.Changelog;
                existing.UpdateBy = "system";
                existing.UpdateTime = now;
                await _db.Updateable(existing).ExecuteCommandAsync();
            }
        }
    }

    /// <summary>
    /// 获取列表（PluginMarketService.GetListAsync）
    /// </summary>
    public async Task<PageResult<PluginMarketItemDto>> GetListAsync(PluginMarketQuery query)
    {
        await EnsureMarketAsync();
        var keyword = query.Keyword?.Trim();
        var category = query.Category?.Trim();
        var items = await _db.Queryable<SysPluginMarket>()
            .Where(x => !x.IsDeleted && x.Status == 1)
            .WhereIF(!string.IsNullOrWhiteSpace(category), x => x.Category == category)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x =>
                x.Name.Contains(keyword!) || x.Code.Contains(keyword!) ||
                (x.Description != null && x.Description.Contains(keyword!)))
            .OrderBy(x => x.Id)
            .ToListAsync();
        var codes = items.Select(x => x.Code).ToList();
        var plugins = codes.Count == 0
            ? []
            : await _db.Queryable<SysPlugin>().Where(x => codes.Contains(x.Code) && !x.IsDeleted).ToListAsync();
        var pluginMap = plugins.ToDictionary(x => x.Code);
        var pageItems = items
            .Skip((query.NormalizedPageIndex - 1) * query.NormalizedPageSize)
            .Take(query.NormalizedPageSize)
            .Select(x => ToDto(x, pluginMap.TryGetValue(x.Code, out var plugin) ? plugin : null))
            .ToList();
        return new PageResult<PluginMarketItemDto>
        {
            Items = pageItems,
            Total = items.Count,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

    /// <summary>
    /// 安装（PluginMarketService.InstallAsync）
    /// </summary>
    public async Task<PluginMarketItemDto> InstallAsync(string code, string account)
    {
        await EnsureMarketAsync();
        var market = await FindMarketAsync(code);
        var plugin = await _db.Queryable<SysPlugin>().Where(x => x.Code == market.Code).FirstAsync();
        if (plugin is not null && !plugin.IsDeleted) throw new BusinessException("插件已安装，请使用升级");
        var now = DateTime.Now;
        if (plugin is null)
        {
            plugin = new SysPlugin
            {
                Code = market.Code,
                Name = market.Name,
                Version = market.BaselineVersion,
                Description = market.Description,
                Enabled = true,
                CreateBy = account,
                CreateTime = now
            };
            plugin.Id = await _db.Insertable(plugin).ExecuteReturnBigIdentityAsync();
        }
        else
        {
            plugin.Name = market.Name;
            plugin.Version = market.BaselineVersion;
            plugin.Description = market.Description;
            plugin.Enabled = true;
            plugin.IsDeleted = false;
            plugin.UpdateBy = account;
            plugin.UpdateTime = now;
            await _db.Updateable(plugin).ExecuteCommandAsync();
        }

        await _db.Insertable(new SysPluginVersion
        {
            PluginCode = market.Code,
            Version = market.BaselineVersion,
            Changelog = $"从插件市场安装（基线版本 {market.BaselineVersion}）",
            IsCurrent = true,
            CreateBy = account,
            CreateTime = now
        }).ExecuteCommandAsync();
        return ToDto(market, plugin);
    }

    /// <summary>
    /// 处理 UpgradeAsync 相关业务逻辑（PluginMarketService.UpgradeAsync）
    /// </summary>
    public async Task<PluginMarketItemDto> UpgradeAsync(string code, string account)
    {
        await EnsureMarketAsync();
        var market = await FindMarketAsync(code);
        var plugin = await _db.Queryable<SysPlugin>().Where(x => x.Code == market.Code && !x.IsDeleted).FirstAsync()
            ?? throw new BusinessException("插件尚未安装，无法升级");
        if (plugin.Version == market.LatestVersion) throw new BusinessException("插件已是最新版本");
        var now = DateTime.Now;
        await _db.Updateable<SysPluginVersion>()
            .SetColumns(x => new SysPluginVersion { IsCurrent = false, UpdateBy = account, UpdateTime = now })
            .Where(x => x.PluginCode == market.Code && !x.IsDeleted && x.IsCurrent)
            .ExecuteCommandAsync();
        plugin.Version = market.LatestVersion;
        plugin.Name = market.Name;
        plugin.Description = market.Description;
        plugin.UpdateBy = account;
        plugin.UpdateTime = now;
        await _db.Updateable(plugin).ExecuteCommandAsync();
        await _db.Insertable(new SysPluginVersion
        {
            PluginCode = market.Code,
            Version = market.LatestVersion,
            Changelog = market.Changelog ?? $"升级到 {market.LatestVersion}",
            IsCurrent = true,
            CreateBy = account,
            CreateTime = now
        }).ExecuteCommandAsync();
        return ToDto(market, plugin);
    }

    /// <summary>
    /// 卸载（PluginMarketService.UninstallAsync）
    /// </summary>
    public async Task UninstallAsync(string code, string account)
    {
        await EnsureMarketAsync();
        var market = await FindMarketAsync(code);
        var plugin = await _db.Queryable<SysPlugin>().Where(x => x.Code == market.Code && !x.IsDeleted).FirstAsync()
            ?? throw new BusinessException("插件尚未安装");
        var now = DateTime.Now;
        await _db.Updateable<SysPlugin>()
            .SetColumns(x => new SysPlugin { IsDeleted = true, UpdateBy = account, UpdateTime = now })
            .Where(x => x.Id == plugin.Id)
            .ExecuteCommandAsync();
        await _db.Updateable<SysPluginVersion>()
            .SetColumns(x => new SysPluginVersion { IsCurrent = false, UpdateBy = account, UpdateTime = now })
            .Where(x => x.PluginCode == market.Code && !x.IsDeleted && x.IsCurrent)
            .ExecuteCommandAsync();
    }

    /// <summary>
    /// 获取 Versions（PluginMarketService.GetVersionsAsync）
    /// </summary>
    public async Task<List<PluginVersionDto>> GetVersionsAsync(string code)
    {
        await EnsureMarketAsync();
        var market = await FindMarketAsync(code);
        var list = await _db.Queryable<SysPluginVersion>()
            .Where(x => x.PluginCode == market.Code && !x.IsDeleted)
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToListAsync();
        return list.Select(x => new PluginVersionDto
        {
            Id = x.Id,
            PluginCode = x.PluginCode,
            Version = x.Version,
            Changelog = x.Changelog,
            IsCurrent = x.IsCurrent,
            CreateBy = x.CreateBy,
            CreateTime = x.CreateTime
        }).ToList();
    }

    /// <summary>
    /// 查找市场（PluginMarketService.FindMarketAsync）
    /// </summary>
    private async Task<SysPluginMarket> FindMarketAsync(string code)
    {
        var normalized = code.Trim().ToLowerInvariant();
        return await _db.Queryable<SysPluginMarket>()
            .Where(x => x.Code == normalized && !x.IsDeleted && x.Status == 1)
            .FirstAsync() ?? throw new BusinessException("插件不存在", 404);
    }

    /// <summary>
    /// 转换为 DTO（PluginMarketService.ToDto）
    /// </summary>
    private static PluginMarketItemDto ToDto(SysPluginMarket market, SysPlugin? plugin) => new()
    {
        Code = market.Code,
        Name = market.Name,
        Category = market.Category,
        Author = market.Author,
        Description = market.Description,
        BaselineVersion = market.BaselineVersion,
        LatestVersion = market.LatestVersion,
        Changelog = market.Changelog,
        Installed = plugin is not null,
        Enabled = plugin?.Enabled ?? false,
        InstalledVersion = plugin?.Version,
        UpdateAvailable = plugin is not null && plugin.Version != market.LatestVersion
    };
}
