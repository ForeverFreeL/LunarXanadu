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
