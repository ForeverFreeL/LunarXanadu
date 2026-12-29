using SqlSugar;

namespace LunarXanadu.Core.Entities;

[SugarTable("sys_tenant_package")]
public class SysTenantPackage : EntityBase
{
    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "description", Length = 256, IsNullable = true)]
    public string? Description { get; set; }

    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;
}

[SugarTable("sys_tenant")]
public class SysTenant : EntityBase
{
    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "package_id", IsNullable = true)]
    public long? PackageId { get; set; }

    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    [SugarColumn(ColumnName = "expire_time", IsNullable = true)]
    public DateTime? ExpireTime { get; set; }

    [SugarColumn(ColumnName = "remark", Length = 256, IsNullable = true)]
    public string? Remark { get; set; }
}

[SugarTable("sys_plugin")]
public class SysPlugin : EntityBase
{
    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "name", Length = 128, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "version", Length = 32, IsNullable = false)]
    public string Version { get; set; } = "1.0.0";

    [SugarColumn(ColumnName = "description", Length = 256, IsNullable = true)]
    public string? Description { get; set; }

    [SugarColumn(ColumnName = "enabled", IsNullable = false)]
    public bool Enabled { get; set; } = true;
}

[SugarTable("sys_integration_config")]
public class SysIntegrationConfig : EntityBase
{
    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>storage / mq / elasticsearch</summary>
    [SugarColumn(ColumnName = "category", Length = 32, IsNullable = false)]
    public string Category { get; set; } = "storage";

    [SugarColumn(ColumnName = "provider", Length = 64, IsNullable = false)]
    public string Provider { get; set; } = "local";

    [SugarColumn(ColumnName = "config_json", Length = 4000, IsNullable = false)]
    public string ConfigJson { get; set; } = "{}";

    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    [SugarColumn(ColumnName = "remark", Length = 256, IsNullable = true)]
    public string? Remark { get; set; }
}
