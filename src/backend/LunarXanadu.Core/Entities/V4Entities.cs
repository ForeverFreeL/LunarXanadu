// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Entities/V4Entities.cs（核心领域模型、DTO、通用配置与抽象接口）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using SqlSugar;

namespace LunarXanadu.Core.Entities;

/// <summary>
/// SysSmsLog：实体/领域模型（src/backend/LunarXanadu.Core/Entities/V4Entities.cs）
/// </summary>
[SugarTable("sys_sms_log")]
public class SysSmsLog : EntityBase
{
    /// <summary>
    /// Phone 属性：电话
    /// </summary>
    [SugarColumn(ColumnName = "phone", Length = 32, IsNullable = false)]
    public string Phone { get; set; } = string.Empty;
    /// <summary>
    /// TemplateCode 属性：模板编码
    /// </summary>
    [SugarColumn(ColumnName = "template_code", Length = 64, IsNullable = true)]
    public string? TemplateCode { get; set; }
    /// <summary>
    /// Content 属性：内容
    /// </summary>
    [SugarColumn(ColumnName = "content", Length = 512, IsNullable = false)]
    public string Content { get; set; } = string.Empty;
    /// <summary>
    /// Provider 属性：提供方
    /// </summary>
    [SugarColumn(ColumnName = "provider", Length = 32, IsNullable = false)]
    public string Provider { get; set; } = "log";
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; }
    /// <summary>
    /// Error 属性：错误
    /// </summary>
    [SugarColumn(ColumnName = "error", Length = 1000, IsNullable = true)]
    public string? Error { get; set; }
    /// <summary>
    /// SentTime 属性：Sent 时间
    /// </summary>
    [SugarColumn(ColumnName = "sent_time", IsNullable = true)]
    public DateTime? SentTime { get; set; }
}

/// <summary>
/// SysOAuthUser：实体/领域模型（src/backend/LunarXanadu.Core/Entities/V4Entities.cs）
/// </summary>
[SugarTable("sys_oauth_user")]
public class SysOAuthUser : EntityBase
{
    /// <summary>
    /// Provider 属性：提供方
    /// </summary>
    [SugarColumn(ColumnName = "provider", Length = 32, IsNullable = false)]
    public string Provider { get; set; } = string.Empty;
    /// <summary>
    /// OpenId 属性：打开编号
    /// </summary>
    [SugarColumn(ColumnName = "open_id", Length = 128, IsNullable = false)]
    public string OpenId { get; set; } = string.Empty;
    /// <summary>
    /// UserId 属性：用户编号
    /// </summary>
    [SugarColumn(ColumnName = "user_id", IsNullable = false)]
    public long UserId { get; set; }
    /// <summary>
    /// Nickname 属性：昵称
    /// </summary>
    [SugarColumn(ColumnName = "nickname", Length = 128, IsNullable = true)]
    public string? Nickname { get; set; }
    /// <summary>
    /// Avatar 属性：头像
    /// </summary>
    [SugarColumn(ColumnName = "avatar", Length = 512, IsNullable = true)]
    public string? Avatar { get; set; }
}

/// <summary>
/// SysUserTotp：类型定义（src/backend/LunarXanadu.Core/Entities/V4Entities.cs）
/// </summary>
[SugarTable("sys_user_totp")]
public class SysUserTotp : EntityBase
{
    /// <summary>
    /// UserId 属性：用户编号
    /// </summary>
    [SugarColumn(ColumnName = "user_id", IsNullable = false)]
    public long UserId { get; set; }
    /// <summary>
    /// Secret 属性：凭证
    /// </summary>
    [SugarColumn(ColumnName = "secret", Length = 128, IsNullable = false)]
    public string Secret { get; set; } = string.Empty;
    /// <summary>
    /// Enabled 属性：已启用
    /// </summary>
    [SugarColumn(ColumnName = "enabled", IsNullable = false)]
    public bool Enabled { get; set; }
}
