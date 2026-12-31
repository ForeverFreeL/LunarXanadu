// ------------------------------------------------------------
// 平台扩展能力 · V5 DTO（V5Dtos.cs）
// 包含开放平台 API Key 管理（ApiKey*，api/system/api-keys）、租户独立 SQLite 数据库初始化结果
// （TenantDatabaseInitDto，api/system/tenants/{id}/database/init）、领域事件月度分表状态
// （DomainEventShardingStatusDto，api/monitor/events/sharding）以及插件市场条目与版本记录
// （PluginMarket* / PluginVersionDto，api/system/plugin-market），由 ApiKeyService、租户服务、
// DomainEventService 与 PluginMarketService 使用。
// ------------------------------------------------------------
using System.ComponentModel.DataAnnotations;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Core.Dtos;

#region 开放平台 API Key

/// <summary>
/// 开放平台 API Key 分页查询条件（GET api/system/api-keys）。继承 PagedQuery 的分页与 Keyword 能力（关键字模糊匹配名称、AccessKey 或备注），可按启停状态筛选；查询结果自动按当前租户隔离，并按编号倒序。
/// </summary>
public class ApiKeyQuery : PagedQuery
{
    /// <summary>
    /// 按 API Key 状态精确筛选：0 停用、1 启用；为空时不过滤。
    /// </summary>
    public int? Status { get; set; }
}

/// <summary>
/// 开放平台 API Key 列表与编辑回显模型（GET api/system/api-keys 列表、详情/编辑结果）。AccessKey 用于标识调用方，SecretKey 仅在列表中返回脱敏掩码（不返回明文），明文密钥只在创建和重置接口一次性返回；数据按当前租户隔离。
/// </summary>
public class ApiKeyDto
{
    /// <summary>
    /// API Key 主键编号（SysApiKey.Id），用于编辑、重置密钥和删除的路径参数。
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// 凭证名称，最长 64 个字符，用于标识调用方或用途。
    /// </summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>
    /// 公开访问密钥标识（AccessKey），以 ak_ 前缀开头的 24 位小写十六进制字符串，系统生成且全局唯一。
    /// </summary>
    public string AccessKey { get; set; } = string.Empty;
    /// <summary>
    /// 脱敏后的 SecretKey 展示值，格式为 sk_**** 加原密钥末 4 位，未设置时回退为 ******；列表接口不返回明文密钥。
    /// </summary>
    public string SecretKeyMasked { get; set; } = "******";
    /// <summary>
    /// 凭证所属租户编号（TenantId），创建时取当前租户，查询与操作均按租户隔离。
    /// </summary>
    public long TenantId { get; set; }
    /// <summary>
    /// 凭证启停状态：0 停用、1 启用；停用后该凭证不可再用于开放接口调用。
    /// </summary>
    public int Status { get; set; }
    /// <summary>
    /// 凭证过期时间，可为空表示永不过期；非空且早于当前时间后凭证失效，创建或编辑时要求晚于当前时间。
    /// </summary>
    public DateTime? ExpireTime { get; set; }
    /// <summary>
    /// 该 API Key 最近一次被使用的时间，可为空表示尚未使用；用于识别长期未使用凭证。
    /// </summary>
    public DateTime? LastUsedTime { get; set; }
    /// <summary>
    /// 凭证备注说明，可选，最长 256 个字符。
    /// </summary>
    public string? Remark { get; set; }
    /// <summary>
    /// 创建该凭证的操作人账号，由当前登录用户上下文写入。
    /// </summary>
    public string CreateBy { get; set; } = string.Empty;
    /// <summary>
    /// 凭证记录创建时间，由服务端写入。
    /// </summary>
    public DateTime CreateTime { get; set; }
}

