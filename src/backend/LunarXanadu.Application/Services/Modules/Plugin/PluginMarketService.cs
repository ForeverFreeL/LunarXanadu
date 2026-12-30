// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Modules/Plugin/PluginMarketService.cs（插件市场应用服务）
// 主要职责：维护内置插件市场目录（审批流增强、微信生态、金蝶连接器、报表、MQTT、数据大屏等），
// 提供市场列表与版本历史查询，以及插件的市场安装、升级、逻辑卸载和当前版本标记维护。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Modules.Plugin;

/// <summary>
/// 插件市场应用服务：负责内置插件目录的幂等同步、市场条目的筛选分页展示，
/// 以及将市场插件安装/升级/卸载结果落到 sys_plugin 与 sys_plugin_version 表。
/// 每次市场操作前都会调用 EnsureMarketAsync 确保内置目录存在并与代码中的最新元数据保持一致；
/// 安装与升级会切换版本表中的 IsCurrent 标记，卸载仅做逻辑删除并取消当前版本标记。
/// </summary>
public class PluginMarketService
{
    /// <summary>
    /// 内置插件市场目录定义：每项依次包含插件编码、名称、分类、作者、描述、基线安装版本、最新可升级版本和更新日志。
    /// 这些条目在 EnsureMarketAsync 中按编码幂等写入或刷新 sys_plugin_market，
    /// 作为市场列表、安装（取 Baseline）与升级（取 Latest）的元数据来源。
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

    /// <summary>
    /// SqlSugar 数据库客户端：读取和刷新 sys_plugin_market 市场目录，并维护 sys_plugin 安装状态与
    /// sys_plugin_version 版本历史。
    /// </summary>
    private readonly ISqlSugarClient _db;

    /// <summary>
    /// 构造函数：注入数据库客户端，用于市场目录同步、插件安装/升级/卸载及版本历史读写。
    /// </summary>
    public PluginMarketService(ISqlSugarClient db) => _db = db;

    /// <summary>
    /// 确保内置插件市场目录已初始化并与代码定义同步：遍历 BuiltIns 中的内置插件，按编码查找未删除记录；
    /// 不存在时以启用状态和新元数据插入新市场条目；存在但版本基线/最新版本/描述/更新日志任一变化时刷新
    /// 名称、分类、描述、版本信息和日志并记录系统更新审计；其余字段保持原值不变。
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
                // 仅在版本或描述/日志变化时刷新，避免每次列表查询都无条件写库。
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
    /// 分页查询插件市场条目：先同步内置目录，再筛选未删除且启用的市场记录，
    /// 支持按分类精确过滤及关键字模糊匹配名称、编码或描述；按 Id 升序在内存中分页，
    /// 批量加载对应已安装插件以填充 Installed、Enabled、InstalledVersion 和 UpdateAvailable 状态。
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
    /// 从插件市场安装指定插件：同步并定位启用的市场条目，检查插件当前是否已处于未删除安装状态
    /// （已安装则要求改用升级）；未安装时按市场基线版本插入已启用插件记录，若存在历史逻辑删除记录则恢复并重置
    /// 名称、基线版本、描述和启用状态；随后追加一条 IsCurrent 为 true 的基线版本历史记录，返回带安装状态的 DTO。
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
            // 复用同编码的已逻辑删除记录，恢复安装并重置为市场基线版本。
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
    /// 升级已安装的市场插件到市场最新版本：校验插件确实已安装且当前版本不是最新版本；
    /// 先将该插件所有未删除且为当前版本的版本记录取消 IsCurrent 标记，再更新插件主表版本/名称/描述和修改审计，
    /// 最后插入一条新的当前版本历史记录（更新日志缺省回退为“升级到 最新版本”），返回更新后的市场 DTO。
    /// </summary>
    public async Task<PluginMarketItemDto> UpgradeAsync(string code, string account)
    {
        await EnsureMarketAsync();
        var market = await FindMarketAsync(code);
        var plugin = await _db.Queryable<SysPlugin>().Where(x => x.Code == market.Code && !x.IsDeleted).FirstAsync()
            ?? throw new BusinessException("插件尚未安装，无法升级");
        if (plugin.Version == market.LatestVersion) throw new BusinessException("插件已是最新版本");
        var now = DateTime.Now;
        // 切换当前版本标记：升级前先取消旧当前版本，确保版本历史中仅保留一个当前版本。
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
    /// 从已安装插件中逻辑卸载指定市场插件：校验插件处于未删除安装状态后，
    /// 将插件主表记录标记 IsDeleted 并记录操作人/时间，同时取消该插件版本历史中的当前版本标记；
    /// 此方法不处理外部插件包文件目录，仅面向市场插件元数据。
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
    /// 查询指定市场插件的版本历史：同步并定位市场条目后，读取该插件编码下所有未删除版本记录，
    /// 按主键倒序映射为包含版本号、更新日志、当前版本标记和创建信息的 DTO 列表。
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
    /// 按插件编码查找启用的市场条目：编码去除空白并转小写后进行精确匹配，
    /// 仅接受未删除且状态为启用的记录；不存在时抛出 404 业务异常。
    /// </summary>
    private async Task<SysPluginMarket> FindMarketAsync(string code)
    {
        var normalized = code.Trim().ToLowerInvariant();
        return await _db.Queryable<SysPluginMarket>()
            .Where(x => x.Code == normalized && !x.IsDeleted && x.Status == 1)
            .FirstAsync() ?? throw new BusinessException("插件不存在", 404);
    }

    /// <summary>
    /// 将市场条目与可选的已安装插件实体组合为市场 DTO：输出市场目录元数据，
    /// 并根据插件是否存在及版本差异计算 Installed、Enabled、InstalledVersion 和 UpdateAvailable。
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
