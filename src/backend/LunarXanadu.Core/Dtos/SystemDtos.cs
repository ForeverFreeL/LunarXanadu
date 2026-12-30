// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Dtos/SystemDtos.cs（核心领域模型、DTO、通用配置与抽象接口）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.ComponentModel.DataAnnotations;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Core.Dtos;

#region Users

/// <summary>
/// UserQuery：数据传输对象（src/backend/LunarXanadu.Core/Dtos/SystemDtos.cs）
/// </summary>
public class UserQuery : PagedQuery
{
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int? Status { get; set; }
    /// <summary>
    /// OrgId 属性：机构编号
    /// </summary>
    public long? OrgId { get; set; }
}

/// <summary>
/// UserDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/SystemDtos.cs）
/// </summary>
public class UserDto
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// Account 属性：账号
    /// </summary>
    public string Account { get; set; } = string.Empty;
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>
    /// Avatar 属性：头像
    /// </summary>
    public string? Avatar { get; set; }
    /// <summary>
    /// Email 属性：邮件
    /// </summary>
    public string? Email { get; set; }
    /// <summary>
    /// Phone 属性：电话
    /// </summary>
    public string? Phone { get; set; }
    /// <summary>
    /// Gender 属性：性别
    /// </summary>
    public int Gender { get; set; }
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int Status { get; set; }
    /// <summary>
    /// OrgId 属性：机构编号
    /// </summary>
    public long? OrgId { get; set; }
    /// <summary>
    /// OrgName 属性：机构名称
    /// </summary>
    public string? OrgName { get; set; }
    /// <summary>
    /// IsSuperAdmin 属性：Is Super 管理员
    /// </summary>
    public bool IsSuperAdmin { get; set; }
    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    public string? Remark { get; set; }
    /// <summary>
    /// LastLoginTime 属性：Last 登录时间
    /// </summary>
    public DateTime? LastLoginTime { get; set; }
    /// <summary>
    /// LastLoginIp 属性：Last 登录 ip
    /// </summary>
    public string? LastLoginIp { get; set; }
    /// <summary>
    /// CreateTime 属性：创建时间
    /// </summary>
    public DateTime CreateTime { get; set; }
    /// <summary>
    /// Roles 属性：角色
    /// </summary>
    public List<RoleSimpleDto> Roles { get; set; } = [];
    /// <summary>
    /// RoleIds 属性：角色编号列表
    /// </summary>
    public List<long> RoleIds { get; set; } = [];
    /// <summary>
    /// Positions 属性：Positions
    /// </summary>
    public List<PositionSimpleDto> Positions { get; set; } = [];
    /// <summary>
    /// PositionIds 属性：Position 编号列表
    /// </summary>
    public List<long> PositionIds { get; set; } = [];
}

/// <summary>
/// PositionSimpleDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/SystemDtos.cs）
/// </summary>
public class PositionSimpleDto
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
}

/// <summary>
/// CreateUserRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/SystemDtos.cs）
/// </summary>
public class CreateUserRequest
{
    /// <summary>
    /// Account 属性：账号
    /// </summary>
    [Required(ErrorMessage = "账号不能为空")]
    [RegularExpression("^[a-zA-Z0-9_.-]{3,32}$", ErrorMessage = "账号需为 3-32 位字母、数字、下划线、点或短横线")]
    public string Account { get; set; } = string.Empty;

    /// <summary>
    /// Password 属性：密码
    /// </summary>
    [Required(ErrorMessage = "密码不能为空")]
    [StringLength(64, MinimumLength = 8, ErrorMessage = "密码长度需为 8-64 位")]
    public string Password { get; set; } = string.Empty;

