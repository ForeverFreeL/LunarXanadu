namespace LunarXanadu.Core.Common;

public class CacheSettings
{
    /// <summary>Memory 或 Redis。</summary>
    public string Provider { get; set; } = "Memory";
    public int DefaultExpirationSeconds { get; set; } = 600;
    public string InstanceName { get; set; } = "LunarXanadu:";
    public string RedisConfiguration { get; set; } = "localhost:6379";
}

public class RemoteHttpSettings
{
    public string BaseAddress { get; set; } = "http://localhost:5080/";
    public int TimeoutSeconds { get; set; } = 10;
    public string[] AllowedHosts { get; set; } = ["localhost", "127.0.0.1"];
}

public class SnowflakeSettings
{
    public int WorkerId { get; set; } = 1;
    public int DatacenterId { get; set; } = 1;
    public DateTime EpochUtc { get; set; } = new(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);
}

public class CodeGenSettings
{
    public bool WriteFiles { get; set; } = true;
    public string OutputPath { get; set; } = "Data/generated";
}

public class EmailSettings
{
    /// <summary>Log：记录日志模拟发送；Smtp：通过 SMTP 发送。</summary>
    public string Mode { get; set; } = "Log";
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 25;
    public bool UseSsl { get; set; }
    public string? UserName { get; set; }
    public string? Password { get; set; }
    public string FromAddress { get; set; } = "noreply@lunaryxanadu.local";
    public string FromName { get; set; } = "LunarXanadu";
    public int TimeoutSeconds { get; set; } = 10;
}

public class LogArchiveSettings
{
    public string OutputPath { get; set; } = "Data/archives";
}

public class BackupSettings
{
    public string OutputPath { get; set; } = "Data/backups";
}

public class RabbitMqSettings
{
    public bool Enabled { get; set; }
    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 5672;
    public string UserName { get; set; } = "guest";
    public string Password { get; set; } = "guest";
    public string VirtualHost { get; set; } = "/";
    public string Exchange { get; set; } = "lunarxanadu.events";
    public string Queue { get; set; } = "lunarxanadu.events";
}

public class ElasticsearchSettings
{
    public bool Enabled { get; set; }
    public string Url { get; set; } = "http://localhost:9200";
    public string Index { get; set; } = "lunarxanadu-logs";
    public string? UserName { get; set; }
    public string? Password { get; set; }
    public string? ApiKey { get; set; }
}
