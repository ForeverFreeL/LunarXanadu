// ------------------------------------------------------------
// 文件说明：系统扩展能力管理 DTO 集合，供 ExtensionsController（路由 api/system/extensions）以及
//           TenantService、PluginService、IntegrationConfigService 使用。
// 内容分组：
//   1. 多租户与租户套餐（TenantQuery、TenantDto、SaveTenantRequest、TenantPackageDto、SaveTenantPackageRequest）；
//   2. 内置/外部插件列表与启停（PluginQuery、PluginDto、TogglePluginRequest）；
//   3. 文件存储、消息队列、Elasticsearch 集成配置维护（IntegrationQuery、IntegrationDto、SaveIntegrationRequest）。
// ------------------------------------------------------------
using System.ComponentModel.DataAnnotations;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Core.Dtos;

/// <summary>
/// 租户分页查询参数，对应 <c>GET api/system/extensions/tenants</c>。
/// 继承 PagedQuery 的分页字段，Keyword 可模糊匹配租户名称、编码或备注。
/// </summary>
public class TenantQuery : PagedQuery
{
    /// <summary>租户状态筛选，可选：1=启用，0=停用；为 null 时不按状态过滤。</summary>
    public int? Status { get; set; }
}
/// <summary>
/// 租户信息响应 DTO（SysTenant），用于租户分页列表、租户详情回显及创建/编辑后的信息展示。
/// 租户代表一个独立的业务组织，可绑定套餐限制可见菜单，也可配置独立的 SQLite 数据库文件。
/// </summary>
public class TenantDto
{
    /// <summary>租户主键编号（SysTenant.Id）。</summary>
    public long Id { get; set; }
    /// <summary>租户名称，最长 64 字符。</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>租户唯一编码，最长 64 字符；在未删除租户中唯一，同时用于生成独立数据库文件名。</summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>关联的租户套餐编号（SysTenantPackage.Id），未绑定套餐时为 null。</summary>
    public long? PackageId { get; set; }
    /// <summary>关联套餐的名称（服务端按 PackageId 关联未删除套餐回填），未绑定或套餐已删除时为 null。</summary>
    public string? PackageName { get; set; }
    /// <summary>租户状态：1=启用，0=停用。</summary>
    public int Status { get; set; }
    /// <summary>租户到期时间，为空表示不设置到期限制。</summary>
    public DateTime? ExpireTime { get; set; }
    /// <summary>租户备注说明，最长 256 字符，可为空。</summary>
    public string? Remark { get; set; }
    /// <summary>
    /// 是否已启用独立数据库：SQLite 以 DbPath 非空、其他数据库以加密连接串非空判定；为 true 时该租户登录后读写自己的独立数据库。
    /// </summary>
    public bool IndependentDatabase { get; set; }
    /// <summary>
    /// 独立数据库类型：Sqlite/MySql/PostgreSQL/SqlServer；未配置独立库时默认返回平台主库类型或空。
    /// </summary>
    public string? DatabaseType { get; set; }
    /// <summary>
    /// SQLite 独立数据库文件的相对路径（如 <c>Data/tenants/tenant_1_xxx.db</c>），非 SQLite 或共享库时为 null；
    /// 关闭独立数据库后此字段清空，但磁盘上的数据库文件仍会保留。
    /// </summary>
    public string? DatabasePath { get; set; }
    /// <summary>租户缓存模式：shared=平台共享缓存，dedicated=独立 Redis。</summary>
    public string RedisMode { get; set; } = "shared";
    /// <summary>是否已配置独立 Redis 连接（连接串加密保存，不返回前端）。</summary>
    public bool DedicatedRedis { get; set; }
    /// <summary>创建该租户的操作人账号，系统初始化数据时为 system。</summary>
    public string CreateBy { get; set; } = string.Empty;
    /// <summary>租户创建时间（服务器本地时间）。</summary>
    public DateTime CreateTime { get; set; }
}
/// <summary>
/// 新建或编辑租户请求体，对应 <c>POST api/system/extensions/tenants</c> 与
/// <c>PUT api/system/extensions/tenants/{id}</c>；服务端会 Trim 文本并校验未删除租户编码唯一。
/// </summary>
public class SaveTenantDatabaseRequest
{
    /// <summary>数据库类型：Sqlite、MySql、PostgreSQL、SqlServer（不区分大小写）。</summary>
    [Required(ErrorMessage = "数据库类型不能为空")]
    [StringLength(32)]
    public string DatabaseType { get; set; } = "Sqlite";