    /// <summary>
    /// Name 属性：名称
    /// </summary>
    [Required(ErrorMessage = "姓名不能为空")]
    [StringLength(64, ErrorMessage = "姓名长度不能超过 64")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Email 属性：邮件
    /// </summary>
    [EmailAddress(ErrorMessage = "邮箱格式不正确")]
    [StringLength(128, ErrorMessage = "邮箱长度不能超过 128")]
    public string? Email { get; set; }

    /// <summary>
    /// Phone 属性：电话
    /// </summary>
    [StringLength(32, ErrorMessage = "手机号长度不能超过 32")]
    public string? Phone { get; set; }

    /// <summary>
    /// Gender 属性：性别
    /// </summary>
    [Range(0, 2, ErrorMessage = "性别取值不正确")]
    public int Gender { get; set; }

    /// <summary>
    /// Status 属性：状态
    /// </summary>
    [Range(0, 1, ErrorMessage = "状态取值不正确")]
    public int Status { get; set; } = 1;

    /// <summary>
    /// OrgId 属性：机构编号
    /// </summary>
    public long? OrgId { get; set; }

    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    [StringLength(512, ErrorMessage = "备注长度不能超过 512")]
    public string? Remark { get; set; }

    /// <summary>
    /// RoleIds 属性：角色编号列表
    /// </summary>
    public List<long> RoleIds { get; set; } = [];

    /// <summary>
    /// PositionIds 属性：Position 编号列表
    /// </summary>
    public List<long> PositionIds { get; set; } = [];
}

/// <summary>
/// UpdateUserRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/SystemDtos.cs）
/// </summary>
public class UpdateUserRequest
{
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    [Required(ErrorMessage = "姓名不能为空")]
    [StringLength(64, ErrorMessage = "姓名长度不能超过 64")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Email 属性：邮件
    /// </summary>
    [EmailAddress(ErrorMessage = "邮箱格式不正确")]
    [StringLength(128, ErrorMessage = "邮箱长度不能超过 128")]
    public string? Email { get; set; }

    /// <summary>
    /// Phone 属性：电话
    /// </summary>
    [StringLength(32, ErrorMessage = "手机号长度不能超过 32")]
    public string? Phone { get; set; }

    /// <summary>
    /// Gender 属性：性别
    /// </summary>
    [Range(0, 2, ErrorMessage = "性别取值不正确")]
    public int Gender { get; set; }

    /// <summary>
    /// Status 属性：状态
    /// </summary>
    [Range(0, 1, ErrorMessage = "状态取值不正确")]
    public int Status { get; set; } = 1;

    /// <summary>
    /// OrgId 属性：机构编号
    /// </summary>
    public long? OrgId { get; set; }

    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    [StringLength(512, ErrorMessage = "备注长度不能超过 512")]
    public string? Remark { get; set; }

    /// <summary>
    /// RoleIds 属性：角色编号列表
    /// </summary>
    public List<long> RoleIds { get; set; } = [];

    /// <summary>
    /// PositionIds 属性：Position 编号列表
    /// </summary>
    public List<long> PositionIds { get; set; } = [];
}

/// <summary>
/// ResetPasswordRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/SystemDtos.cs）
/// </summary>
public class ResetPasswordRequest
{
    /// <summary>
    /// NewPassword 属性：New 密码
    /// </summary>
    [Required(ErrorMessage = "新密码不能为空")]
    [StringLength(64, MinimumLength = 8, ErrorMessage = "密码长度需为 8-64 位")]
    public string NewPassword { get; set; } = string.Empty;
}

/// <summary>
/// AssignRolesRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/SystemDtos.cs）
/// </summary>
public class AssignRolesRequest
{
    /// <summary>
    /// RoleIds 属性：角色编号列表
    /// </summary>
    public List<long> RoleIds { get; set; } = [];
}

/// <summary>
/// UpdateUserStatusRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/SystemDtos.cs）
/// </summary>
public class UpdateUserStatusRequest
{
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    [Range(0, 1, ErrorMessage = "状态取值不正确")]
    public int Status { get; set; }
}

#endregion

#region Roles

/// <summary>
/// RoleQuery：数据传输对象（src/backend/LunarXanadu.Core/Dtos/SystemDtos.cs）
/// </summary>
public class RoleQuery : PagedQuery
{
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int? Status { get; set; }
}

/// <summary>
/// RoleDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/SystemDtos.cs）
/// </summary>
public class RoleDto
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
    /// Sort 属性：排序
    /// </summary>
    public int Sort { get; set; }
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int Status { get; set; }
    /// <summary>
    /// DataScope 属性：数据范围
    /// </summary>
    public int DataScope { get; set; }
    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    public string? Remark { get; set; }
    /// <summary>
    /// CreateTime 属性：创建时间
    /// </summary>
    public DateTime CreateTime { get; set; }
    /// <summary>
    /// MenuIds 属性：菜单编号列表
    /// </summary>
    public List<long> MenuIds { get; set; } = [];
    /// <summary>
    /// DataScopeOrgIds 属性：数据范围机构编号列表
    /// </summary>
    public List<long> DataScopeOrgIds { get; set; } = [];
}

/// <summary>
/// CreateRoleRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/SystemDtos.cs）
/// </summary>
public class CreateRoleRequest
{
    /// <summary>
    /// Code 属性：编码
    /// </summary>
    [Required(ErrorMessage = "角色编码不能为空")]
    [RegularExpression("^[a-zA-Z0-9_:-]{2,64}$", ErrorMessage = "角色编码需为 2-64 位字母、数字、下划线、冒号或短横线")]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// Name 属性：名称
    /// </summary>
    [Required(ErrorMessage = "角色名称不能为空")]
    [StringLength(64, ErrorMessage = "角色名称长度不能超过 64")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Sort 属性：排序
    /// </summary>
    public int Sort { get; set; }

    /// <summary>
    /// Status 属性：状态
    /// </summary>
    [Range(0, 1, ErrorMessage = "状态取值不正确")]
    public int Status { get; set; } = 1;

    /// <summary>
    /// DataScope 属性：数据范围
    /// </summary>
    [Range(1, 5, ErrorMessage = "数据范围取值不正确")]
    public int DataScope { get; set; } = 1;

    /// <summary>
    /// DataScopeOrgIds 属性：数据范围机构编号列表
    /// </summary>
    public List<long> DataScopeOrgIds { get; set; } = [];

    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    [StringLength(512, ErrorMessage = "备注长度不能超过 512")]
    public string? Remark { get; set; }
}

/// <summary>
/// UpdateRoleRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/SystemDtos.cs）
/// </summary>
public class UpdateRoleRequest : CreateRoleRequest
{
}

/// <summary>
/// AssignMenusRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/SystemDtos.cs）
/// </summary>
public class AssignMenusRequest
{
    /// <summary>
    /// MenuIds 属性：菜单编号列表
    /// </summary>
    public List<long> MenuIds { get; set; } = [];
}

#endregion

#region Menus

/// <summary>
/// MenuDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/SystemDtos.cs）
/// </summary>
public class MenuDto
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// ParentId 属性：父级编号
    /// </summary>
    public long ParentId { get; set; }
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>
    /// Type 属性：类型
    /// </summary>
    public int Type { get; set; }
    /// <summary>
    /// Path 属性：路径
    /// </summary>
    public string? Path { get; set; }
    /// <summary>
    /// Component 属性：Component
    /// </summary>
    public string? Component { get; set; }
    /// <summary>
    /// PermissionCode 属性：权限编码
    /// </summary>
    public string? PermissionCode { get; set; }
    /// <summary>
    /// Icon 属性：Icon
    /// </summary>
    public string? Icon { get; set; }
    /// <summary>
    /// Sort 属性：排序
    /// </summary>
    public int Sort { get; set; }
    /// <summary>
    /// Visible 属性：显示状态
    /// </summary>
    public bool Visible { get; set; }
    /// <summary>
    /// KeepAlive 属性：Keep 存活
    /// </summary>
    public bool KeepAlive { get; set; }
    /// <summary>
    /// IsExternal 属性：IsExternal
    /// </summary>
    public bool IsExternal { get; set; }
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int Status { get; set; }
    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    public string? Remark { get; set; }
    /// <summary>
    /// CreateTime 属性：创建时间
    /// </summary>
    public DateTime CreateTime { get; set; }
    /// <summary>
    /// Children 属性：子节点
    /// </summary>
    public List<MenuDto> Children { get; set; } = [];
}

/// <summary>
/// CreateMenuRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/SystemDtos.cs）
/// </summary>
public class CreateMenuRequest
{
    /// <summary>
    /// ParentId 属性：父级编号
    /// </summary>
    public long ParentId { get; set; }

