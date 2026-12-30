// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Dtos/V6Dtos.cs（核心领域模型、DTO、通用配置与抽象接口）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.ComponentModel.DataAnnotations;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Core.Dtos;

#region LDAP

/// <summary>
/// LdapConfigDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V6Dtos.cs）
/// </summary>
public class LdapConfigDto
{
    /// <summary>
    /// Enabled 属性：已启用
    /// </summary>
    public bool Enabled { get; set; }
}

/// <summary>
/// LdapLoginRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V6Dtos.cs）
/// </summary>
public class LdapLoginRequest
{
    /// <summary>
    /// Username 属性：Username
    /// </summary>
    [Required(ErrorMessage = "账号不能为空")]
    [StringLength(128)]
    public string Username { get; set; } = string.Empty;

    /// <summary>
    /// Password 属性：密码
    /// </summary>
    [Required(ErrorMessage = "密码不能为空")]
    [StringLength(128)]
    public string Password { get; set; } = string.Empty;
}

#endregion

#region 企业通讯录

/// <summary>
/// ContactsStatusDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V6Dtos.cs）
/// </summary>
public class ContactsStatusDto
{
    /// <summary>
    /// DingTalkEnabled 属性：Ding Talk 已启用
    /// </summary>
    public bool DingTalkEnabled { get; set; }
    /// <summary>
    /// DingTalkConfigured 属性：DingTalkConfigured
    /// </summary>
    public bool DingTalkConfigured { get; set; }
    /// <summary>
    /// WeComEnabled 属性：We Com 已启用
    /// </summary>
    public bool WeComEnabled { get; set; }
    /// <summary>
    /// WeComConfigured 属性：WeComConfigured
    /// </summary>
    public bool WeComConfigured { get; set; }
}

/// <summary>
/// ExternalDepartmentDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V6Dtos.cs）
/// </summary>
public class ExternalDepartmentDto
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    public string Id { get; set; } = string.Empty;
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>
    /// ParentId 属性：父级编号
    /// </summary>
    public string? ParentId { get; set; }
}

/// <summary>
/// ExternalContactUserDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V6Dtos.cs）
/// </summary>
public class ExternalContactUserDto
{
    /// <summary>
    /// UserId 属性：用户编号
    /// </summary>
    public string UserId { get; set; } = string.Empty;
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>
    /// Mobile 属性：手机号
    /// </summary>
    public string? Mobile { get; set; }
    /// <summary>
    /// Email 属性：邮件
    /// </summary>
    public string? Email { get; set; }
    /// <summary>
    /// DepartmentIds 属性：部门编号列表
    /// </summary>
    public List<string> DepartmentIds { get; set; } = [];
}

/// <summary>
/// ExternalContactsDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V6Dtos.cs）
/// </summary>
public class ExternalContactsDto
{
    /// <summary>
    /// Provider 属性：提供方
    /// </summary>
    public string Provider { get; set; } = string.Empty;
    /// <summary>
    /// Departments 属性：部门
    /// </summary>
    public List<ExternalDepartmentDto> Departments { get; set; } = [];
    /// <summary>
    /// Users 属性：用户
    /// </summary>
    public List<ExternalContactUserDto> Users { get; set; } = [];
    /// <summary>
    /// FetchedAt 属性：Fetched 于
    /// </summary>
    public DateTime FetchedAt { get; set; } = DateTime.Now;
}

/// <summary>
/// ContactsSyncResultDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V6Dtos.cs）
/// </summary>
public class ContactsSyncResultDto
{
    /// <summary>
    /// Provider 属性：提供方
    /// </summary>
    public string Provider { get; set; } = string.Empty;
    /// <summary>
    /// DepartmentCount 属性：部门数量
    /// </summary>
    public int DepartmentCount { get; set; }
    /// <summary>
    /// UserCount 属性：用户数量
    /// </summary>
    public int UserCount { get; set; }
    /// <summary>
    /// CreatedUsers 属性：Created 用户
    /// </summary>
    public int CreatedUsers { get; set; }
    /// <summary>
    /// UpdatedUsers 属性：Updated 用户
    /// </summary>
    public int UpdatedUsers { get; set; }
    /// <summary>
    /// Message 属性：消息
    /// </summary>
    public string Message { get; set; } = string.Empty;
}

#endregion

#region 二维码工具

/// <summary>
/// QrCodeResultDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V6Dtos.cs）
/// </summary>
public class QrCodeResultDto
{
    /// <summary>
    /// Text 属性：Text
    /// </summary>
    public string Text { get; set; } = string.Empty;
    /// <summary>
    /// Svg 属性：Svg
    /// </summary>
    public string Svg { get; set; } = string.Empty;
}

