using System.ComponentModel.DataAnnotations;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Core.Dtos;

#region 开放平台 API Key

public class ApiKeyQuery : PagedQuery
{
    public int? Status { get; set; }
}

public class ApiKeyDto
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string AccessKey { get; set; } = string.Empty;
    public string SecretKeyMasked { get; set; } = "******";
    public long TenantId { get; set; }
    public int Status { get; set; }
    public DateTime? ExpireTime { get; set; }
    public DateTime? LastUsedTime { get; set; }
    public string? Remark { get; set; }
    public string CreateBy { get; set; } = string.Empty;
    public DateTime CreateTime { get; set; }
}

public class CreateApiKeyRequest
{
    [Required(ErrorMessage = "名称不能为空")]
    [StringLength(64, ErrorMessage = "名称长度不能超过 64")]
    public string Name { get; set; } = string.Empty;

    public DateTime? ExpireTime { get; set; }

    [StringLength(256, ErrorMessage = "备注长度不能超过 256")]
    public string? Remark { get; set; }
}

public class UpdateApiKeyRequest
{
    [Required(ErrorMessage = "名称不能为空")]
    [StringLength(64, ErrorMessage = "名称长度不能超过 64")]
    public string Name { get; set; } = string.Empty;

    [Range(0, 1, ErrorMessage = "状态仅支持 0 或 1")]
    public int Status { get; set; } = 1;

    public DateTime? ExpireTime { get; set; }

    [StringLength(256, ErrorMessage = "备注长度不能超过 256")]
    public string? Remark { get; set; }
}

public class ApiKeySecretDto
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string AccessKey { get; set; } = string.Empty;
    public string SecretKey { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
}

#endregion

public class TenantDatabaseInitDto
{
    public long TenantId { get; set; }
    public string DatabasePath { get; set; } = string.Empty;
    public bool Initialized { get; set; }
    public string Message { get; set; } = string.Empty;
}

public class DomainEventShardingStatusDto
{
    public bool Enabled { get; set; }
    public string Strategy { get; set; } = "Monthly";
    public string CurrentTable { get; set; } = string.Empty;
    public List<string> Tables { get; set; } = [];
}

#region 插件市场

public class PluginMarketQuery : PagedQuery
{
    public string? Category { get; set; }
}

public class PluginMarketItemDto
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Author { get; set; } = "LunarXanadu";
    public string? Description { get; set; }
    public string BaselineVersion { get; set; } = "1.0.0";
    public string LatestVersion { get; set; } = "1.0.0";
    public string? Changelog { get; set; }
    public bool Installed { get; set; }
    public bool Enabled { get; set; }
    public string? InstalledVersion { get; set; }
    public bool UpdateAvailable { get; set; }
}

public class PluginVersionDto
{
    public long Id { get; set; }
    public string PluginCode { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public string? Changelog { get; set; }
    public bool IsCurrent { get; set; }
    public string CreateBy { get; set; } = string.Empty;
    public DateTime CreateTime { get; set; }
}

#endregion