    /// <summary>
    /// Name 属性：名称
    /// </summary>
    [Required(ErrorMessage = "菜单名称不能为空")]
    [StringLength(64, ErrorMessage = "菜单名称长度不能超过 64")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Type 属性：类型
    /// </summary>
    [Range(1, 3, ErrorMessage = "菜单类型取值不正确")]
    public int Type { get; set; } = 2;

    /// <summary>
    /// Path 属性：路径
    /// </summary>
    [StringLength(256, ErrorMessage = "路由路径长度不能超过 256")]
    public string? Path { get; set; }

    /// <summary>
    /// Component 属性：Component
    /// </summary>
    [StringLength(256, ErrorMessage = "组件路径长度不能超过 256")]
    public string? Component { get; set; }

    /// <summary>
    /// PermissionCode 属性：权限编码
    /// </summary>
    [StringLength(128, ErrorMessage = "权限码长度不能超过 128")]
    public string? PermissionCode { get; set; }

    /// <summary>
    /// Icon 属性：Icon
    /// </summary>
    [StringLength(64, ErrorMessage = "图标长度不能超过 64")]
    public string? Icon { get; set; }

    /// <summary>
    /// Sort 属性：排序
    /// </summary>
    public int Sort { get; set; }
    /// <summary>
    /// Visible 属性：显示状态
    /// </summary>
    public bool Visible { get; set; } = true;
    /// <summary>
    /// KeepAlive 属性：Keep 存活
    /// </summary>
    public bool KeepAlive { get; set; }
    /// <summary>
    /// IsExternal 属性：IsExternal
    /// </summary>
    public bool IsExternal { get; set; }

    /// <summary>
    /// Status 属性：状态
    /// </summary>
    [Range(0, 1, ErrorMessage = "状态取值不正确")]
    public int Status { get; set; } = 1;

    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    [StringLength(512, ErrorMessage = "备注长度不能超过 512")]
    public string? Remark { get; set; }
}

/// <summary>
/// UpdateMenuRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/SystemDtos.cs）
/// </summary>
public class UpdateMenuRequest : CreateMenuRequest
{
}

#endregion

#region Orgs

/// <summary>
/// OrgDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/SystemDtos.cs）
/// </summary>
public class OrgDto
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// ParentId 属性：父级编号
    /// </summary>
    public long ParentId { get; set; }
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>
    /// Code 属性：编码
    /// </summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>
    /// Sort 属性：排序
    /// </summary>
    public int Sort { get; set; }
    /// <summary>
    /// Leader 属性：Leader
    /// </summary>
    public string? Leader { get; set; }
    /// <summary>
    /// Phone 属性：电话
    /// </summary>
    public string? Phone { get; set; }
    /// <summary>
    /// Email 属性：邮件
    /// </summary>
    public string? Email { get; set; }
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int Status { get; set; }
    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    public string? Remark { get; set; }
    /// <summary>
    /// CreateTime 属性：创建时间
    /// </summary>
    public DateTime CreateTime { get; set; }
    /// <summary>
    /// Children 属性：子节点
    /// </summary>
    public List<OrgDto> Children { get; set; } = [];
}

/// <summary>
/// CreateOrgRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/SystemDtos.cs）
/// </summary>
public class CreateOrgRequest
{
    /// <summary>
    /// ParentId 属性：父级编号
    /// </summary>
    public long ParentId { get; set; }

