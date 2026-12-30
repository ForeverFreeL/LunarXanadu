// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Common/PlatformSettings.cs（核心领域模型、DTO、通用配置与抽象接口）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
namespace LunarXanadu.Core.Common;

/// <summary>
/// CacheSettings：配置项/扩展定义（src/backend/LunarXanadu.Core/Common/PlatformSettings.cs）
/// </summary>
public class CacheSettings
{
    /// <summary>Memory 或 Redis。</summary>
    public string Provider { get; set; } = "Memory";
    /// <summary>
    /// DefaultExpirationSeconds 属性：DefaultExpirationSeconds
    /// </summary>
    public int DefaultExpirationSeconds { get; set; } = 600;
    /// <summary>
    /// InstanceName 属性：实例名称
    /// </summary>
    public string InstanceName { get; set; } = "LunarXanadu:";
    /// <summary>
    /// RedisConfiguration 属性：Redis Configuration
    /// </summary>
    public string RedisConfiguration { get; set; } = "localhost:6379";
}

/// <summary>
/// RemoteHttpSettings：配置项/扩展定义（src/backend/LunarXanadu.Core/Common/PlatformSettings.cs）
/// </summary>
public class RemoteHttpSettings
{
    /// <summary>
    /// BaseAddress 属性：基础地址
    /// </summary>
    public string BaseAddress { get; set; } = "http://localhost:5080/";
    /// <summary>
    /// TimeoutSeconds 属性：TimeoutSeconds
    /// </summary>
    public int TimeoutSeconds { get; set; } = 10;
    /// <summary>
    /// AllowedHosts 属性：AllowedHosts
    /// </summary>
    public string[] AllowedHosts { get; set; } = ["localhost", "127.0.0.1"];
}

/// <summary>
/// SnowflakeSettings：配置项/扩展定义（src/backend/LunarXanadu.Core/Common/PlatformSettings.cs）
/// </summary>
public class SnowflakeSettings
{
    /// <summary>
    /// WorkerId 属性：Worker 编号
    /// </summary>
    public int WorkerId { get; set; } = 1;
    /// <summary>
    /// DatacenterId 属性：Datacenter 编号
    /// </summary>
    public int DatacenterId { get; set; } = 1;
    /// <summary>
    /// EpochUtc 属性：EpochUtc
    /// </summary>
    public DateTime EpochUtc { get; set; } = new(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);
}

/// <summary>
/// CodeGenSettings：配置项/扩展定义（src/backend/LunarXanadu.Core/Common/PlatformSettings.cs）
/// </summary>
public class CodeGenSettings
{
    /// <summary>
    /// WriteFiles 属性：写入文件
    /// </summary>
    public bool WriteFiles { get; set; } = true;
    /// <summary>
    /// OutputPath 属性：Output 路径
    /// </summary>
    public string OutputPath { get; set; } = "Data/generated";
}

/// <summary>
/// EmailSettings：配置项/扩展定义（src/backend/LunarXanadu.Core/Common/PlatformSettings.cs）
/// </summary>
public class EmailSettings
{
    /// <summary>Log：记录日志模拟发送；Smtp：通过 SMTP 发送。</summary>
    public string Mode { get; set; } = "Log";
    /// <summary>
    /// Host 属性：主机
    /// </summary>
    public string Host { get; set; } = string.Empty;
    /// <summary>
    /// Port 属性：端口
    /// </summary>
    public int Port { get; set; } = 25;
    /// <summary>
    /// UseSsl 属性：使用 SSL
    /// </summary>
    public bool UseSsl { get; set; }
    /// <summary>
    /// UserName 属性：用户名称
    /// </summary>
    public string? UserName { get; set; }
    /// <summary>
    /// Password 属性：密码
    /// </summary>
    public string? Password { get; set; }
    /// <summary>
    /// FromAddress 属性：从地址
    /// </summary>
    public string FromAddress { get; set; } = "noreply@lunaryxanadu.local";
    /// <summary>
    /// FromName 属性：从名称
    /// </summary>
    public string FromName { get; set; } = "LunarXanadu";
    /// <summary>
    /// TimeoutSeconds 属性：TimeoutSeconds
    /// </summary>
    public int TimeoutSeconds { get; set; } = 10;
}

/// <summary>
/// LogArchiveSettings：配置项/扩展定义（src/backend/LunarXanadu.Core/Common/PlatformSettings.cs）
/// </summary>
public class LogArchiveSettings
{
    /// <summary>
    /// OutputPath 属性：Output 路径
    /// </summary>
    public string OutputPath { get; set; } = "Data/archives";
}

/// <summary>
/// BackupSettings：配置项/扩展定义（src/backend/LunarXanadu.Core/Common/PlatformSettings.cs）
/// </summary>
public class BackupSettings
{
    /// <summary>
    /// OutputPath 属性：Output 路径
    /// </summary>
    public string OutputPath { get; set; } = "Data/backups";
}

/// <summary>
/// RabbitMqSettings：配置项/扩展定义（src/backend/LunarXanadu.Core/Common/PlatformSettings.cs）
/// </summary>
public class RabbitMqSettings
{
    /// <summary>
    /// Enabled 属性：已启用
    /// </summary>
    public bool Enabled { get; set; }
    /// <summary>
    /// Host 属性：主机
    /// </summary>
    public string Host { get; set; } = "localhost";
    /// <summary>
    /// Port 属性：端口
    /// </summary>
    public int Port { get; set; } = 5672;
    /// <summary>
    /// UserName 属性：用户名称
    /// </summary>
    public string UserName { get; set; } = "guest";
    /// <summary>
    /// Password 属性：密码
    /// </summary>
    public string Password { get; set; } = "guest";
    /// <summary>
    /// VirtualHost 属性：Virtual 主机
    /// </summary>
    public string VirtualHost { get; set; } = "/";
    /// <summary>
    /// Exchange 属性：Exchange
    /// </summary>
    public string Exchange { get; set; } = "lunarxanadu.events";
    /// <summary>
    /// Queue 属性：队列
    /// </summary>
    public string Queue { get; set; } = "lunarxanadu.events";
}

/// <summary>
/// ElasticsearchSettings：配置项/扩展定义（src/backend/LunarXanadu.Core/Common/PlatformSettings.cs）
/// </summary>
public class ElasticsearchSettings
{
    /// <summary>
    /// Enabled 属性：已启用
    /// </summary>
    public bool Enabled { get; set; }
    /// <summary>
    /// Url 属性：链接
    /// </summary>
    public string Url { get; set; } = "http://localhost:9200";
    /// <summary>
    /// Index 属性：Index
    /// </summary>
    public string Index { get; set; } = "lunarxanadu-logs";
    /// <summary>
    /// UserName 属性：用户名称
    /// </summary>
    public string? UserName { get; set; }
    /// <summary>
    /// Password 属性：密码
    /// </summary>
    public string? Password { get; set; }
    /// <summary>
    /// ApiKey 属性：接口密钥
    /// </summary>
    public string? ApiKey { get; set; }
}
