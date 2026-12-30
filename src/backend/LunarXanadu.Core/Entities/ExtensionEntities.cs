// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Entities/ExtensionEntities.cs（核心领域模型、DTO、通用配置与抽象接口）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using SqlSugar;

namespace LunarXanadu.Core.Entities;

/// <summary>
/// GlobalEntityBase：类型定义（src/backend/LunarXanadu.Core/Entities/ExtensionEntities.cs）
/// </summary>
public abstract class GlobalEntityBase
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }
    /// <summary>
    /// CreateBy 属性：创建按
    /// </summary>
    [SugarColumn(ColumnName = "create_by", Length = 64, IsNullable = false)]
    public string CreateBy { get; set; } = "system";
    /// <summary>
    /// CreateTime 属性：创建时间
    /// </summary>
    [SugarColumn(ColumnName = "create_time", IsNullable = false)]
    public DateTime CreateTime { get; set; } = DateTime.Now;
    /// <summary>
    /// UpdateBy 属性：更新按
    /// </summary>
    [SugarColumn(ColumnName = "update_by", Length = 64, IsNullable = true)]
    public string? UpdateBy { get; set; }
    /// <summary>
    /// UpdateTime 属性：更新时间
    /// </summary>
    [SugarColumn(ColumnName = "update_time", IsNullable = true)]
    public DateTime? UpdateTime { get; set; }
    /// <summary>
    /// IsDeleted 属性：IsDeleted
    /// </summary>
    [SugarColumn(ColumnName = "is_deleted", IsNullable = false)]
    public bool IsDeleted { get; set; }
}

/// <summary>
/// SysTenantPackage：类型定义（src/backend/LunarXanadu.Core/Entities/ExtensionEntities.cs）
/// </summary>
[SugarTable("sys_tenant_package")]
public class SysTenantPackage : GlobalEntityBase
{
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Code 属性：编码
    /// </summary>
    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// Description 属性：描述
    /// </summary>
    [SugarColumn(ColumnName = "description", Length = 256, IsNullable = true)]
    public string? Description { get; set; }

    /// <summary>
    /// MenuIds 属性：菜单编号列表
    /// </summary>
    [SugarColumn(ColumnName = "menu_ids", Length = 2000, IsNullable = true)]
    public string? MenuIds { get; set; }

    /// <summary>
    /// Status 属性：状态
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;
}

/// <summary>
/// SysTenant：类型定义（src/backend/LunarXanadu.Core/Entities/ExtensionEntities.cs）
/// </summary>
[SugarTable("sys_tenant")]
public class SysTenant : GlobalEntityBase
{
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Code 属性：编码
    /// </summary>
    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// PackageId 属性：套餐编号
    /// </summary>
    [SugarColumn(ColumnName = "package_id", IsNullable = true)]
    public long? PackageId { get; set; }

    /// <summary>
    /// Status 属性：状态
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    /// <summary>
    /// ExpireTime 属性：过期时间
    /// </summary>
    [SugarColumn(ColumnName = "expire_time", IsNullable = true)]
    public DateTime? ExpireTime { get; set; }

    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 256, IsNullable = true)]
    public string? Remark { get; set; }

    /// <summary>独立数据库配置：SQLite 为相对项目根目录的数据库文件路径；为空表示使用共享库。</summary>
    [SugarColumn(ColumnName = "db_path", Length = 512, IsNullable = true)]
    public string? DbPath { get; set; }
}

/// <summary>
/// SysPlugin：类型定义（src/backend/LunarXanadu.Core/Entities/ExtensionEntities.cs）
/// </summary>
[SugarTable("sys_plugin")]
public class SysPlugin : GlobalEntityBase
{
    /// <summary>
    /// Code 属性：编码
    /// </summary>
    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// Name 属性：名称
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 128, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Version 属性：版本
    /// </summary>
    [SugarColumn(ColumnName = "version", Length = 32, IsNullable = false)]
    public string Version { get; set; } = "1.0.0";

    /// <summary>
    /// Description 属性：描述
    /// </summary>
    [SugarColumn(ColumnName = "description", Length = 256, IsNullable = true)]
    public string? Description { get; set; }

    /// <summary>
    /// Enabled 属性：已启用
    /// </summary>
    [SugarColumn(ColumnName = "enabled", IsNullable = false)]
    public bool Enabled { get; set; } = true;

    /// <summary>外部插件包存放的相对路径（相对 Plugins:RootPath）</summary>
    [SugarColumn(ColumnName = "package_path", Length = 512, IsNullable = true)]
    public string? PackagePath { get; set; }

    /// <summary>
    /// EntryType 属性：入口类型
    /// </summary>
    [SugarColumn(ColumnName = "entry_type", Length = 256, IsNullable = true)]
    public string? EntryType { get; set; }

    /// <summary>builtin / market / package</summary>
    [SugarColumn(ColumnName = "source", Length = 32, IsNullable = true)]
    public string? Source { get; set; }
}

/// <summary>
/// SysIntegrationConfig：实体/领域模型（src/backend/LunarXanadu.Core/Entities/ExtensionEntities.cs）
/// </summary>
[SugarTable("sys_integration_config")]
public class SysIntegrationConfig : GlobalEntityBase
{
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>storage / mq / elasticsearch</summary>
    [SugarColumn(ColumnName = "category", Length = 32, IsNullable = false)]
    public string Category { get; set; } = "storage";

    /// <summary>
    /// Provider 属性：提供方
    /// </summary>
    [SugarColumn(ColumnName = "provider", Length = 64, IsNullable = false)]
    public string Provider { get; set; } = "local";

    /// <summary>
    /// ConfigJson 属性：配置 json
    /// </summary>
    [SugarColumn(ColumnName = "config_json", Length = 4000, IsNullable = false)]
    public string ConfigJson { get; set; } = "{}";

    /// <summary>
    /// Status 属性：状态
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 256, IsNullable = true)]
    public string? Remark { get; set; }
}
