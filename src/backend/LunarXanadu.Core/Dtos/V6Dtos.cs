using System.ComponentModel.DataAnnotations;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Core.Dtos;

#region LDAP

public class LdapConfigDto
{
    public bool Enabled { get; set; }
}

public class LdapLoginRequest
{
    [Required(ErrorMessage = "账号不能为空")]
    [StringLength(128)]
    public string Username { get; set; } = string.Empty;

    [Required(ErrorMessage = "密码不能为空")]
    [StringLength(128)]
    public string Password { get; set; } = string.Empty;
}

#endregion

#region 企业通讯录

public class ContactsStatusDto
{
    public bool DingTalkEnabled { get; set; }
    public bool DingTalkConfigured { get; set; }
    public bool WeComEnabled { get; set; }
    public bool WeComConfigured { get; set; }
}

public class ExternalDepartmentDto
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? ParentId { get; set; }
}

public class ExternalContactUserDto
{
    public string UserId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Mobile { get; set; }
    public string? Email { get; set; }
    public List<string> DepartmentIds { get; set; } = [];
}

public class ExternalContactsDto
{
    public string Provider { get; set; } = string.Empty;
    public List<ExternalDepartmentDto> Departments { get; set; } = [];
    public List<ExternalContactUserDto> Users { get; set; } = [];
    public DateTime FetchedAt { get; set; } = DateTime.Now;
}

public class ContactsSyncResultDto
{
    public string Provider { get; set; } = string.Empty;
    public int DepartmentCount { get; set; }
    public int UserCount { get; set; }
    public int CreatedUsers { get; set; }
    public int UpdatedUsers { get; set; }
    public string Message { get; set; } = string.Empty;
}

#endregion

#region 二维码工具

public class QrCodeResultDto
{
    public string Text { get; set; } = string.Empty;
    public string Svg { get; set; } = string.Empty;
}

#endregion

#region 数据库视图

public class DbViewQuery : PagedQuery
{
    public int? Status { get; set; }
}

public class DbViewDto
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string SqlDefinition { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int Status { get; set; }
    public string CreateBy { get; set; } = string.Empty;
    public DateTime CreateTime { get; set; }
    public DateTime? UpdateTime { get; set; }
}

public class SaveDbViewRequest
{
    [Required(ErrorMessage = "视图名称不能为空")]
    [StringLength(128)]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "视图编码不能为空")]
    [StringLength(48)]
    [RegularExpression("^[a-zA-Z][a-zA-Z0-9_]{1,47}$", ErrorMessage = "视图编码必须以字母开头，仅包含字母、数字、下划线")]
    public string Code { get; set; } = string.Empty;

    [Required(ErrorMessage = "查询 SQL 不能为空")]
    [StringLength(5000)]
    public string SqlDefinition { get; set; } = string.Empty;

    [StringLength(500)]
    public string? Description { get; set; }

    [Range(0, 1)]
    public int Status { get; set; } = 1;
}

public class DbViewPreviewDto
{
    public long Id { get; set; }
    public string ViewName { get; set; } = string.Empty;
    public List<string> Columns { get; set; } = [];
    public List<Dictionary<string, object?>> Rows { get; set; } = [];
    public int ReturnedCount { get; set; }
}

#endregion

#region 外部插件包

public class InstallPluginPackageRequest
{
    [Required(ErrorMessage = "插件包内容不能为空")]
    public string PackageBase64 { get; set; } = string.Empty;
}

public class PluginInvokeRequest
{
    [Required(ErrorMessage = "动作名称不能为空")]
    [StringLength(64)]
    public string Action { get; set; } = "echo";

    [StringLength(4000)]
    public string? Payload { get; set; }
}

public class PluginPackageResultDto
{
    public long Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public string EntryType { get; set; } = string.Empty;
    public bool Loaded { get; set; }
    public string Message { get; set; } = string.Empty;
}

public class LoadedPluginDto
{
    public string Code { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public string EntryType { get; set; } = string.Empty;
}

#endregion
