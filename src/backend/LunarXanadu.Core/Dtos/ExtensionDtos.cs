// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Dtos/ExtensionDtos.cs（核心领域模型、DTO、通用配置与抽象接口）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.ComponentModel.DataAnnotations;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Core.Dtos;

/// <summary>
/// TenantQuery：数据传输对象（src/backend/LunarXanadu.Core/Dtos/ExtensionDtos.cs）
/// </summary>
public class TenantQuery : PagedQuery { public int? Status { get; set; } }
/// <summary>
/// TenantDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/ExtensionDtos.cs）
/// </summary>
public class TenantDto
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>
    /// Code 属性：编码
    /// </summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>
    /// PackageId 属性：套餐编号
    /// </summary>
    public long? PackageId { get; set; }
    /// <summary>
    /// PackageName 属性：套餐名称
    /// </summary>
    public string? PackageName { get; set; }
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int Status { get; set; }
    /// <summary>
    /// ExpireTime 属性：过期时间
    /// </summary>
    public DateTime? ExpireTime { get; set; }
    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    public string? Remark { get; set; }
    /// <summary>
    /// IndependentDatabase 属性：Independent 数据库
    /// </summary>
    public bool IndependentDatabase { get; set; }
    /// <summary>
    /// DatabasePath 属性：数据库路径
    /// </summary>
    public string? DatabasePath { get; set; }
    /// <summary>
    /// CreateBy 属性：创建按
    /// </summary>
    public string CreateBy { get; set; } = string.Empty;
    /// <summary>
    /// CreateTime 属性：创建时间
    /// </summary>
    public DateTime CreateTime { get; set; }
}
/// <summary>
/// SaveTenantRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/ExtensionDtos.cs）
/// </summary>
public class SaveTenantRequest
{
    [Required] [StringLength(64)] public string Name { get; set; } = string.Empty;
    [Required] [StringLength(64)] public string Code { get; set; } = string.Empty;
    /// <summary>
    /// PackageId 属性：套餐编号
    /// </summary>
    public long? PackageId { get; set; }
    [Range(0, 1)] public int Status { get; set; } = 1;
    /// <summary>
    /// ExpireTime 属性：过期时间
    /// </summary>
    public DateTime? ExpireTime { get; set; }
    [StringLength(256)] public string? Remark { get; set; }
}
/// <summary>
/// TenantPackageDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/ExtensionDtos.cs）
/// </summary>
public class TenantPackageDto
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>
    /// Code 属性：编码
    /// </summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>
    /// Description 属性：描述
    /// </summary>
    public string? Description { get; set; }
    /// <summary>
    /// MenuIds 属性：菜单编号列表
    /// </summary>
    public List<long> MenuIds { get; set; } = [];
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int Status { get; set; }
    /// <summary>
    /// CreateTime 属性：创建时间
    /// </summary>
    public DateTime CreateTime { get; set; }
}
/// <summary>
/// SaveTenantPackageRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/ExtensionDtos.cs）
/// </summary>
public class SaveTenantPackageRequest
{
    [Required] [StringLength(64)] public string Name { get; set; } = string.Empty;
    [Required] [StringLength(64)] public string Code { get; set; } = string.Empty;
    [StringLength(256)] public string? Description { get; set; }
    /// <summary>
    /// MenuIds 属性：菜单编号列表
    /// </summary>
    public List<long> MenuIds { get; set; } = [];
    [Range(0, 1)] public int Status { get; set; } = 1;
}
/// <summary>
/// PluginQuery：数据传输对象（src/backend/LunarXanadu.Core/Dtos/ExtensionDtos.cs）
/// </summary>
public class PluginQuery : PagedQuery { }
/// <summary>
/// PluginDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/ExtensionDtos.cs）
/// </summary>
public class PluginDto
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// Code 属性：编码
    /// </summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>
    /// Version 属性：版本
    /// </summary>
    public string Version { get; set; } = string.Empty;
    /// <summary>
    /// Description 属性：描述
    /// </summary>
    public string? Description { get; set; }
    /// <summary>
    /// Enabled 属性：已启用
    /// </summary>
    public bool Enabled { get; set; }
}
/// <summary>
/// TogglePluginRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/ExtensionDtos.cs）
/// </summary>
public class TogglePluginRequest { public bool Enabled { get; set; } = true; }
/// <summary>
/// IntegrationQuery：数据传输对象（src/backend/LunarXanadu.Core/Dtos/ExtensionDtos.cs）
/// </summary>
public class IntegrationQuery : PagedQuery { public string? Category { get; set; } public int? Status { get; set; } }
/// <summary>
/// IntegrationDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/ExtensionDtos.cs）
/// </summary>
public class IntegrationDto
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>
    /// Category 属性：分类
    /// </summary>
    public string Category { get; set; } = string.Empty;
    /// <summary>
    /// Provider 属性：提供方
    /// </summary>
    public string Provider { get; set; } = string.Empty;
    /// <summary>
    /// ConfigJson 属性：配置 json
    /// </summary>
    public string ConfigJson { get; set; } = "{}";
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int Status { get; set; }
    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    public string? Remark { get; set; }
    /// <summary>
    /// CreateBy 属性：创建按
    /// </summary>
    public string CreateBy { get; set; } = string.Empty;
    /// <summary>
    /// CreateTime 属性：创建时间
    /// </summary>
    public DateTime CreateTime { get; set; }
}
/// <summary>
/// SaveIntegrationRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/ExtensionDtos.cs）
/// </summary>
public class SaveIntegrationRequest
{
    [Required] [StringLength(64)] public string Name { get; set; } = string.Empty;
    [Required] [StringLength(32)] public string Category { get; set; } = "storage";
    [Required] [StringLength(64)] public string Provider { get; set; } = string.Empty;
    [Required] [StringLength(4000)] public string ConfigJson { get; set; } = "{}";
    [Range(0, 1)] public int Status { get; set; } = 1;
    [StringLength(256)] public string? Remark { get; set; }
}