#endregion

#region 数据库视图

/// <summary>
/// DbViewQuery：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V6Dtos.cs）
/// </summary>
public class DbViewQuery : PagedQuery
{
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int? Status { get; set; }
}

/// <summary>
/// DbViewDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V6Dtos.cs）
/// </summary>
public class DbViewDto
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
    /// SqlDefinition 属性：SQL Definition
    /// </summary>
    public string SqlDefinition { get; set; } = string.Empty;
    /// <summary>
    /// Description 属性：描述
    /// </summary>
    public string? Description { get; set; }
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int Status { get; set; }
    /// <summary>
    /// CreateBy 属性：创建按
    /// </summary>
    public string CreateBy { get; set; } = string.Empty;
    /// <summary>
    /// CreateTime 属性：创建时间
    /// </summary>
    public DateTime CreateTime { get; set; }
    /// <summary>
    /// UpdateTime 属性：更新时间
    /// </summary>
    public DateTime? UpdateTime { get; set; }
}

/// <summary>
/// SaveDbViewRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V6Dtos.cs）
/// </summary>
public class SaveDbViewRequest
{
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    [Required(ErrorMessage = "视图名称不能为空")]
    [StringLength(128)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Code 属性：编码
    /// </summary>
    [Required(ErrorMessage = "视图编码不能为空")]
    [StringLength(48)]
    [RegularExpression("^[a-zA-Z][a-zA-Z0-9_]{1,47}$", ErrorMessage = "视图编码必须以字母开头，仅包含字母、数字、下划线")]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// SqlDefinition 属性：SQL Definition
    /// </summary>
    [Required(ErrorMessage = "查询 SQL 不能为空")]
    [StringLength(5000)]
    public string SqlDefinition { get; set; } = string.Empty;

    /// <summary>
    /// Description 属性：描述
    /// </summary>
    [StringLength(500)]
    public string? Description { get; set; }

    /// <summary>
    /// Status 属性：状态
    /// </summary>
    [Range(0, 1)]
    public int Status { get; set; } = 1;
}

/// <summary>
/// DbViewPreviewDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V6Dtos.cs）
/// </summary>
public class DbViewPreviewDto
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// ViewName 属性：视图名称
    /// </summary>
    public string ViewName { get; set; } = string.Empty;
    /// <summary>
    /// Columns 属性：表格列
    /// </summary>
    public List<string> Columns { get; set; } = [];
    /// <summary>
    /// Rows 属性：表格数据
    /// </summary>
    public List<Dictionary<string, object?>> Rows { get; set; } = [];
    /// <summary>
    /// ReturnedCount 属性：Returned 数量
    /// </summary>
    public int ReturnedCount { get; set; }
}

#endregion

#region 外部插件包

/// <summary>
/// InstallPluginPackageRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V6Dtos.cs）
/// </summary>
public class InstallPluginPackageRequest
{
    /// <summary>
    /// PackageBase64 属性：套餐 Base64
    /// </summary>
    [Required(ErrorMessage = "插件包内容不能为空")]
    public string PackageBase64 { get; set; } = string.Empty;
}

/// <summary>
/// PluginInvokeRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V6Dtos.cs）
/// </summary>
public class PluginInvokeRequest
{
    /// <summary>
    /// Action 属性：动作
    /// </summary>
    [Required(ErrorMessage = "动作名称不能为空")]
    [StringLength(64)]
    public string Action { get; set; } = "echo";

    /// <summary>
    /// Payload 属性：负载
    /// </summary>
    [StringLength(4000)]
    public string? Payload { get; set; }
}

/// <summary>
/// PluginPackageResultDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V6Dtos.cs）
/// </summary>
public class PluginPackageResultDto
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
    /// EntryType 属性：入口类型
    /// </summary>
    public string EntryType { get; set; } = string.Empty;
    /// <summary>
    /// Loaded 属性：Loaded
    /// </summary>
    public bool Loaded { get; set; }
    /// <summary>
    /// Message 属性：消息
    /// </summary>
    public string Message { get; set; } = string.Empty;
}

/// <summary>
/// LoadedPluginDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V6Dtos.cs）
/// </summary>
public class LoadedPluginDto
{
    /// <summary>
    /// Code 属性：编码
    /// </summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>
    /// Version 属性：版本
    /// </summary>
    public string Version { get; set; } = string.Empty;
    /// <summary>
    /// EntryType 属性：入口类型
    /// </summary>
    public string EntryType { get; set; } = string.Empty;
}

#endregion
