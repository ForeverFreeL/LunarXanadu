using System.ComponentModel.DataAnnotations;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Core.Dtos;

#region Users

public class UserQuery : PagedQuery
{
    public int? Status { get; set; }
    public long? OrgId { get; set; }
}

public class UserDto
{
    public long Id { get; set; }
    public string Account { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Avatar { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public int Gender { get; set; }
    public int Status { get; set; }
    public long? OrgId { get; set; }
    public string? OrgName { get; set; }
    public bool IsSuperAdmin { get; set; }
    public string? Remark { get; set; }
    public DateTime? LastLoginTime { get; set; }
    public string? LastLoginIp { get; set; }
    public DateTime CreateTime { get; set; }
    public List<RoleSimpleDto> Roles { get; set; } = [];
    public List<long> RoleIds { get; set; } = [];
    public List<PositionSimpleDto> Positions { get; set; } = [];
    public List<long> PositionIds { get; set; } = [];
}

public class PositionSimpleDto
{
    public long Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
}

public class CreateUserRequest
{
    [Required(ErrorMessage = "账号不能为空")]
    [RegularExpression("^[a-zA-Z0-9_.-]{3,32}$", ErrorMessage = "账号需为 3-32 位字母、数字、下划线、点或短横线")]
    public string Account { get; set; } = string.Empty;

    [Required(ErrorMessage = "密码不能为空")]
    [StringLength(64, MinimumLength = 8, ErrorMessage = "密码长度需为 8-64 位")]
    public string Password { get; set; } = string.Empty;

    [Required(ErrorMessage = "姓名不能为空")]
    [StringLength(64, ErrorMessage = "姓名长度不能超过 64")]
    public string Name { get; set; } = string.Empty;

    [EmailAddress(ErrorMessage = "邮箱格式不正确")]
    [StringLength(128, ErrorMessage = "邮箱长度不能超过 128")]
    public string? Email { get; set; }

    [StringLength(32, ErrorMessage = "手机号长度不能超过 32")]
    public string? Phone { get; set; }

    [Range(0, 2, ErrorMessage = "性别取值不正确")]
    public int Gender { get; set; }

    [Range(0, 1, ErrorMessage = "状态取值不正确")]
    public int Status { get; set; } = 1;

    public long? OrgId { get; set; }

    [StringLength(512, ErrorMessage = "备注长度不能超过 512")]
    public string? Remark { get; set; }

    public List<long> RoleIds { get; set; } = [];

    public List<long> PositionIds { get; set; } = [];
}

public class UpdateUserRequest
{
    [Required(ErrorMessage = "姓名不能为空")]
    [StringLength(64, ErrorMessage = "姓名长度不能超过 64")]
    public string Name { get; set; } = string.Empty;

    [EmailAddress(ErrorMessage = "邮箱格式不正确")]
    [StringLength(128, ErrorMessage = "邮箱长度不能超过 128")]
    public string? Email { get; set; }

    [StringLength(32, ErrorMessage = "手机号长度不能超过 32")]
    public string? Phone { get; set; }

    [Range(0, 2, ErrorMessage = "性别取值不正确")]
    public int Gender { get; set; }

    [Range(0, 1, ErrorMessage = "状态取值不正确")]
    public int Status { get; set; } = 1;

    public long? OrgId { get; set; }

    [StringLength(512, ErrorMessage = "备注长度不能超过 512")]
    public string? Remark { get; set; }

    public List<long> RoleIds { get; set; } = [];

    public List<long> PositionIds { get; set; } = [];
}

public class ResetPasswordRequest
{
    [Required(ErrorMessage = "新密码不能为空")]
    [StringLength(64, MinimumLength = 8, ErrorMessage = "密码长度需为 8-64 位")]
    public string NewPassword { get; set; } = string.Empty;
}

public class AssignRolesRequest
{
    public List<long> RoleIds { get; set; } = [];
}

public class UpdateUserStatusRequest
{
    [Range(0, 1, ErrorMessage = "状态取值不正确")]
    public int Status { get; set; }
}

#endregion

#region Roles

public class RoleQuery : PagedQuery
{
    public int? Status { get; set; }
}

public class RoleDto
{
    public long Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int Sort { get; set; }
    public int Status { get; set; }
    public int DataScope { get; set; }
    public string? Remark { get; set; }
    public DateTime CreateTime { get; set; }
    public List<long> MenuIds { get; set; } = [];
    public List<long> DataScopeOrgIds { get; set; } = [];
}

public class CreateRoleRequest
{
    [Required(ErrorMessage = "角色编码不能为空")]
    [RegularExpression("^[a-zA-Z0-9_:-]{2,64}$", ErrorMessage = "角色编码需为 2-64 位字母、数字、下划线、冒号或短横线")]
    public string Code { get; set; } = string.Empty;

    [Required(ErrorMessage = "角色名称不能为空")]
    [StringLength(64, ErrorMessage = "角色名称长度不能超过 64")]
    public string Name { get; set; } = string.Empty;

    public int Sort { get; set; }

    [Range(0, 1, ErrorMessage = "状态取值不正确")]
    public int Status { get; set; } = 1;

    [Range(1, 5, ErrorMessage = "数据范围取值不正确")]
    public int DataScope { get; set; } = 1;

    public List<long> DataScopeOrgIds { get; set; } = [];

    [StringLength(512, ErrorMessage = "备注长度不能超过 512")]
    public string? Remark { get; set; }
}

public class UpdateRoleRequest : CreateRoleRequest
{
}

public class AssignMenusRequest
{
    public List<long> MenuIds { get; set; } = [];
}

#endregion

#region Menus

public class MenuDto
{
    public long Id { get; set; }
    public long ParentId { get; set; }
    public string Name { get; set; } = string.Empty;
    public int Type { get; set; }
    public string? Path { get; set; }
    public string? Component { get; set; }
    public string? PermissionCode { get; set; }
    public string? Icon { get; set; }
    public int Sort { get; set; }
    public bool Visible { get; set; }
    public bool KeepAlive { get; set; }
    public bool IsExternal { get; set; }
    public int Status { get; set; }
    public string? Remark { get; set; }
    public DateTime CreateTime { get; set; }
    public List<MenuDto> Children { get; set; } = [];
}

public class CreateMenuRequest
{
    public long ParentId { get; set; }

    [Required(ErrorMessage = "菜单名称不能为空")]
    [StringLength(64, ErrorMessage = "菜单名称长度不能超过 64")]
    public string Name { get; set; } = string.Empty;

    [Range(1, 3, ErrorMessage = "菜单类型取值不正确")]
    public int Type { get; set; } = 2;

    [StringLength(256, ErrorMessage = "路由路径长度不能超过 256")]
    public string? Path { get; set; }

    [StringLength(256, ErrorMessage = "组件路径长度不能超过 256")]
    public string? Component { get; set; }

    [StringLength(128, ErrorMessage = "权限码长度不能超过 128")]
    public string? PermissionCode { get; set; }

    [StringLength(64, ErrorMessage = "图标长度不能超过 64")]
    public string? Icon { get; set; }

    public int Sort { get; set; }
    public bool Visible { get; set; } = true;
    public bool KeepAlive { get; set; }
    public bool IsExternal { get; set; }

    [Range(0, 1, ErrorMessage = "状态取值不正确")]
    public int Status { get; set; } = 1;

    [StringLength(512, ErrorMessage = "备注长度不能超过 512")]
    public string? Remark { get; set; }
}

public class UpdateMenuRequest : CreateMenuRequest
{
}

#endregion

#region Orgs

public class OrgDto
{
    public long Id { get; set; }
    public long ParentId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public int Sort { get; set; }
    public string? Leader { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public int Status { get; set; }
    public string? Remark { get; set; }
    public DateTime CreateTime { get; set; }
    public List<OrgDto> Children { get; set; } = [];
}

public class CreateOrgRequest
{
    public long ParentId { get; set; }

    [Required(ErrorMessage = "机构名称不能为空")]
    [StringLength(64, ErrorMessage = "机构名称长度不能超过 64")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "机构编码不能为空")]
    [RegularExpression("^[a-zA-Z0-9_:-]{2,64}$", ErrorMessage = "机构编码需为 2-64 位字母、数字、下划线、冒号或短横线")]
    public string Code { get; set; } = string.Empty;

    public int Sort { get; set; }

    [StringLength(64, ErrorMessage = "负责人长度不能超过 64")]
    public string? Leader { get; set; }

    [StringLength(32, ErrorMessage = "联系电话长度不能超过 32")]
    public string? Phone { get; set; }

    [EmailAddress(ErrorMessage = "邮箱格式不正确")]
    [StringLength(128, ErrorMessage = "邮箱长度不能超过 128")]
    public string? Email { get; set; }

    [Range(0, 1, ErrorMessage = "状态取值不正确")]
    public int Status { get; set; } = 1;

    [StringLength(512, ErrorMessage = "备注长度不能超过 512")]
    public string? Remark { get; set; }
}

public class UpdateOrgRequest : CreateOrgRequest
{
}

#endregion

#region Dictionaries

public class DictTypeQuery : PagedQuery
{
    public int? Status { get; set; }
}

public class DictTypeDto
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public int Status { get; set; }
    public string? Remark { get; set; }
    public DateTime CreateTime { get; set; }
}

public class CreateDictTypeRequest
{
    [Required(ErrorMessage = "字典名称不能为空")]
    [StringLength(64, ErrorMessage = "字典名称长度不能超过 64")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "字典编码不能为空")]
    [RegularExpression("^[a-zA-Z0-9_:-]{2,64}$", ErrorMessage = "字典编码需为 2-64 位字母、数字、下划线、冒号或短横线")]
    public string Code { get; set; } = string.Empty;

