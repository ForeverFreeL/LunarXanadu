// ------------------------------------------------------------
// 文件说明：平台基础设施配置模型（Core 通用层）。
// 主要职责：绑定 Cache、RemoteHttp、Snowflake、CodeGen、Email、LogArchive、Backup、RabbitMQ 与 Elasticsearch 等配置节，
//           为缓存、远程请求、分布式 ID、代码生成、邮件、归档备份及消息/搜索集成组件提供统一强类型配置。
// ------------------------------------------------------------
namespace LunarXanadu.Core.Common;

/// <summary>
/// 缓存配置（Cache 配置节）。
/// 供应用启动时选择内存或 Redis 缓存实现，并控制未指定 TTL 时的默认过期秒数、键前缀隔离与 Redis 连接参数。
/// </summary>
public class CacheSettings
{
    /// <summary>
    /// 缓存后端类型：Memory 使用进程内 ConcurrentDictionary（单实例/开发默认），Redis 使用 StackExchange.Redis 分布式缓存（多实例共享）；比较通常忽略大小写。
    /// </summary>
    public string Provider { get; set; } = "Memory";

    /// <summary>
    /// 写入缓存未显式指定过期时间时的默认 TTL，单位秒，默认 600（10 分钟）；实现会对该值做至少 1 秒保护。
    /// </summary>
    public int DefaultExpirationSeconds { get; set; } = 600;

    /// <summary>
    /// 缓存键统一前缀，默认 LunarXanadu:；内存与 Redis 实现都会自动拼接到业务键前，用于多应用共用缓存实例时的命名空间隔离。
    /// </summary>
    public string InstanceName { get; set; } = "LunarXanadu:";

    /// <summary>
    /// Redis 连接字符串（StackExchange.Redis 格式，可包含地址、端口、密码、数据库等选项），默认 localhost:6379；仅 Provider 为 Redis 时使用。
    /// </summary>
    public string RedisConfiguration { get; set; } = "localhost:6379";
}

/// <summary>
/// 受控远程 HTTP 客户端配置（RemoteHttp 配置节）。
/// 限定远程请求的根地址与允许访问的目标主机白名单以降低 SSRF 风险，并控制单次请求超时时间。
/// </summary>
public class RemoteHttpSettings
{
    /// <summary>
    /// 远程请求的根地址，默认 http://localhost:5080/；必须为合法绝对 URI，远程调用只接受基于该地址解析的相对路径。
    /// </summary>
    public string BaseAddress { get; set; } = "http://localhost:5080/";

    /// <summary>
    /// 单次远程 HTTP 请求的超时时间，单位秒，默认 10；应用启动注册客户端时钳制在 1-120 秒，超时会被转换为失败结果（StatusCode 为 504）。
    /// </summary>
    public int TimeoutSeconds { get; set; } = 10;

    /// <summary>
    /// 允许访问的目标主机名或地址白名单，默认 localhost 与 127.0.0.1；请求解析出的最终主机必须命中该列表，否则抛出业务异常；空数组表示不限制主机。
    /// </summary>
    public string[] AllowedHosts { get; set; } = ["localhost", "127.0.0.1"];
}

/// <summary>
/// 雪花 ID 生成器节点配置（Snowflake 配置节）。
/// WorkerId 与 DatacenterId 组合在集群内必须唯一，否则不同实例可能生成相同 ID；EpochUtc 决定 41 位毫秒时间戳的起始纪元。
/// </summary>
public class SnowflakeSettings
{
    /// <summary>
    /// 工作节点编号，5 位取值范围 0-31，默认 1；同一数据中心内每个应用实例必须分配不同的 WorkerId。
    /// </summary>
    public int WorkerId { get; set; } = 1;

    /// <summary>
    /// 数据中心编号，5 位取值范围 0-31，默认 1；多机房或多部署区域应分配不同编号，并与 WorkerId 共同构成 10 位节点标识。
    /// </summary>
    public int DatacenterId { get; set; } = 1;

