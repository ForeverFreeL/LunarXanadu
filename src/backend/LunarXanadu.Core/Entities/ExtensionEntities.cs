// ------------------------------------------------------------
// 文件说明：核心实体——租户与扩展管理相关数据表模型（GlobalEntityBase、租户套餐、租户、插件、集成配置）。
// 主要职责：为多租户划分、套餐菜单授权、插件注册与启停（内置/市场/外部包）、以及文件存储/消息队列/Elasticsearch 集成配置的动态读取提供持久化结构；
// 这些模型继承 GlobalEntityBase，属于平台级全局表，不参与 SqlSugar 按租户 ID 的全局查询过滤，并统一使用软删除标记。
// ------------------------------------------------------------
using SqlSugar;

namespace LunarXanadu.Core.Entities;

/// <summary>
/// 平台级全局实体的公共基类。提供自增主键、创建/更新审计信息与软删除标记，但不包含租户编号，因此不会被 SqlSugar 的全局租户过滤器自动筛选；适用于菜单、插件、API Key、数据库视图等跨租户共享的表。
/// </summary>
public abstract class GlobalEntityBase
{
    /// <summary>
    /// 数据库自增主键，用于在全局表中唯一标识记录以及建立跨表引用。
    /// </summary>
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }
    /// <summary>
    /// 创建该记录的操作账号或系统标识，未显式赋值时默认使用 system，用于审计追踪。
    /// </summary>
    [SugarColumn(ColumnName = "create_by", Length = 64, IsNullable = false)]
    public string CreateBy { get; set; } = "system";
    /// <summary>
    /// 记录首次创建时的本地时间，未赋值时默认取当前时间，用于列表排序与审计。
    /// </summary>
    [SugarColumn(ColumnName = "create_time", IsNullable = false)]
    public DateTime CreateTime { get; set; } = DateTime.Now;
    /// <summary>
    /// 最近一次修改记录的操作账号或系统标识；创建后尚未修改时为 null。
    /// </summary>
    [SugarColumn(ColumnName = "update_by", Length = 64, IsNullable = true)]
    public string? UpdateBy { get; set; }
    /// <summary>
    /// 最近一次修改记录的本地时间；创建后尚未修改时为 null。
    /// </summary>
    [SugarColumn(ColumnName = "update_time", IsNullable = true)]
    public DateTime? UpdateTime { get; set; }
    /// <summary>
    /// 逻辑删除标记：false 表示有效记录，true 表示已软删除；业务查询需显式过滤该字段。
    /// </summary>
    [SugarColumn(ColumnName = "is_deleted", IsNullable = false)]
    public bool IsDeleted { get; set; }
}

/// <summary>
/// 租户套餐（sys_tenant_package）。套餐定义一组可供租户使用的菜单权限范围；租户绑定套餐后，其最终权限会被限制在套餐 MenuIds 与角色已授权菜单的交集内，套餐被租户引用时禁止删除。
/// </summary>
[SugarTable("sys_tenant_package")]
public class SysTenantPackage : GlobalEntityBase
{
    /// <summary>
    /// 套餐显示名称，用于管理端列表展示以及租户绑定套餐时的候选项名称。
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 套餐业务编码，在未删除套餐中唯一；新增与更新时由服务层校验重复。
    /// </summary>
    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 套餐说明文字，用于描述套餐包含的功能或适用租户类型，可为空，最长 256 字符。
    /// </summary>
    [SugarColumn(ColumnName = "description", Length = 256, IsNullable = true)]
    public string? Description { get; set; }

    /// <summary>
    /// 该套餐允许使用的菜单 ID 列表，以英文逗号分隔的正整数序列存储（如 1,2,5）；解析时会忽略非法项，并沿 SysMenu.ParentId 自动补齐祖先目录，为空表示未授予任何菜单。
    /// </summary>
    [SugarColumn(ColumnName = "menu_ids", Length = 2000, IsNullable = true)]
    public string? MenuIds { get; set; }