    [Range(0, 1, ErrorMessage = "状态取值不正确")]
    public int Status { get; set; } = 1;

    [StringLength(512, ErrorMessage = "备注长度不能超过 512")]
    public string? Remark { get; set; }
}

public class UpdateDictTypeRequest : CreateDictTypeRequest
{
}

public class DictDataQuery
{
    [Required(ErrorMessage = "字典编码不能为空")]
    public string TypeCode { get; set; } = string.Empty;

    public bool OnlyEnabled { get; set; } = true;
    public string? Keyword { get; set; }
}

public class DictDataDto
{
    public long Id { get; set; }
    public string TypeCode { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public int Sort { get; set; }
    public int Status { get; set; }
    public bool IsDefault { get; set; }
    public string? CssClass { get; set; }
    public string? Remark { get; set; }
    public DateTime CreateTime { get; set; }
}

public class CreateDictDataRequest
{
    [Required(ErrorMessage = "字典编码不能为空")]
    [StringLength(64, ErrorMessage = "字典编码长度不能超过 64")]
    public string TypeCode { get; set; } = string.Empty;

    [Required(ErrorMessage = "字典标签不能为空")]
    [StringLength(128, ErrorMessage = "字典标签长度不能超过 128")]
    public string Label { get; set; } = string.Empty;

