// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Entities/V5Entities.cs（核心领域模型、DTO、通用配置与抽象接口）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using SqlSugar;

namespace LunarXanadu.Core.Entities;

/// <summary>开放平台 API Key（不参与租户全局过滤，由中间件手动按 Key 绑定租户）。</summary>
[SugarTable("sys_api_key")]
public class SysApiKey : GlobalEntityBase
{
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// AccessKey 属性：Access 密钥
    /// </summary>
    [SugarColumn(ColumnName = "access_key", Length = 64, IsNullable = false)]
    public string AccessKey { get; set; } = string.Empty;

    /// <summary>
    /// SecretKey 属性：凭证密钥
    /// </summary>
    [SugarColumn(ColumnName = "secret_key", Length = 128, IsNullable = false)]
    public string SecretKey { get; set; } = string.Empty;

    /// <summary>
    /// TenantId 属性：租户编号
    /// </summary>
    [SugarColumn(ColumnName = "tenant_id", IsNullable = false)]
    public long TenantId { get; set; } = 1;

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
    /// LastUsedTime 属性：Last Used 时间
    /// </summary>
    [SugarColumn(ColumnName = "last_used_time", IsNullable = true)]
    public DateTime? LastUsedTime { get; set; }

    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 256, IsNullable = true)]
    public string? Remark { get; set; }
}

/// <summary>插件市场目录。</summary>
[SugarTable("sys_plugin_market")]
public class SysPluginMarket : GlobalEntityBase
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
    /// Category 属性：分类
    /// </summary>
    [SugarColumn(ColumnName = "category", Length = 64, IsNullable = false)]
    public string Category { get; set; } = string.Empty;

    /// <summary>
    /// Author 属性：Author
    /// </summary>
    [SugarColumn(ColumnName = "author", Length = 64, IsNullable = false)]
    public string Author { get; set; } = "LunarXanadu";

    /// <summary>
    /// Description 属性：描述
    /// </summary>
    [SugarColumn(ColumnName = "description", Length = 500, IsNullable = true)]
    public string? Description { get; set; }

    /// <summary>
    /// BaselineVersion 属性：Baseline 版本
    /// </summary>
    [SugarColumn(ColumnName = "baseline_version", Length = 32, IsNullable = false)]
    public string BaselineVersion { get; set; } = "1.0.0";

    /// <summary>
    /// LatestVersion 属性：Latest 版本
    /// </summary>
    [SugarColumn(ColumnName = "latest_version", Length = 32, IsNullable = false)]
    public string LatestVersion { get; set; } = "1.0.0";

    /// <summary>
    /// Changelog 属性：Changelog
    /// </summary>
    [SugarColumn(ColumnName = "changelog", Length = 1000, IsNullable = true)]
    public string? Changelog { get; set; }

    /// <summary>
    /// Status 属性：状态
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;
}

/// <summary>插件版本历史。</summary>
[SugarTable("sys_plugin_version")]
public class SysPluginVersion : GlobalEntityBase
{
    /// <summary>
    /// PluginCode 属性：插件编码
    /// </summary>
    [SugarColumn(ColumnName = "plugin_code", Length = 64, IsNullable = false)]
    public string PluginCode { get; set; } = string.Empty;

    /// <summary>
    /// Version 属性：版本
    /// </summary>
    [SugarColumn(ColumnName = "version", Length = 32, IsNullable = false)]
    public string Version { get; set; } = "1.0.0";

    /// <summary>
    /// Changelog 属性：Changelog
    /// </summary>
    [SugarColumn(ColumnName = "changelog", Length = 500, IsNullable = true)]
    public string? Changelog { get; set; }

    /// <summary>
    /// IsCurrent 属性：Is 当前页
    /// </summary>
    [SugarColumn(ColumnName = "is_current", IsNullable = false)]
    public bool IsCurrent { get; set; }
}