    /// <summary>
    /// 套餐启用状态：1 启用、0 停用；只有未删除且启用的套餐才会参与当前租户的菜单范围计算。
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;
}

/// <summary>
/// 租户（sys_tenant）。代表一个独立业务租户，可绑定套餐限制菜单功能、设置到期时间，并通过 DbPath 选择共享库或独立 SQLite 数据库；租户 ID 大于 1、状态启用且 DbPath 非空时，运行时会切换到该租户的独立数据库文件。
/// </summary>
[SugarTable("sys_tenant")]
public class SysTenant : GlobalEntityBase
{
    /// <summary>
    /// 租户显示名称，用于平台管理端列表展示与租户切换场景。
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 租户业务编码，在未删除租户中唯一；创建和更新时校验重复，用于唯一识别与对接租户。
    /// </summary>
    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 绑定的租户套餐主键（SysTenantPackage.Id）；为 null 表示未绑定套餐，此时不按套餐限制菜单范围。
    /// </summary>
    [SugarColumn(ColumnName = "package_id", IsNullable = true)]
    public long? PackageId { get; set; }

    /// <summary>
    /// 租户启用状态：1 启用、0 停用；平台默认租户 ID 为 1，独立数据库切换仅对状态为 1 且配置了 DbPath 的非默认租户生效。
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    /// <summary>
    /// 租户的服务到期时间；为空表示长期有效，管理端据此展示服务期限并提示到期，具体拦截策略由平台业务使用该字段判断。
    /// </summary>
    [SugarColumn(ColumnName = "expire_time", IsNullable = true)]
    public DateTime? ExpireTime { get; set; }

    /// <summary>
    /// 租户备注信息，用于记录联系人、签约情况或其他补充说明，可为空。
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 256, IsNullable = true)]
    public string? Remark { get; set; }

    /// <summary>
    /// 独立数据库配置：SQLite 为相对项目根目录（或绝对路径）的数据库文件路径；为空表示使用共享库。非默认租户启用独立库时会按该路径打开独立 SQLite 连接。
    /// </summary>
    [SugarColumn(ColumnName = "db_path", Length = 512, IsNullable = true)]
    public string? DbPath { get; set; }

    /// <summary>
    /// 租户独立数据库类型：Sqlite/MySql/PostgreSQL/SqlServer；为空时按主库配置类型兼容旧数据。
    /// </summary>
    [SugarColumn(ColumnName = "db_type", Length = 32, IsNullable = true)]
    public string? DbType { get; set; }

    /// <summary>
    /// 非 SQLite 租户独立数据库的加密连接串（由各平台密钥派生 AES-GCM 加密），禁止保存或返回明文密码。
    /// </summary>
    [SugarColumn(ColumnName = "db_connection", IsNullable = true)]
    public string? DbConnection { get; set; }

    /// <summary>
    /// 租户缓存模式：shared=使用平台共享缓存（默认，按租户键前缀隔离）；dedicated=使用独立 Redis 连接。
    /// </summary>
    [SugarColumn(ColumnName = "redis_mode", Length = 16, IsNullable = true)]
    public string? RedisMode { get; set; }

    /// <summary>
    /// 租户独立 Redis 连接串（AES-GCM 加密保存，不返回前端）；redis_mode=dedicated 时使用。
    /// </summary>
    [SugarColumn(ColumnName = "redis_connection", IsNullable = true)]
    public string? RedisConnection { get; set; }
}

/// <summary>
/// 插件注册表（sys_plugin）。记录内置插件、插件市场安装的扩展及外部插件包；保存插件编码、版本、启停状态，并为外部包保存相对目录与入口类型，供运行时加载程序集和版本历史关联。
/// </summary>
[SugarTable("sys_plugin")]
public class SysPlugin : GlobalEntityBase
{
    /// <summary>
    /// 插件唯一编码（如 realtime、jobs、market 目录项编码），作为插件标识、版本历史与市场目录的关联键。
    /// </summary>
    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 插件显示名称，用于插件管理列表与市场安装时同步展示。
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 128, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 当前已安装或生效的插件版本号，默认 1.0.0；市场安装写入基线版本，升级时更新为最新版本。
    /// </summary>
    [SugarColumn(ColumnName = "version", Length = 32, IsNullable = false)]
    public string Version { get; set; } = "1.0.0";