    /// <summary>
    /// Name 属性：名称
    /// </summary>
    [Required(ErrorMessage = "机构名称不能为空")]
    [StringLength(64, ErrorMessage = "机构名称长度不能超过 64")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Code 属性：编码
    /// </summary>
    [Required(ErrorMessage = "机构编码不能为空")]
    [RegularExpression("^[a-zA-Z0-9_:-]{2,64}$", ErrorMessage = "机构编码需为 2-64 位字母、数字、下划线、冒号或短横线")]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// Sort 属性：排序
    /// </summary>
    public int Sort { get; set; }

    /// <summary>
    /// Leader 属性：Leader
    /// </summary>
    [StringLength(64, ErrorMessage = "负责人长度不能超过 64")]
    public string? Leader { get; set; }

    /// <summary>
    /// Phone 属性：电话
    /// </summary>
    [StringLength(32, ErrorMessage = "联系电话长度不能超过 32")]
    public string? Phone { get; set; }

    /// <summary>
    /// Email 属性：邮件
    /// </summary>
    [EmailAddress(ErrorMessage = "邮箱格式不正确")]
    [StringLength(128, ErrorMessage = "邮箱长度不能超过 128")]
    public string? Email { get; set; }

    /// <summary>
    /// Status 属性：状态
    /// </summary>
    [Range(0, 1, ErrorMessage = "状态取值不正确")]
    public int Status { get; set; } = 1;

    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    [StringLength(512, ErrorMessage = "备注长度不能超过 512")]
    public string? Remark { get; set; }
}

/// <summary>
/// UpdateOrgRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/SystemDtos.cs）
/// </summary>
public class UpdateOrgRequest : CreateOrgRequest
{
}

#endregion

#region Dictionaries

/// <summary>
/// DictTypeQuery：数据传输对象（src/backend/LunarXanadu.Core/Dtos/SystemDtos.cs）
/// </summary>
public class DictTypeQuery : PagedQuery
{
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int? Status { get; set; }
}

/// <summary>
/// DictTypeDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/SystemDtos.cs）
/// </summary>
public class DictTypeDto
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
    /// Status 属性：状态
    /// </summary>
    public int Status { get; set; }
    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    public string? Remark { get; set; }
    /// <summary>
    /// CreateTime 属性：创建时间
    /// </summary>
    public DateTime CreateTime { get; set; }
}

/// <summary>
/// CreateDictTypeRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/SystemDtos.cs）
/// </summary>
public class CreateDictTypeRequest
{
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    [Required(ErrorMessage = "字典名称不能为空")]
    [StringLength(64, ErrorMessage = "字典名称长度不能超过 64")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Code 属性：编码
    /// </summary>
    [Required(ErrorMessage = "字典编码不能为空")]
    [RegularExpression("^[a-zA-Z0-9_:-]{2,64}$", ErrorMessage = "字典编码需为 2-64 位字母、数字、下划线、冒号或短横线")]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// Status 属性：状态
    /// </summary>
    [Range(0, 1, ErrorMessage = "状态取值不正确")]
    public int Status { get; set; } = 1;

    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    [StringLength(512, ErrorMessage = "备注长度不能超过 512")]
    public string? Remark { get; set; }
}

/// <summary>
/// UpdateDictTypeRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/SystemDtos.cs）
/// </summary>
public class UpdateDictTypeRequest : CreateDictTypeRequest
{
}

/// <summary>
/// DictDataQuery：数据传输对象（src/backend/LunarXanadu.Core/Dtos/SystemDtos.cs）
/// </summary>
public class DictDataQuery
{
    /// <summary>
    /// TypeCode 属性：类型编码
    /// </summary>
    [Required(ErrorMessage = "字典编码不能为空")]
    public string TypeCode { get; set; } = string.Empty;