    [Required(ErrorMessage = "字典值不能为空")]
    [StringLength(128, ErrorMessage = "字典值长度不能超过 128")]
    public string Value { get; set; } = string.Empty;

    public int Sort { get; set; }

    [Range(0, 1, ErrorMessage = "状态取值不正确")]
    public int Status { get; set; } = 1;

    public bool IsDefault { get; set; }

    [StringLength(64, ErrorMessage = "样式类名长度不能超过 64")]
    public string? CssClass { get; set; }

    [StringLength(512, ErrorMessage = "备注长度不能超过 512")]
    public string? Remark { get; set; }
}

public class UpdateDictDataRequest : CreateDictDataRequest
{
}

#endregion

#region Positions

public class PositionQuery : PagedQuery
{
    public int? Status { get; set; }
}

public class PositionDto
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public int Sort { get; set; }
    public int Status { get; set; }
    public string? Remark { get; set; }
    public DateTime CreateTime { get; set; }
}

public class CreatePositionRequest
{
    [Required(ErrorMessage = "职位名称不能为空")]
    [StringLength(64, ErrorMessage = "职位名称长度不能超过 64")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "职位编码不能为空")]
    [RegularExpression("^[a-zA-Z0-9_:-]{2,64}$", ErrorMessage = "职位编码需为 2-64 位字母、数字、下划线、冒号或短横线")]
    public string Code { get; set; } = string.Empty;

    public int Sort { get; set; }

    [Range(0, 1, ErrorMessage = "状态取值不正确")]
    public int Status { get; set; } = 1;

    [StringLength(512, ErrorMessage = "备注长度不能超过 512")]
    public string? Remark { get; set; }
}

public class UpdatePositionRequest : CreatePositionRequest
{
}

#endregion

#region Configs

public class ConfigQuery : PagedQuery
{
    public string? GroupName { get; set; }
}

public class ConfigDto
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string ConfigKey { get; set; } = string.Empty;
    public string? ConfigValue { get; set; }
    public string GroupName { get; set; } = string.Empty;
    public bool IsBuiltIn { get; set; }
    public string? Remark { get; set; }
    public DateTime CreateTime { get; set; }
}

public class CreateConfigRequest
{
    [Required(ErrorMessage = "配置名称不能为空")]
    [StringLength(64, ErrorMessage = "配置名称长度不能超过 64")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "配置键不能为空")]
    [RegularExpression("^[a-zA-Z0-9_.-]{2,128}$", ErrorMessage = "配置键需为 2-128 位字母、数字、下划线、点或短横线")]
    public string ConfigKey { get; set; } = string.Empty;

    [StringLength(2048, ErrorMessage = "配置值长度不能超过 2048")]
    public string? ConfigValue { get; set; }

    [Required(ErrorMessage = "配置分组不能为空")]
    [StringLength(64, ErrorMessage = "配置分组长度不能超过 64")]
    public string GroupName { get; set; } = "default";

    [StringLength(512, ErrorMessage = "备注长度不能超过 512")]
    public string? Remark { get; set; }
}

public class UpdateConfigRequest : CreateConfigRequest
{
}

#endregion

#region Files

public class FileQuery : PagedQuery
{
    public string? Extension { get; set; }
}

public class FileDto
{
    public long Id { get; set; }
    public string OriginalName { get; set; } = string.Empty;
    public string Extension { get; set; } = string.Empty;
    public long Size { get; set; }
    public string? ContentType { get; set; }
    public string Url { get; set; } = string.Empty;
    public string Provider { get; set; } = "local";
    public string? CreateBy { get; set; }
    public DateTime CreateTime { get; set; }
}

#endregion