    /// <summary>
    /// 雪花时间戳起始纪元（UTC），默认 2024-01-01 00:00:00 UTC；必须早于进程启动时间，纪元越晚可用的 41 位毫秒时间跨度越短。
    /// </summary>
    public DateTime EpochUtc { get; set; } = new(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);
}

/// <summary>
/// 代码生成器配置（CodeGen 配置节）。
/// 控制代码生成结果是否实际写入磁盘，以及生成文件输出到哪个目录；供代码生成服务读取和使用。
/// </summary>
public class CodeGenSettings
{
    /// <summary>
    /// 是否将生成的实体、服务、控制器、前端页面等代码实际写入磁盘，默认 true；设为 false 时仅预览/返回生成内容而不落盘。
    /// </summary>
    public bool WriteFiles { get; set; } = true;

    /// <summary>
    /// 生成代码写入的项目根目录，默认 ../../..（相对后端项目目录指向仓库根目录，使生成文件进入真实项目源码目录并参与编译）；
    /// 相对路径在应用启动时基于内容根目录解析为绝对路径，独立部署时建议配置绝对路径；开启 WriteFiles 时按源码相对路径写入该目录。
    /// </summary>
    public string OutputPath { get; set; } = "../../..";
}

/// <summary>
/// 邮件发送配置（Email 配置节）。
/// Mode 为 Log 时只记录日志模拟发送，为 Smtp 时使用主机、端口、SSL、账号密码与发件人信息通过 SMTP 真实投递；
/// 供邮件服务发送验证码、通知与测试邮件，并控制发送超时。
/// </summary>
public class EmailSettings
{
    /// <summary>
    /// 邮件发送模式：Log 仅写日志模拟发送（开发/测试默认）；Smtp 通过真实 SMTP 服务器投递；其他值按 Log 降级处理。
    /// </summary>
    public string Mode { get; set; } = "Log";

    /// <summary>
    /// SMTP 服务器主机名或 IP 地址；Mode 为 Smtp 时必填。
    /// </summary>
    public string Host { get; set; } = string.Empty;

    /// <summary>
    /// SMTP 服务器端口，默认 25；使用 SSL/TLS 时常见端口为 465 或 587，需与 UseSsl 配合配置。
    /// </summary>
    public int Port { get; set; } = 25;

    /// <summary>
    /// 是否启用 SSL/TLS 加密连接 SMTP 服务器，默认 false；为 true 时按安全连接方式发送邮件。
    /// </summary>
    public bool UseSsl { get; set; }

    /// <summary>
    /// SMTP 认证用户名，可为空（匿名中继或 IP 白名单场景）；配置密码时通常需同时配置用户名。
    /// </summary>
    public string? UserName { get; set; }

    /// <summary>
    /// SMTP 认证密码或邮箱授权码，与 UserName 配套使用；属于敏感凭据，应通过环境变量或密钥管理注入，避免提交到源码仓库。
    /// </summary>
    public string? Password { get; set; }

    /// <summary>
    /// 发件人邮箱地址，默认 noreply@lunaryxanadu.local；应为 SMTP 服务器允许使用的发件地址，否则邮件会被拒收。
    /// </summary>
    public string FromAddress { get; set; } = "noreply@lunaryxanadu.local";

    /// <summary>
    /// 发件人显示名称，默认 LunarXanadu；用于收件箱中展示邮件来源。
    /// </summary>
    public string FromName { get; set; } = "LunarXanadu";

    /// <summary>
    /// 单次邮件发送超时时间，单位秒，默认 10；邮件服务发送时钳制在 1-120 秒，SMTP 连接或发送超时会导致本次发送失败并记录日志。
    /// </summary>
    public int TimeoutSeconds { get; set; } = 10;
}

/// <summary>
/// 日志归档配置（LogArchive 配置节）。
/// 控制日志导出/归档文件的落地目录，供日志归档服务保存生成的归档文件。
/// </summary>
public class LogArchiveSettings
{
    /// <summary>
    /// 日志归档文件输出目录，默认 Data/archives；相对路径在应用启动时解析为基于内容根目录的绝对路径。
    /// </summary>
    public string OutputPath { get; set; } = "Data/archives";
}