    /// <summary>
    /// OnlyEnabled 属性：Only 已启用
    /// </summary>
    public bool OnlyEnabled { get; set; } = true;
    /// <summary>
    /// Keyword 属性：关键字
    /// </summary>
    public string? Keyword { get; set; }
}

/// <summary>
/// DictDataDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/SystemDtos.cs）
/// </summary>
public class DictDataDto
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// TypeCode 属性：类型编码
    /// </summary>
    public string TypeCode { get; set; } = string.Empty;
    /// <summary>
    /// Label 属性：标签
    /// </summary>
    public string Label { get; set; } = string.Empty;
    /// <summary>
    /// Value 属性：值
    /// </summary>
    public string Value { get; set; } = string.Empty;
    /// <summary>
    /// Sort 属性：排序
    /// </summary>
    public int Sort { get; set; }
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int Status { get; set; }
    /// <summary>
    /// IsDefault 属性：IsDefault
    /// </summary>
    public bool IsDefault { get; set; }
    /// <summary>
    /// CssClass 属性：CssClass
    /// </summary>
    public string? CssClass { get; set; }
    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    public string? Remark { get; set; }
    /// <summary>
    /// CreateTime 属性：创建时间
    /// </summary>
    public DateTime CreateTime { get; set; }
}

/// <summary>
/// CreateDictDataRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/SystemDtos.cs）
/// </summary>
public class CreateDictDataRequest
{
    /// <summary>
    /// TypeCode 属性：类型编码
    /// </summary>
    [Required(ErrorMessage = "字典编码不能为空")]
    [StringLength(64, ErrorMessage = "字典编码长度不能超过 64")]
    public string TypeCode { get; set; } = string.Empty;

