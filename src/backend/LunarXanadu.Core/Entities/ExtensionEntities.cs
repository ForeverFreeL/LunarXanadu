using SqlSugar;

namespace LunarXanadu.Core.Entities;

public abstract class GlobalEntityBase
{
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }
    [SugarColumn(ColumnName = "create_by", Length = 64, IsNullable = false)]
    public string CreateBy { get; set; } = "system";
    [SugarColumn(ColumnName = "create_time", IsNullable = false)]
    public DateTime CreateTime { get; set; } = DateTime.Now;
    [SugarColumn(ColumnName = "update_by", Length = 64, IsNullable = true)]
    public string? UpdateBy { get; set; }
    [SugarColumn(ColumnName = "update_time", IsNullable = true)]
    public DateTime? UpdateTime { get; set; }
    [SugarColumn(ColumnName = "is_deleted", IsNullable = false)]
    public bool IsDeleted { get; set; }
}

[SugarTable("sys_tenant_package")]
public class SysTenantPackage : GlobalEntityBase
{
    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "description", Length = 256, IsNullable = true)]
    public string? Description { get; set; }

    [SugarColumn(ColumnName = "menu_ids", Length = 2000, IsNullable = true)]
    public string? MenuIds { get; set; }

    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;
}

[SugarTable("sys_tenant")]
public class SysTenant : GlobalEntityBase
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

    /// <summary>独立数据库配置：SQLite 为相对项目根目录的数据库文件路径；为空表示使用共享库。</summary>
    [SugarColumn(ColumnName = "db_path", Length = 512, IsNullable = true)]
    public string? DbPath { get; set; }
}

[SugarTable("sys_plugin")]
public class SysPlugin : GlobalEntityBase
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

    /// <summary>外部插件包存放的相对路径（相对 Plugins:RootPath）</summary>
    [SugarColumn(ColumnName = "package_path", Length = 512, IsNullable = true)]
    public string? PackagePath { get; set; }

    [SugarColumn(ColumnName = "entry_type", Length = 256, IsNullable = true)]
    public string? EntryType { get; set; }

    /// <summary>builtin / market / package</summary>
    [SugarColumn(ColumnName = "source", Length = 32, IsNullable = true)]
    public string? Source { get; set; }
}

[SugarTable("sys_integration_config")]
public class SysIntegrationConfig : GlobalEntityBase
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
