// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Dtos/V5Dtos.cs（核心领域模型、DTO、通用配置与抽象接口）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.ComponentModel.DataAnnotations;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Core.Dtos;

#region 开放平台 API Key

/// <summary>
/// ApiKeyQuery：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V5Dtos.cs）
/// </summary>
public class ApiKeyQuery : PagedQuery
{
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int? Status { get; set; }
}

/// <summary>
/// ApiKeyDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V5Dtos.cs）
/// </summary>
public class ApiKeyDto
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
    /// AccessKey 属性：Access 密钥
    /// </summary>
    public string AccessKey { get; set; } = string.Empty;
    /// <summary>
    /// SecretKeyMasked 属性：凭证密钥 Masked
    /// </summary>
    public string SecretKeyMasked { get; set; } = "******";
    /// <summary>
    /// TenantId 属性：租户编号
    /// </summary>
    public long TenantId { get; set; }
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int Status { get; set; }
    /// <summary>
    /// ExpireTime 属性：过期时间
    /// </summary>
    public DateTime? ExpireTime { get; set; }
    /// <summary>
    /// LastUsedTime 属性：Last Used 时间
    /// </summary>
    public DateTime? LastUsedTime { get; set; }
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
/// CreateApiKeyRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V5Dtos.cs）
/// </summary>
public class CreateApiKeyRequest
{
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    [Required(ErrorMessage = "名称不能为空")]
    [StringLength(64, ErrorMessage = "名称长度不能超过 64")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// ExpireTime 属性：过期时间
    /// </summary>
    public DateTime? ExpireTime { get; set; }

    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    [StringLength(256, ErrorMessage = "备注长度不能超过 256")]
    public string? Remark { get; set; }
}

/// <summary>
/// UpdateApiKeyRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V5Dtos.cs）
/// </summary>
public class UpdateApiKeyRequest
{
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    [Required(ErrorMessage = "名称不能为空")]
    [StringLength(64, ErrorMessage = "名称长度不能超过 64")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Status 属性：状态
    /// </summary>
    [Range(0, 1, ErrorMessage = "状态仅支持 0 或 1")]
    public int Status { get; set; } = 1;

    /// <summary>
    /// ExpireTime 属性：过期时间
    /// </summary>
    public DateTime? ExpireTime { get; set; }

    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    [StringLength(256, ErrorMessage = "备注长度不能超过 256")]
    public string? Remark { get; set; }
}

/// <summary>
/// ApiKeySecretDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V5Dtos.cs）
/// </summary>
public class ApiKeySecretDto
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
    /// AccessKey 属性：Access 密钥
    /// </summary>
    public string AccessKey { get; set; } = string.Empty;
    /// <summary>
    /// SecretKey 属性：凭证密钥
    /// </summary>
    public string SecretKey { get; set; } = string.Empty;
    /// <summary>
    /// Message 属性：消息
    /// </summary>
    public string Message { get; set; } = string.Empty;
}

#endregion

/// <summary>
/// TenantDatabaseInitDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V5Dtos.cs）
/// </summary>
public class TenantDatabaseInitDto
{
    /// <summary>
    /// TenantId 属性：租户编号
    /// </summary>
    public long TenantId { get; set; }
    /// <summary>
    /// DatabasePath 属性：数据库路径
    /// </summary>
    public string DatabasePath { get; set; } = string.Empty;
    /// <summary>
    /// Initialized 属性：Initialized
    /// </summary>
    public bool Initialized { get; set; }
    /// <summary>
    /// Message 属性：消息
    /// </summary>
    public string Message { get; set; } = string.Empty;
}

/// <summary>
/// DomainEventShardingStatusDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V5Dtos.cs）
/// </summary>
public class DomainEventShardingStatusDto
{
    /// <summary>
    /// Enabled 属性：已启用
    /// </summary>
    public bool Enabled { get; set; }
    /// <summary>
    /// Strategy 属性：Strategy
    /// </summary>
    public string Strategy { get; set; } = "Monthly";
    /// <summary>
    /// CurrentTable 属性：当前页表
    /// </summary>
    public string CurrentTable { get; set; } = string.Empty;
    /// <summary>
    /// Tables 属性：表
    /// </summary>
    public List<string> Tables { get; set; } = [];
}

#region 插件市场

/// <summary>
/// PluginMarketQuery：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V5Dtos.cs）
/// </summary>
public class PluginMarketQuery : PagedQuery
{
    /// <summary>
    /// Category 属性：分类
    /// </summary>
    public string? Category { get; set; }
}

/// <summary>
/// PluginMarketItemDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V5Dtos.cs）
/// </summary>
public class PluginMarketItemDto
{
    /// <summary>
    /// Code 属性：编码
    /// </summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>
    /// Category 属性：分类
    /// </summary>
    public string Category { get; set; } = string.Empty;
    /// <summary>
    /// Author 属性：Author
    /// </summary>
    public string Author { get; set; } = "LunarXanadu";
    /// <summary>
    /// Description 属性：描述
    /// </summary>
    public string? Description { get; set; }
    /// <summary>
    /// BaselineVersion 属性：Baseline 版本
    /// </summary>
    public string BaselineVersion { get; set; } = "1.0.0";
    /// <summary>
    /// LatestVersion 属性：Latest 版本
    /// </summary>
    public string LatestVersion { get; set; } = "1.0.0";
    /// <summary>
    /// Changelog 属性：Changelog
    /// </summary>
    public string? Changelog { get; set; }
    /// <summary>
    /// Installed 属性：Installed
    /// </summary>
    public bool Installed { get; set; }
    /// <summary>
    /// Enabled 属性：已启用
    /// </summary>
    public bool Enabled { get; set; }
    /// <summary>
    /// InstalledVersion 属性：Installed 版本
    /// </summary>
    public string? InstalledVersion { get; set; }
    /// <summary>
    /// UpdateAvailable 属性：更新 Available
    /// </summary>
    public bool UpdateAvailable { get; set; }
}

/// <summary>
/// PluginVersionDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V5Dtos.cs）
/// </summary>
public class PluginVersionDto
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// PluginCode 属性：插件编码
    /// </summary>
    public string PluginCode { get; set; } = string.Empty;
    /// <summary>
    /// Version 属性：版本
    /// </summary>
    public string Version { get; set; } = string.Empty;
    /// <summary>
    /// Changelog 属性：Changelog
    /// </summary>
    public string? Changelog { get; set; }
    /// <summary>
    /// IsCurrent 属性：Is 当前页
    /// </summary>
    public bool IsCurrent { get; set; }
    /// <summary>
    /// CreateBy 属性：创建按
    /// </summary>
    public string CreateBy { get; set; } = string.Empty;
    /// <summary>
    /// CreateTime 属性：创建时间
    /// </summary>
    public DateTime CreateTime { get; set; }
}

#endregion