/// <summary>
/// 创建开放平台 API Key 请求体（POST api/system/api-keys）。服务端随机生成唯一 AccessKey 与 SecretKey，绑定当前租户并默认启用；响应仅本次返回完整明文 SecretKey，需提示用户妥善保存。
/// </summary>
public class CreateApiKeyRequest
{
    /// <summary>
    /// 凭证名称，必填，最长 64 个字符，保存时去除首尾空白。
    /// </summary>
    [Required(ErrorMessage = "名称不能为空")]
    [StringLength(64, ErrorMessage = "名称长度不能超过 64")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 可选过期时间；非空时必须晚于当前服务器时间，否则报“过期时间必须晚于当前时间”。
    /// </summary>
    public DateTime? ExpireTime { get; set; }

    /// <summary>
    /// 凭证备注说明，可选，最长 256 个字符，保存时去除首尾空白。
    /// </summary>
    [StringLength(256, ErrorMessage = "备注长度不能超过 256")]
    public string? Remark { get; set; }
}

/// <summary>
/// 编辑 API Key 基本配置请求体（PUT api/system/api-keys/{id}）。可修改名称、启停状态、过期时间和备注，不改变 AccessKey 与 SecretKey。
/// </summary>
public class UpdateApiKeyRequest
{
    /// <summary>
    /// 凭证名称，必填，最长 64 个字符。
    /// </summary>
    [Required(ErrorMessage = "名称不能为空")]
    [StringLength(64, ErrorMessage = "名称长度不能超过 64")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 凭证状态，取值范围 0-1：0 停用、1 启用，默认 1。
    /// </summary>
    [Range(0, 1, ErrorMessage = "状态仅支持 0 或 1")]
    public int Status { get; set; } = 1;

    /// <summary>
    /// 可选过期时间；非空时必须晚于当前服务器时间。
    /// </summary>
    public DateTime? ExpireTime { get; set; }

    /// <summary>
    /// 凭证备注说明，可选，最长 256 个字符。
    /// </summary>
    [StringLength(256, ErrorMessage = "备注长度不能超过 256")]
    public string? Remark { get; set; }
}

/// <summary>
/// API Key 明文凭证响应模型，仅在创建（POST api/system/api-keys）和重置密钥（POST api/system/api-keys/{id}/reset-secret）时返回一次，包含完整 SecretKey 与保存提示，之后列表和详情不再提供明文。
/// </summary>
public class ApiKeySecretDto
{
    /// <summary>
    /// API Key 主键编号。
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// 凭证名称。
    /// </summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>
    /// 公开访问密钥标识，以 ak_ 前缀开头，创建后重置密钥不会改变 AccessKey。
    /// </summary>
    public string AccessKey { get; set; } = string.Empty;
    /// <summary>
    /// 完整明文凭证密钥，以 sk_ 前缀加 48 位小写十六进制字符串组成；仅在本次响应中完整展示，需调用方立即妥善保存；重置后旧密钥立即失效。
    /// </summary>
    public string SecretKey { get; set; } = string.Empty;
    /// <summary>
    /// 操作提示信息：创建时为“密钥仅在创建或重置时完整展示，请妥善保存”，重置时为“密钥已重置，旧密钥立即失效”。
    /// </summary>
    public string Message { get; set; } = string.Empty;
}

#endregion

/// <summary>
/// 租户独立 SQLite 数据库初始化结果响应模型（POST api/system/tenants/{id}/database/init）。返回租户编号、生成的相对数据库文件路径、是否已初始化及提示；初始化成功后该租户将其 DbPath 配置保存，后续登录读写独立数据库文件。
/// </summary>
public class TenantDatabaseInitDto
{
    /// <summary>
    /// 被初始化独立数据库的租户主键编号（SysTenant.Id）。
    /// </summary>
    public long TenantId { get; set; }
    /// <summary>
    /// 相对应用根目录的独立数据库文件路径，格式为 Data/tenants/tenant_{租户Id}_{经过安全过滤的租户编码}.db；路径经过目录穿越校验并保存到租户 DbPath 字段。
    /// </summary>
    public string DatabasePath { get; set; } = string.Empty;
    /// <summary>
    /// 本次初始化使用的数据库类型：Sqlite/MySql/PostgreSQL/SqlServer。
    /// </summary>
    public string DatabaseType { get; set; } = "Sqlite";
    /// <summary>
    /// 初始化是否完成标记，成功执行迁移与种子后返回 true。
    /// </summary>
    public bool Initialized { get; set; }
    /// <summary>
    /// 中文结果提示，说明独立数据库已初始化及后续该租户登录将读写独立库文件。
    /// </summary>
    public string Message { get; set; } = string.Empty;
    /// <summary>
    /// 独立库初始化时创建的租户管理员登录账号：为保证全租户账号+密码组合唯一，账号按租户编号生成（admin_{租户Id}），
    /// 避免多个独立库都使用 admin 导致不选租户登录时无法区分租户。
    /// </summary>
    public string InitialAdminAccount { get; set; } = string.Empty;
    /// <summary>
    /// 独立库初始化时创建的租户管理员初始登录密码，仅在初始化接口返回一次，登录后应尽快修改。
    /// </summary>
    public string InitialAdminPassword { get; set; } = string.Empty;
}

/// <summary>
/// 领域事件分表状态响应模型（GET api/monitor/events/sharding），用于运维观测领域事件按月分表的启用情况、分片策略、当前月份表名与已存在的全部分表清单。
/// </summary>
public class DomainEventShardingStatusDto
{
    /// <summary>
    /// 领域事件月度分表功能是否启用，由 Sharding 配置决定。
    /// </summary>
    public bool Enabled { get; set; }
    /// <summary>
    /// 当前分表策略名称，固定返回 Monthly 表示按月分表存储领域事件（如登录、MQTT 发布等事件）。
    /// </summary>
    public string Strategy { get; set; } = "Monthly";
    /// <summary>
    /// 当前服务器时间对应的月份领域事件表名（如 SysDomainEvent_yyyyMM），新产生的事件会写入该表。
    /// </summary>
    public string CurrentTable { get; set; } = string.Empty;
    /// <summary>
    /// 数据库中已存在的全部领域事件月度分表名称列表，供分表运维、数据分布排查及跨表查询使用。
    /// </summary>
    public List<string> Tables { get; set; } = [];
}

#region 插件市场

/// <summary>
/// 插件市场列表分页查询条件（GET api/system/plugin-market）。继承 PagedQuery 的分页与 Keyword 能力（关键字模糊匹配插件名称、编码或描述），并可按分类筛选；市场条目在查询前会自动同步内置市场数据。
/// </summary>
public class PluginMarketQuery : PagedQuery
{
    /// <summary>
    /// 按插件分类名称精确筛选（如“协同办公”“第三方集成”“企业集成”“数据报表”“消息集成”“数据可视化”），服务端去除首尾空白；为空时返回全部启用分类条目。
    /// </summary>
    public string? Category { get; set; }
}

/// <summary>
/// 插件市场条目响应模型，用于插件市场列表（GET api/system/plugin-market）、安装/升级结果回显。描述市场插件的基线/最新版本与当前租户的安装状态、版本及是否有可用更新。
/// </summary>
public class PluginMarketItemDto
{
    /// <summary>
    /// 插件唯一编码，小写字母、数字与短横线，市场条目的业务标识；安装时作为 SysPlugin.Code 并用于插件接口路径参数。
    /// </summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>
    /// 插件显示名称。
    /// </summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>
    /// 插件所属分类名称，用于市场页面分组与筛选。
    /// </summary>
    public string Category { get; set; } = string.Empty;
    /// <summary>
    /// 插件作者/提供方名称，默认 LunarXanadu。
    /// </summary>
    public string Author { get; set; } = "LunarXanadu";
    /// <summary>
    /// 插件功能描述，可为空。
    /// </summary>
    public string? Description { get; set; }
    /// <summary>
    /// 插件基线版本（初始安装版本），首次从市场安装时写入 SysPlugin.Version 的基线版本号。
    /// </summary>
    public string BaselineVersion { get; set; } = "1.0.0";
    /// <summary>
    /// 插件在市场上的最新版本号；已安装版本与之不同时提示可升级。
    /// </summary>
    public string LatestVersion { get; set; } = "1.0.0";
    /// <summary>
    /// 最新版本的变更日志/更新说明，升级时用于写入版本记录的 Changelog。
    /// </summary>
    public string? Changelog { get; set; }
    /// <summary>
    /// 当前租户是否已安装该插件（存在未删除的 SysPlugin 记录）。
    /// </summary>
    public bool Installed { get; set; }
    /// <summary>
    /// 已安装插件是否启用；未安装时为 false。
    /// </summary>
    public bool Enabled { get; set; }
    /// <summary>
    /// 当前已安装的插件版本号，未安装时为 null。
    /// </summary>
    public string? InstalledVersion { get; set; }
    /// <summary>
    /// 是否存在可用更新：已安装且 InstalledVersion（SysPlugin.Version）与 LatestVersion 不相等时为 true。
    /// </summary>
    public bool UpdateAvailable { get; set; }
}

/// <summary>
/// 插件版本历史记录响应模型（GET api/system/plugin-market/{code}/versions），按编号倒序返回该插件每次安装/升级产生的版本记录与当前生效版本标记。
/// </summary>
public class PluginVersionDto
{
    /// <summary>
    /// 插件版本记录主键编号（SysPluginVersion.Id）。
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// 所属插件编码（SysPluginVersion.PluginCode）。
    /// </summary>
    public string PluginCode { get; set; } = string.Empty;
    /// <summary>
    /// 该记录的版本号，格式通常为 x.y.z。
    /// </summary>
    public string Version { get; set; } = string.Empty;
    /// <summary>
    /// 该版本的变更说明：市场安装时记录“从插件市场安装（基线版本 ...）”等说明，升级时记录市场 Changelog。
    /// </summary>
    public string? Changelog { get; set; }
    /// <summary>
    /// 是否当前生效版本：true 表示当前 SysPlugin.Version 对应的版本记录，升级或卸载时旧记录的该标记会被清零。
    /// </summary>
    public bool IsCurrent { get; set; }
    /// <summary>
    /// 创建该版本记录的操作人账号（安装/升级操作人）。
    /// </summary>
    public string CreateBy { get; set; } = string.Empty;
    /// <summary>
    /// 版本记录创建时间，由服务端写入。
    /// </summary>
    public DateTime CreateTime { get; set; }
}

#endregion