    /// <summary>
    /// 插件功能说明文字，描述插件提供的业务能力，可为空，最长 256 字符。
    /// </summary>
    [SugarColumn(ColumnName = "description", Length = 256, IsNullable = true)]
    public string? Description { get; set; }

    /// <summary>
    /// 插件启停开关：true 表示启用并允许运行时加载/生效，false 表示停用；切换后会通知插件运行时加载或卸载对应插件。
    /// </summary>
    [SugarColumn(ColumnName = "enabled", IsNullable = false)]
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// 外部插件包存放的相对路径（相对配置项 Plugins:RootPath 指定的根目录）；为空表示内置插件或市场插件，没有可加载的外部程序集包。
    /// </summary>
    [SugarColumn(ColumnName = "package_path", Length = 512, IsNullable = true)]
    public string? PackagePath { get; set; }

    /// <summary>
    /// 外部插件程序集中的入口类型全名（命名空间加类型名），运行时据此反射定位 ILunarPlugin 实现；仅外部包插件需要填写，导入时校验命名格式。
    /// </summary>
    [SugarColumn(ColumnName = "entry_type", Length = 256, IsNullable = true)]
    public string? EntryType { get; set; }

    /// <summary>
    /// 插件来源标识，约定取值：builtin 表示内置、market 表示插件市场、package 表示外部上传包；运行时卸载逻辑仅允许处理 Source 为 package 的插件，未填写时按内置/历史记录兼容。
    /// </summary>
    [SugarColumn(ColumnName = "source", Length = 32, IsNullable = true)]
    public string? Source { get; set; }
}

/// <summary>
/// 集成配置（sys_integration_config）。按分类保存运行时基础设施的连接参数（storage、mq、elasticsearch），同一分类仅保留一条启用配置；保存启用项时会把同分类其他项置为停用，运行时动态读取并热切换。
/// </summary>
[SugarTable("sys_integration_config")]
public class SysIntegrationConfig : GlobalEntityBase
{
    /// <summary>
    /// 配置方案名称，用于管理端区分不同环境或提供方（如本地存储、MinIO、生产 RabbitMQ）。
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 配置分类，仅支持小写取值：storage 文件存储、mq 消息队列（RabbitMQ）、elasticsearch 搜索与日志索引；保存时由服务层校验合法性。
    /// </summary>
    [SugarColumn(ColumnName = "category", Length = 32, IsNullable = false)]
    public string Category { get; set; } = "storage";

    /// <summary>
    /// 具体提供方标识，如 storage 分类下的 local 或 minio、mq 分类下的 rabbitmq；实际解析时 ConfigJson 中的 provider 字段可覆盖该值。
    /// </summary>
    [SugarColumn(ColumnName = "provider", Length = 64, IsNullable = false)]
    public string Provider { get; set; } = "local";

    /// <summary>
    /// 提供方连接参数的 JSON 字符串，必须为合法 JSON。storage 可含 provider、endpoint、accessKey、secretKey、bucket、useSsl；mq 可含 host、port、userName、password、virtualHost、exchange、queue；elasticsearch 可含 url、index、userName、password、apiKey。
    /// </summary>
    [SugarColumn(ColumnName = "config_json", Length = 4000, IsNullable = false)]
    public string ConfigJson { get; set; } = "{}";

    /// <summary>
    /// 配置启用状态：1 启用、0 停用；同一 Category 下仅最近保存的一条启用配置生效，读取运行时配置时取启用项。
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    /// <summary>
    /// 配置备注，用于记录用途、部署环境或维护说明，可为空。
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 256, IsNullable = true)]
    public string? Remark { get; set; }
}