/// <summary>
/// 数据库备份配置（Backup 配置节）。
/// 控制数据库备份文件的存放目录，供备份服务创建备份与执行恢复时读写文件。
/// </summary>
public class BackupSettings
{
    /// <summary>
    /// 数据库备份文件输出目录，默认 Data/backups；相对路径在应用启动时解析为基于内容根目录的绝对路径。
    /// </summary>
    public string OutputPath { get; set; } = "Data/backups";
}

/// <summary>
/// RabbitMQ 事件外发配置（RabbitMQ 配置节）。
/// Enabled 为 true 时领域事件会由事件发布器转发到指定虚拟主机、交换机与路由键，供跨系统消费；
/// 运行时也可被集成配置中心的 mq 分类配置覆盖，本类同时作为未配置时的回退值。
/// </summary>
public class RabbitMqSettings
{
    /// <summary>
    /// 是否启用 RabbitMQ 事件外发，默认 false；关闭时领域事件只做进程内落库与分发，不连接消息队列。
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// RabbitMQ 服务器主机名，默认 localhost。
    /// </summary>
    public string Host { get; set; } = "localhost";

    /// <summary>
    /// RabbitMQ AMQP 服务端口，默认 5672（TLS 常用 5671）。
    /// </summary>
    public int Port { get; set; } = 5672;

    /// <summary>
    /// RabbitMQ 登录用户名，默认 guest；默认账号仅适合本机开发，生产环境应创建独立账号。
    /// </summary>
    public string UserName { get; set; } = "guest";

    /// <summary>
    /// RabbitMQ 登录密码，默认 guest；敏感凭据，生产环境必须替换并通过安全配置注入。
    /// </summary>
    public string Password { get; set; } = "guest";

    /// <summary>
    /// RabbitMQ 虚拟主机路径，默认 /；用于在同一 Broker 内逻辑隔离不同环境的队列与交换机。
    /// </summary>
    public string VirtualHost { get; set; } = "/";

    /// <summary>
    /// 事件发布使用的交换机名称，默认 lunarxanadu.events。
    /// </summary>
    public string Exchange { get; set; } = "lunarxanadu.events";

    /// <summary>
    /// 事件发布使用的队列/路由键名称，默认 lunarxanadu.events；当前发布逻辑将其作为 routingKey 发送持久化 JSON 事件消息。
    /// </summary>
    public string Queue { get; set; } = "lunarxanadu.events";
}

/// <summary>
/// Elasticsearch 日志/搜索集成配置（Elasticsearch 配置节）。
/// Enabled 为 true 时可将领域事件或日志文档写入指定索引并执行搜索；运行时可由集成配置中心的 elasticsearch 分类覆盖，本类作为回退配置。
/// </summary>
public class ElasticsearchSettings
{
    /// <summary>
    /// 是否启用 Elasticsearch 集成，默认 false；未启用时索引写入与搜索接口直接跳过或返回未启用提示。
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Elasticsearch 服务根地址（包含协议、主机与端口，不含索引路径），默认 http://localhost:9200。
    /// </summary>
    public string Url { get; set; } = "http://localhost:9200";

    /// <summary>
    /// 日志/事件文档写入与查询使用的索引或别名，默认 lunarxanadu-logs。
    /// </summary>
    public string Index { get; set; } = "lunarxanadu-logs";

    /// <summary>
    /// Elasticsearch Basic 认证用户名，可为空；配置后与 Password 组合进行 Base64 认证，若同时配置 ApiKey 则优先使用 ApiKey。
    /// </summary>
    public string? UserName { get; set; }

    /// <summary>
    /// Elasticsearch Basic 认证密码，可为空；与 UserName 配套使用，属于敏感凭据。
    /// </summary>
    public string? Password { get; set; }

    /// <summary>
    /// Elasticsearch API Key，可为空；配置后通过 Authorization: ApiKey 请求头认证，优先级高于用户名密码。
    /// </summary>
    public string? ApiKey { get; set; }
}