    /// <summary>
    /// Label 属性：标签
    /// </summary>
    [Required(ErrorMessage = "字典标签不能为空")]
    [StringLength(128, ErrorMessage = "字典标签长度不能超过 128")]
    public string Label { get; set; } = string.Empty;

    /// <summary>
    /// Value 属性：值
    /// </summary>
    [Required(ErrorMessage = "字典值不能为空")]
    [StringLength(128, ErrorMessage = "字典值长度不能超过 128")]
    public string Value { get; set; } = string.Empty;

    /// <summary>
    /// Sort 属性：排序
    /// </summary>
    public int Sort { get; set; }

    /// <summary>
    /// Status 属性：状态
    /// </summary>
    [Range(0, 1, ErrorMessage = "状态取值不正确")]
    public int Status { get; set; } = 1;

    /// <summary>
    /// IsDefault 属性：IsDefault
    /// </summary>
    public bool IsDefault { get; set; }

    /// <summary>
    /// CssClass 属性：CssClass
    /// </summary>
    [StringLength(64, ErrorMessage = "样式类名长度不能超过 64")]
    public string? CssClass { get; set; }

    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    [StringLength(512, ErrorMessage = "备注长度不能超过 512")]
    public string? Remark { get; set; }
}

/// <summary>
/// UpdateDictDataRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/SystemDtos.cs）
/// </summary>
public class UpdateDictDataRequest : CreateDictDataRequest
{
}

#endregion

#region Positions

/// <summary>
/// PositionQuery：数据传输对象（src/backend/LunarXanadu.Core/Dtos/SystemDtos.cs）
/// </summary>
public class PositionQuery : PagedQuery
{
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int? Status { get; set; }
}

/// <summary>
/// PositionDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/SystemDtos.cs）
/// </summary>
public class PositionDto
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
    /// Sort 属性：排序
    /// </summary>
    public int Sort { get; set; }
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int Status { get; set; }
    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    public string? Remark { get; set; }
    /// <summary>
    /// CreateTime 属性：创建时间
    /// </summary>
    public DateTime CreateTime { get; set; }
}