    /// <summary>数据库服务器地址；SQLite 忽略本字段。</summary>
    [StringLength(256)]
    public string? Host { get; set; }

    /// <summary>数据库端口；为空时使用各数据库默认端口（MySQL 3306、PostgreSQL 5432、SQL Server 1433）。</summary>
    public int? Port { get; set; }

    /// <summary>数据库名称；SQLite 忽略本字段。</summary>
    [StringLength(128)]
    public string? DatabaseName { get; set; }

    /// <summary>Schema 名称（PostgreSQL/SQL Server 可选，默认 public/dbo）。</summary>
    [StringLength(128)]
    public string? Schema { get; set; }

    /// <summary>数据库登录账号；SQLite 忽略本字段。</summary>
    [StringLength(128)]
    public string? Username { get; set; }

    /// <summary>数据库登录密码；仅写入时提交，服务端加密保存，任何接口均不返回明文。</summary>
    [StringLength(512)]
    public string? Password { get; set; }
}

/// <summary>
/// 租户级 Redis 缓存配置请求：shared 使用平台共享缓存（按租户前缀隔离），
/// dedicated 使用独立 Redis 连接串（服务端加密保存，不返回明文）。
/// </summary>
public class SaveTenantRedisRequest
{
    /// <summary>缓存模式：shared 或 dedicated（不区分大小写）。</summary>
    [Required(ErrorMessage = "缓存模式不能为空")]
    [StringLength(16)]
    public string RedisMode { get; set; } = "shared";

    /// <summary>独立 Redis 连接串，仅 dedicated 模式必填。</summary>
    [StringLength(1024)]
    public string? RedisConfiguration { get; set; }
}

/// <summary>
/// 租户 Redis 连接测试结果：展示测试成功标记、模式、耗时与失败原因，不修改配置。
/// </summary>
public class TenantRedisTestResultDto
{
    /// <summary>测试是否成功。</summary>
    public bool Success { get; set; }
    /// <summary>缓存模式 shared/dedicated。</summary>
    public string RedisMode { get; set; } = "shared";
    /// <summary>中文结果说明或失败原因。</summary>
    public string Message { get; set; } = string.Empty;
    /// <summary>测试耗时（毫秒）。</summary>
    public long ElapsedMs { get; set; }
}

/// <summary>
/// 租户独立数据库连接测试结果：用于前端配置表单点击“测试连接”后展示连通性与耗时，
/// 连接失败时返回成功标记为 false 并给出可读错误原因，不落库、不修改任何租户配置。
/// </summary>
public class TenantDatabaseTestResultDto
{
    /// <summary>连接是否成功。</summary>
    public bool Success { get; set; }
    /// <summary>数据库类型标识。</summary>
    public string DatabaseType { get; set; } = string.Empty;
    /// <summary>中文结果说明或连接失败原因。</summary>
    public string Message { get; set; } = string.Empty;
    /// <summary>测试耗时（毫秒）。</summary>
    public long ElapsedMs { get; set; }
}

