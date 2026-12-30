using SqlSugar;

namespace LunarXanadu.Core.Entities;

/// <summary>开放平台 API Key（不参与租户全局过滤，由中间件手动按 Key 绑定租户）。</summary>
[SugarTable("sys_api_key")]
public class SysApiKey : GlobalEntityBase
{
    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "access_key", Length = 64, IsNullable = false)]
    public string AccessKey { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "secret_key", Length = 128, IsNullable = false)]
    public string SecretKey { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "tenant_id", IsNullable = false)]
    public long TenantId { get; set; } = 1;

    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    [SugarColumn(ColumnName = "expire_time", IsNullable = true)]
    public DateTime? ExpireTime { get; set; }

    [SugarColumn(ColumnName = "last_used_time", IsNullable = true)]
    public DateTime? LastUsedTime { get; set; }

    [SugarColumn(ColumnName = "remark", Length = 256, IsNullable = true)]
    public string? Remark { get; set; }
}

/// <summary>插件市场目录。</summary>
[SugarTable("sys_plugin_market")]
public class SysPluginMarket : GlobalEntityBase
{
    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "name", Length = 128, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "category", Length = 64, IsNullable = false)]
    public string Category { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "author", Length = 64, IsNullable = false)]
    public string Author { get; set; } = "LunarXanadu";

    [SugarColumn(ColumnName = "description", Length = 500, IsNullable = true)]
    public string? Description { get; set; }

    [SugarColumn(ColumnName = "baseline_version", Length = 32, IsNullable = false)]
    public string BaselineVersion { get; set; } = "1.0.0";

    [SugarColumn(ColumnName = "latest_version", Length = 32, IsNullable = false)]
    public string LatestVersion { get; set; } = "1.0.0";

    [SugarColumn(ColumnName = "changelog", Length = 1000, IsNullable = true)]
    public string? Changelog { get; set; }

    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;
}

/// <summary>插件版本历史。</summary>
[SugarTable("sys_plugin_version")]
public class SysPluginVersion : GlobalEntityBase
{
    [SugarColumn(ColumnName = "plugin_code", Length = 64, IsNullable = false)]
    public string PluginCode { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "version", Length = 32, IsNullable = false)]
    public string Version { get; set; } = "1.0.0";

    [SugarColumn(ColumnName = "changelog", Length = 500, IsNullable = true)]
    public string? Changelog { get; set; }

    [SugarColumn(ColumnName = "is_current", IsNullable = false)]
    public bool IsCurrent { get; set; }
}
