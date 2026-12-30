using System.ComponentModel.DataAnnotations;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Core.Dtos;

public class TenantQuery : PagedQuery { public int? Status { get; set; } }
public class TenantDto
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public long? PackageId { get; set; }
    public string? PackageName { get; set; }
    public int Status { get; set; }
    public DateTime? ExpireTime { get; set; }
    public string? Remark { get; set; }
    public bool IndependentDatabase { get; set; }
    public string? DatabasePath { get; set; }
    public string CreateBy { get; set; } = string.Empty;
    public DateTime CreateTime { get; set; }
}
public class SaveTenantRequest
{
    [Required] [StringLength(64)] public string Name { get; set; } = string.Empty;
    [Required] [StringLength(64)] public string Code { get; set; } = string.Empty;
    public long? PackageId { get; set; }
    [Range(0, 1)] public int Status { get; set; } = 1;
    public DateTime? ExpireTime { get; set; }
    [StringLength(256)] public string? Remark { get; set; }
}
public class TenantPackageDto
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string? Description { get; set; }
    public List<long> MenuIds { get; set; } = [];
    public int Status { get; set; }
    public DateTime CreateTime { get; set; }
}
public class SaveTenantPackageRequest
{
    [Required] [StringLength(64)] public string Name { get; set; } = string.Empty;
    [Required] [StringLength(64)] public string Code { get; set; } = string.Empty;
    [StringLength(256)] public string? Description { get; set; }
    public List<long> MenuIds { get; set; } = [];
    [Range(0, 1)] public int Status { get; set; } = 1;
}
public class PluginQuery : PagedQuery { }
public class PluginDto
{
    public long Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool Enabled { get; set; }
}
public class TogglePluginRequest { public bool Enabled { get; set; } = true; }
public class IntegrationQuery : PagedQuery { public string? Category { get; set; } public int? Status { get; set; } }
public class IntegrationDto
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Provider { get; set; } = string.Empty;
    public string ConfigJson { get; set; } = "{}";
    public int Status { get; set; }
    public string? Remark { get; set; }
    public string CreateBy { get; set; } = string.Empty;
    public DateTime CreateTime { get; set; }
}
public class SaveIntegrationRequest
{
    [Required] [StringLength(64)] public string Name { get; set; } = string.Empty;
    [Required] [StringLength(32)] public string Category { get; set; } = "storage";
    [Required] [StringLength(64)] public string Provider { get; set; } = string.Empty;
    [Required] [StringLength(4000)] public string ConfigJson { get; set; } = "{}";
    [Range(0, 1)] public int Status { get; set; } = 1;
    [StringLength(256)] public string? Remark { get; set; }
}