public class SaveTenantRequest
{
    /// <summary>租户名称，必填，最长 64 字符。</summary>
    [Required] [StringLength(64)] public string Name { get; set; } = string.Empty;
    /// <summary>租户唯一编码，必填，最长 64 字符；未删除租户范围内不可重复，保存时会去除首尾空白。</summary>
    [Required] [StringLength(64)] public string Code { get; set; } = string.Empty;
    /// <summary>绑定的租户套餐编号，可为空；绑定后该租户可见菜单与权限受套餐菜单集合限制。</summary>
    public long? PackageId { get; set; }
    /// <summary>租户状态：0=停用，1=启用，取值限定 0-1，默认 1（启用）。</summary>
    [Range(0, 1)] public int Status { get; set; } = 1;
    /// <summary>租户到期时间，可为空；为空表示不限制到期时间。</summary>
    public DateTime? ExpireTime { get; set; }
    /// <summary>租户备注，可选，最长 256 字符。</summary>
    [StringLength(256)] public string? Remark { get; set; }
}
/// <summary>
/// 租户套餐信息响应 DTO（SysTenantPackage），用于 <c>GET api/system/extensions/packages</c>
/// 返回全部未删除套餐，供租户绑定套餐时选择以及套餐编辑回显。
/// </summary>
public class TenantPackageDto
{
    /// <summary>套餐主键编号。</summary>
    public long Id { get; set; }
    /// <summary>套餐名称，最长 64 字符。</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>套餐唯一编码，最长 64 字符；未删除套餐范围内唯一。</summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>套餐功能描述，可选，最长 256 字符。</summary>
    public string? Description { get; set; }
    /// <summary>
    /// 套餐允许访问的菜单编号集合；服务端将实体中以逗号分隔存储的 MenuIds 解析为列表返回（仅保留大于 0 的编号）。
    /// 租户绑定该套餐后，其用户可见菜单和权限会被限制在此集合范围内。
    /// </summary>
    public List<long> MenuIds { get; set; } = [];
    /// <summary>套餐状态：1=启用，0=停用。</summary>
    public int Status { get; set; }
    /// <summary>套餐创建时间。</summary>
    public DateTime CreateTime { get; set; }
}
/// <summary>
/// 新建或编辑租户套餐请求体，对应 <c>POST api/system/extensions/packages</c> 与
/// <c>PUT api/system/extensions/packages/{id}</c>；未删除套餐中编码唯一，保存后会话权限缓存会失效。
/// </summary>
public class SaveTenantPackageRequest
{
    /// <summary>套餐名称，必填，最长 64 字符。</summary>
    [Required] [StringLength(64)] public string Name { get; set; } = string.Empty;
    /// <summary>套餐唯一编码，必填，最长 64 字符；未删除套餐范围内不可重复。</summary>
    [Required] [StringLength(64)] public string Code { get; set; } = string.Empty;
    /// <summary>套餐描述，可选，最长 256 字符。</summary>
    [StringLength(256)] public string? Description { get; set; }
    /// <summary>
    /// 套餐包含的菜单编号集合；服务端会过滤掉小于等于 0 的编号并去重，再以逗号拼接存入数据库。
    /// </summary>
    public List<long> MenuIds { get; set; } = [];
    /// <summary>套餐状态：0=停用，1=启用，取值限定 0-1，默认 1（启用）。</summary>
    [Range(0, 1)] public int Status { get; set; } = 1;
}
/// <summary>
/// 插件列表查询参数，对应 <c>GET api/system/extensions/plugins</c>。
/// 当前接口会先同步系统内置插件，再一次性返回全部未删除插件，PagedQuery 的分页与 Keyword 暂未参与过滤。
/// </summary>
public class PluginQuery : PagedQuery { }
/// <summary>
/// 插件信息响应 DTO（SysPlugin），展示系统内置插件或外部插件包的元数据与当前启停状态。
/// 内置插件覆盖实时通信、定时任务、邮件服务、IP 归属地、备份、微信、支付宝、MQTT、打印模板、
/// 金蝶 K3Cloud、ReZero 报表与数据大屏等扩展能力。
/// </summary>
public class PluginDto
{
    /// <summary>插件主键编号（SysPlugin.Id）。</summary>
    public long Id { get; set; }
    /// <summary>
    /// 插件唯一编码，如 realtime、jobs、email、ip-location、backup、wechat、alipay、mqtt、print、k3cloud、rezero、screen。
    /// </summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>插件中文显示名称。</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>插件版本号（语义化版本格式，如 1.0.0、3.4.0）。</summary>
    public string Version { get; set; } = string.Empty;
    /// <summary>插件功能说明，可为空，最长 256 字符。</summary>
    public string? Description { get; set; }
    /// <summary>是否启用：true=启用，对应功能在运行时可用；false=停用，对应功能被下线。</summary>
    public bool Enabled { get; set; }
}
/// <summary>
/// 切换插件启用状态请求体，对应 <c>POST api/system/extensions/plugins/{id}/toggle</c>；
/// 服务端持久化 Enabled 并同步通知 PluginRuntimeService 更新内存中的运行时状态。
/// </summary>
public class TogglePluginRequest
{
    /// <summary>目标启用状态：true=启用（默认），false=停用。</summary>
    public bool Enabled { get; set; } = true;
}
/// <summary>
/// 集成配置分页查询参数，对应 <c>GET api/system/extensions/integrations</c>。
/// 继承 PagedQuery 的分页字段，Keyword 可模糊匹配配置名称、提供方或备注。
/// </summary>
public class IntegrationQuery : PagedQuery
{
    /// <summary>配置分类精确筛选，可选：storage=文件存储，mq=消息队列，elasticsearch=检索服务。</summary>
    public string? Category { get; set; }
    /// <summary>配置状态筛选，可选：1=启用，0=停用。</summary>
    public int? Status { get; set; }
}
/// <summary>
/// 集成配置响应 DTO（SysIntegrationConfig），用于集成配置分页列表展示及运行时按分类读取当前激活配置。
/// 同一分类下最多只有一个启用配置，新建/编辑启用状态时会自动停用同分类其它配置。
/// </summary>
public class IntegrationDto
{
    /// <summary>配置主键编号。</summary>
    public long Id { get; set; }
    /// <summary>配置名称，最长 64 字符。</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>配置分类：storage=文件存储，mq=消息队列，elasticsearch=检索服务。</summary>
    public string Category { get; set; } = string.Empty;
    /// <summary>提供方标识（如 local、minio、rabbitmq、elasticsearch 等），最长 64 字符。</summary>
    public string Provider { get; set; } = string.Empty;
    /// <summary>配置内容 JSON 字符串，默认 <c>"{}"</c>，最长 4000 字符；服务端保存前校验必须为合法 JSON。</summary>
    public string ConfigJson { get; set; } = "{}";
    /// <summary>配置状态：1=启用（分类内激活配置），0=停用。</summary>
    public int Status { get; set; }
    /// <summary>配置备注，可选，最长 256 字符。</summary>
    public string? Remark { get; set; }
    /// <summary>创建配置的操作人账号。</summary>
    public string CreateBy { get; set; } = string.Empty;
    /// <summary>配置创建时间。</summary>
    public DateTime CreateTime { get; set; }
}
/// <summary>
/// 新建或编辑集成配置请求体，对应 <c>POST api/system/extensions/integrations</c> 与
/// <c>PUT api/system/extensions/integrations/{id}</c>；服务端会校验分类合法性与配置 JSON 可解析，
/// 并在状态为启用时自动停用同分类其它启用配置以保证激活唯一。
/// </summary>
public class SaveIntegrationRequest
{
    /// <summary>集成配置名称，必填，最长 64 字符。</summary>
    [Required] [StringLength(64)] public string Name { get; set; } = string.Empty;
    /// <summary>
    /// 配置分类，必填，最长 32 字符，默认 <c>"storage"</c>；仅支持 storage（文件存储）、mq（消息队列）、
    /// elasticsearch（检索服务）三种取值（忽略大小写，保存时统一转小写）。
    /// </summary>
    [Required] [StringLength(32)] public string Category { get; set; } = "storage";
    /// <summary>提供方标识，必填，最长 64 字符（如 local、minio、rabbitmq、elasticsearch）。</summary>
    [Required] [StringLength(64)] public string Provider { get; set; } = string.Empty;
    /// <summary>配置内容 JSON，必填，最长 4000 字符，默认 <c>"{}"</c>；必须可被 System.Text.Json 解析，否则报业务异常。</summary>
    [Required] [StringLength(4000)] public string ConfigJson { get; set; } = "{}";
    /// <summary>配置状态：0=停用，1=启用，取值限定 0-1，默认 1；启用时自动停用同分类下其他配置。</summary>
    [Range(0, 1)] public int Status { get; set; } = 1;
    /// <summary>配置备注，可选，最长 256 字符。</summary>
    [StringLength(256)] public string? Remark { get; set; }
}