/// <summary>
/// CreatePositionRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/SystemDtos.cs）
/// </summary>
public class CreatePositionRequest
{
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    [Required(ErrorMessage = "职位名称不能为空")]
    [StringLength(64, ErrorMessage = "职位名称长度不能超过 64")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Code 属性：编码
    /// </summary>
    [Required(ErrorMessage = "职位编码不能为空")]
    [RegularExpression("^[a-zA-Z0-9_:-]{2,64}$", ErrorMessage = "职位编码需为 2-64 位字母、数字、下划线、冒号或短横线")]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// Sort 属性：排序
    /// </summary>
    public int Sort { get; set; }

    /// <summary>
    /// Status 属性：状态
    /// </summary>
    [Range(0, 1, ErrorMessage = "状态取值不正确")]
    public int Status { get; set; } = 1;

    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    [StringLength(512, ErrorMessage = "备注长度不能超过 512")]
    public string? Remark { get; set; }
}

/// <summary>
/// UpdatePositionRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/SystemDtos.cs）
/// </summary>
public class UpdatePositionRequest : CreatePositionRequest
{
}

#endregion

#region Configs

/// <summary>
/// ConfigQuery：数据传输对象（src/backend/LunarXanadu.Core/Dtos/SystemDtos.cs）
/// </summary>
public class ConfigQuery : PagedQuery
{
    /// <summary>
    /// GroupName 属性：Group 名称
    /// </summary>
    public string? GroupName { get; set; }
}

/// <summary>
/// ConfigDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/SystemDtos.cs）
/// </summary>
public class ConfigDto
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
    /// ConfigKey 属性：配置密钥
    /// </summary>
    public string ConfigKey { get; set; } = string.Empty;
    /// <summary>
    /// ConfigValue 属性：配置值
    /// </summary>
    public string? ConfigValue { get; set; }
    /// <summary>
    /// GroupName 属性：Group 名称
    /// </summary>
    public string GroupName { get; set; } = string.Empty;
    /// <summary>
    /// IsBuiltIn 属性：Is Built 内
    /// </summary>
    public bool IsBuiltIn { get; set; }
    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    public string? Remark { get; set; }
    /// <summary>
    /// CreateTime 属性：创建时间
    /// </summary>
    public DateTime CreateTime { get; set; }
}

/// <summary>
/// CreateConfigRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/SystemDtos.cs）
/// </summary>
public class CreateConfigRequest
{
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    [Required(ErrorMessage = "配置名称不能为空")]
    [StringLength(64, ErrorMessage = "配置名称长度不能超过 64")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// ConfigKey 属性：配置密钥
    /// </summary>
    [Required(ErrorMessage = "配置键不能为空")]
    [RegularExpression("^[a-zA-Z0-9_.-]{2,128}$", ErrorMessage = "配置键需为 2-128 位字母、数字、下划线、点或短横线")]
    public string ConfigKey { get; set; } = string.Empty;

    /// <summary>
    /// ConfigValue 属性：配置值
    /// </summary>
    [StringLength(2048, ErrorMessage = "配置值长度不能超过 2048")]
    public string? ConfigValue { get; set; }

    /// <summary>
    /// GroupName 属性：Group 名称
    /// </summary>
    [Required(ErrorMessage = "配置分组不能为空")]
    [StringLength(64, ErrorMessage = "配置分组长度不能超过 64")]
    public string GroupName { get; set; } = "default";

    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    [StringLength(512, ErrorMessage = "备注长度不能超过 512")]
    public string? Remark { get; set; }
}

/// <summary>
/// UpdateConfigRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/SystemDtos.cs）
/// </summary>
public class UpdateConfigRequest : CreateConfigRequest
{
}

#endregion

#region Files

/// <summary>
/// FileQuery：数据传输对象（src/backend/LunarXanadu.Core/Dtos/SystemDtos.cs）
/// </summary>
public class FileQuery : PagedQuery
{
    /// <summary>
    /// Extension 属性：扩展
    /// </summary>
    public string? Extension { get; set; }
}

/// <summary>
/// FileDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/SystemDtos.cs）
/// </summary>
public class FileDto
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// OriginalName 属性：Original 名称
    /// </summary>
    public string OriginalName { get; set; } = string.Empty;
    /// <summary>
    /// Extension 属性：扩展
    /// </summary>
    public string Extension { get; set; } = string.Empty;
    /// <summary>
    /// Size 属性：尺寸
    /// </summary>
    public long Size { get; set; }
    /// <summary>
    /// ContentType 属性：内容类型
    /// </summary>
    public string? ContentType { get; set; }
    /// <summary>
    /// Url 属性：链接
    /// </summary>
    public string Url { get; set; } = string.Empty;
    /// <summary>
    /// Provider 属性：提供方
    /// </summary>
    public string Provider { get; set; } = "local";
    /// <summary>
    /// CreateBy 属性：创建按
    /// </summary>
    public string? CreateBy { get; set; }
    /// <summary>
    /// CreateTime 属性：创建时间
    /// </summary>
    public DateTime CreateTime { get; set; }
}

#endregion
