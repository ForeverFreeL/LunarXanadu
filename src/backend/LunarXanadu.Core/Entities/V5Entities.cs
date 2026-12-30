// ------------------------------------------------------------
// 文件说明：核心实体——V5 开放平台与插件市场数据表模型（开放平台 API Key、插件市场目录、插件版本历史）。
// 主要职责：为开放接口 HMAC-SHA256 签名鉴权（AccessKey/SecretKey、启停、过期与最近使用时间）、插件市场目录展示以及插件安装升级的版本历史提供持久化结构；均继承平台级 GlobalEntityBase，不参与自动租户过滤。
// ------------------------------------------------------------
using SqlSugar;

namespace LunarXanadu.Core.Entities;

/// <summary>
/// 开放平台 API Key（sys_api_key，平台级表）。用于 /api/open 开放接口的 HMAC-SHA256 签名鉴权：校验 AccessKey、SecretKey 签名、时间戳窗口和 Nonce 防重放，成功后按 TenantId 绑定请求租户；不参与全局租户过滤，由服务层和鉴权中间件手动按租户校验。
/// </summary>
[SugarTable("sys_api_key")]
public class SysApiKey : GlobalEntityBase
{
    /// <summary>
    /// API Key 名称，用于管理端标识调用方或用途（如 ERP 对接、报表同步）。
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 公开访问密钥标识，格式为 ak_ 加 24 位十六进制随机串，生成时校验全表唯一，请求头 X-Api-Key 携带。
    /// </summary>
    [SugarColumn(ColumnName = "access_key", Length = 64, IsNullable = false)]
    public string AccessKey { get; set; } = string.Empty;

    /// <summary>
    /// 签名密钥明文，格式为 sk_ 加 48 位十六进制随机串，用于计算和校验 HMAC-SHA256 请求签名；仅在创建或重置时完整返回，列表接口做掩码展示，重置后旧密钥立即失效。
    /// </summary>
    [SugarColumn(ColumnName = "secret_key", Length = 128, IsNullable = false)]
    public string SecretKey { get; set; } = string.Empty;

    /// <summary>
    /// 该密钥绑定的租户主键，默认 1；鉴权通过后中间件用它设置当前租户上下文，管理端查询、修改和删除时也按当前租户过滤。
    /// </summary>
    [SugarColumn(ColumnName = "tenant_id", IsNullable = false)]
    public long TenantId { get; set; } = 1;

    /// <summary>
    /// 密钥启用状态：1 启用、0 停用；停用或已软删除的密钥在鉴权时直接拒绝。
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    /// <summary>
    /// 密钥过期时间；为空表示长期有效，非空且不晚于当前时间时鉴权拒绝，创建和更新时要求晚于当前时间。
    /// </summary>
    [SugarColumn(ColumnName = "expire_time", IsNullable = true)]
    public DateTime? ExpireTime { get; set; }

    /// <summary>
    /// 最近一次通过签名鉴权成功调用开放接口的时间，由鉴权中间件在每次校验成功后更新；从未使用过为 null。
    /// </summary>
    [SugarColumn(ColumnName = "last_used_time", IsNullable = true)]
    public DateTime? LastUsedTime { get; set; }

    /// <summary>
    /// 密钥用途或对接系统备注，最长 256 字符，可为空。
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 256, IsNullable = true)]
    public string? Remark { get; set; }
}

/// <summary>
/// 插件市场目录（sys_plugin_market，平台级表）。维护可安装插件条目的展示信息、基线版本与最新版本；系统初始化会同步内置目录项，安装时按 BaselineVersion 写入 SysPlugin 与版本历史，升级时按 LatestVersion 推进，Status 控制目录是否可见。
/// </summary>
[SugarTable("sys_plugin_market")]
public class SysPluginMarket : GlobalEntityBase
{
    /// <summary>
    /// 插件市场编码（小写，与 SysPlugin.Code 对应），在未删除目录项中唯一，用于安装、升级、卸载与版本历史查询。
    /// </summary>
    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 插件名称，用于市场卡片展示并同步到已安装插件。
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 128, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 插件业务分类（如协同办公、第三方集成、企业集成、数据报表），用于市场列表按分类筛选。
    /// </summary>
    [SugarColumn(ColumnName = "category", Length = 64, IsNullable = false)]
    public string Category { get; set; } = string.Empty;

    /// <summary>
    /// 插件作者或提供方名称，默认值为 LunarXanadu。
    /// </summary>
    [SugarColumn(ColumnName = "author", Length = 64, IsNullable = false)]
    public string Author { get; set; } = "LunarXanadu";

    /// <summary>
    /// 插件功能简介，最长 500 字符，可为空。
    /// </summary>
    [SugarColumn(ColumnName = "description", Length = 500, IsNullable = true)]
    public string? Description { get; set; }

    /// <summary>
    /// 从市场安装时写入的基线版本号，默认 1.0.0，决定首次安装的初始版本。
    /// </summary>
    [SugarColumn(ColumnName = "baseline_version", Length = 32, IsNullable = false)]
    public string BaselineVersion { get; set; } = "1.0.0";

    /// <summary>
    /// 当前市场提供的最新可用版本号，默认 1.0.0；已安装版本与之不一致时提示可升级，升级后同步到 SysPlugin.Version。
    /// </summary>
    [SugarColumn(ColumnName = "latest_version", Length = 32, IsNullable = false)]
    public string LatestVersion { get; set; } = "1.0.0";

    /// <summary>
    /// 插件最新版本的变更说明，升级时会写入新的版本历史记录；最长 1000 字符，可为空。
    /// </summary>
    [SugarColumn(ColumnName = "changelog", Length = 1000, IsNullable = true)]
    public string? Changelog { get; set; }

    /// <summary>
    /// 目录条目状态：1 上架可用、0 下架；仅未删除且启用的条目可被市场列表与安装、升级接口查询到。
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;
}

/// <summary>
/// 插件版本历史（sys_plugin_version，平台级表）。记录每个插件的版本号、变更说明以及是否为当前生效版本；内置初始化、市场安装、市场升级或外部插件包导入都会追加记录，升级或卸载时旧记录的 IsCurrent 会被置为 false。
/// </summary>
[SugarTable("sys_plugin_version")]
public class SysPluginVersion : GlobalEntityBase
{
    /// <summary>
    /// 插件编码（对应 SysPlugin.Code），用于汇总某个插件的全部历史版本。
    /// </summary>
    [SugarColumn(ColumnName = "plugin_code", Length = 64, IsNullable = false)]
    public string PluginCode { get; set; } = string.Empty;

    /// <summary>
    /// 版本号字符串（如 1.0.0、1.2.0），与 PluginCode 一起标识一次版本记录。
    /// </summary>
    [SugarColumn(ColumnName = "version", Length = 32, IsNullable = false)]
    public string Version { get; set; } = "1.0.0";

    /// <summary>
    /// 该版本的变更说明（安装来源、更新内容或初始版本说明），最长 500 字符，可为空。
    /// </summary>
    [SugarColumn(ColumnName = "changelog", Length = 500, IsNullable = true)]
    public string? Changelog { get; set; }

    /// <summary>
    /// 是否为该插件当前生效的版本：true 表示当前安装或运行版本对应的活动记录，升级或卸载时旧记录会置为 false。
    /// </summary>
    [SugarColumn(ColumnName = "is_current", IsNullable = false)]
    public bool IsCurrent { get; set; }
}
