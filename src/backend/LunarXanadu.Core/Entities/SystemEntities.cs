// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Entities/SystemEntities.cs（核心领域模型、DTO、通用配置与抽象接口）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using SqlSugar;

namespace LunarXanadu.Core.Entities;

/// <summary>
/// ITenantEntity：接口定义（src/backend/LunarXanadu.Core/Entities/SystemEntities.cs）
/// </summary>
public interface ITenantEntity
{
    /// <summary>
    /// 租户编号（ITenantEntity.TenantId）
    /// </summary>
    long TenantId { get; set; }
}

/// <summary>
/// EntityBase：类型定义（src/backend/LunarXanadu.Core/Entities/SystemEntities.cs）
/// </summary>
public abstract class EntityBase : ITenantEntity
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    /// <summary>
    /// TenantId 属性：租户编号
    /// </summary>
    [SugarColumn(ColumnName = "tenant_id", IsNullable = false)]
    public long TenantId { get; set; } = 1;

    /// <summary>
    /// CreateBy 属性：创建按
    /// </summary>
    [SugarColumn(ColumnName = "create_by", Length = 64, IsNullable = false)]
    public string CreateBy { get; set; } = "system";

    /// <summary>
    /// CreateTime 属性：创建时间
    /// </summary>
    [SugarColumn(ColumnName = "create_time", IsNullable = false)]
    public DateTime CreateTime { get; set; } = DateTime.Now;

    /// <summary>
    /// UpdateBy 属性：更新按
    /// </summary>
    [SugarColumn(ColumnName = "update_by", Length = 64, IsNullable = true)]
    public string? UpdateBy { get; set; }

    /// <summary>
    /// UpdateTime 属性：更新时间
    /// </summary>
    [SugarColumn(ColumnName = "update_time", IsNullable = true)]
    public DateTime? UpdateTime { get; set; }

    /// <summary>
    /// IsDeleted 属性：IsDeleted
    /// </summary>
    [SugarColumn(ColumnName = "is_deleted", IsNullable = false)]
    public bool IsDeleted { get; set; }
}

/// <summary>
/// SysUser：实体/领域模型（src/backend/LunarXanadu.Core/Entities/SystemEntities.cs）
/// </summary>
[SugarTable("sys_user")]
[SugarIndex("ux_sys_user_account", nameof(Account), OrderByType.Asc, true)]
public class SysUser : EntityBase
{
    /// <summary>
    /// Account 属性：账号
    /// </summary>
    [SugarColumn(ColumnName = "account", Length = 64, IsNullable = false)]
    public string Account { get; set; } = string.Empty;

    /// <summary>
    /// PasswordHash 属性：密码哈希
    /// </summary>
    [SugarColumn(ColumnName = "password_hash", Length = 256, IsNullable = false)]
    public string PasswordHash { get; set; } = string.Empty;

    /// <summary>
    /// Name 属性：名称
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Avatar 属性：头像
    /// </summary>
    [SugarColumn(ColumnName = "avatar", Length = 256, IsNullable = true)]
    public string? Avatar { get; set; }

    /// <summary>
    /// Email 属性：邮件
    /// </summary>
    [SugarColumn(ColumnName = "email", Length = 128, IsNullable = true)]
    public string? Email { get; set; }

    /// <summary>
    /// Phone 属性：电话
    /// </summary>
    [SugarColumn(ColumnName = "phone", Length = 32, IsNullable = true)]
    public string? Phone { get; set; }

    /// <summary>
    /// Gender 属性：性别
    /// </summary>
    [SugarColumn(ColumnName = "gender", IsNullable = false)]
    public int Gender { get; set; }

    /// <summary>
    /// Status 属性：状态
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    /// <summary>
    /// OrgId 属性：机构编号
    /// </summary>
    [SugarColumn(ColumnName = "org_id", IsNullable = true)]
    public long? OrgId { get; set; }

    /// <summary>
    /// IsSuperAdmin 属性：Is Super 管理员
    /// </summary>
    [SugarColumn(ColumnName = "is_super_admin", IsNullable = false)]
    public bool IsSuperAdmin { get; set; }

    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 512, IsNullable = true)]
    public string? Remark { get; set; }

    /// <summary>
    /// LastLoginTime 属性：Last 登录时间
    /// </summary>
    [SugarColumn(ColumnName = "last_login_time", IsNullable = true)]
    public DateTime? LastLoginTime { get; set; }

    /// <summary>
    /// LastLoginIp 属性：Last 登录 ip
    /// </summary>
    [SugarColumn(ColumnName = "last_login_ip", Length = 64, IsNullable = true)]
    public string? LastLoginIp { get; set; }

    /// <summary>
    /// FailedLoginCount 属性：失败登录数量
    /// </summary>
    [SugarColumn(ColumnName = "failed_login_count", IsNullable = false)]
    public int FailedLoginCount { get; set; }

    /// <summary>
    /// LockoutEndTime 属性：Lockout End 时间
    /// </summary>
    [SugarColumn(ColumnName = "lockout_end_time", IsNullable = true)]
    public DateTime? LockoutEndTime { get; set; }

    /// <summary>
    /// PasswordChangedTime 属性：密码 Changed 时间
    /// </summary>
    [SugarColumn(ColumnName = "password_changed_time", IsNullable = true)]
    public DateTime? PasswordChangedTime { get; set; }
}

/// <summary>
/// SysRole：实体/领域模型（src/backend/LunarXanadu.Core/Entities/SystemEntities.cs）
/// </summary>
[SugarTable("sys_role")]
[SugarIndex("ux_sys_role_code", nameof(Code), OrderByType.Asc, true)]
public class SysRole : EntityBase
{
    /// <summary>
    /// Code 属性：编码
    /// </summary>
    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// Name 属性：名称
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Sort 属性：排序
    /// </summary>
    [SugarColumn(ColumnName = "sort", IsNullable = false)]
    public int Sort { get; set; }

    /// <summary>
    /// Status 属性：状态
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    /// <summary>
    /// DataScope 属性：数据范围
    /// </summary>
    [SugarColumn(ColumnName = "data_scope", IsNullable = false)]
    public int DataScope { get; set; } = 1;

    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 512, IsNullable = true)]
    public string? Remark { get; set; }
}

/// <summary>
/// SysMenu：实体/领域模型（src/backend/LunarXanadu.Core/Entities/SystemEntities.cs）
/// </summary>
[SugarTable("sys_menu")]
public class SysMenu : GlobalEntityBase
{
    /// <summary>
    /// ParentId 属性：父级编号
    /// </summary>
    [SugarColumn(ColumnName = "parent_id", IsNullable = false)]
    public long ParentId { get; set; }

    /// <summary>
    /// Name 属性：名称
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>1 目录，2 菜单，3 按钮</summary>
    [SugarColumn(ColumnName = "type", IsNullable = false)]
    public int Type { get; set; } = 2;

    /// <summary>
    /// Path 属性：路径
    /// </summary>
    [SugarColumn(ColumnName = "path", Length = 256, IsNullable = true)]
    public string? Path { get; set; }

    /// <summary>
    /// Component 属性：Component
    /// </summary>
    [SugarColumn(ColumnName = "component", Length = 256, IsNullable = true)]
    public string? Component { get; set; }

    /// <summary>
    /// PermissionCode 属性：权限编码
    /// </summary>
    [SugarColumn(ColumnName = "permission_code", Length = 128, IsNullable = true)]
    public string? PermissionCode { get; set; }

    /// <summary>
    /// Icon 属性：Icon
    /// </summary>
    [SugarColumn(ColumnName = "icon", Length = 64, IsNullable = true)]
    public string? Icon { get; set; }

    /// <summary>
    /// Sort 属性：排序
    /// </summary>
    [SugarColumn(ColumnName = "sort", IsNullable = false)]
    public int Sort { get; set; }

    /// <summary>
    /// Visible 属性：显示状态
    /// </summary>
    [SugarColumn(ColumnName = "visible", IsNullable = false)]
    public bool Visible { get; set; } = true;

    /// <summary>
    /// KeepAlive 属性：Keep 存活
    /// </summary>
    [SugarColumn(ColumnName = "keep_alive", IsNullable = false)]
    public bool KeepAlive { get; set; }

    /// <summary>
    /// IsExternal 属性：IsExternal
    /// </summary>
    [SugarColumn(ColumnName = "is_external", IsNullable = false)]
    public bool IsExternal { get; set; }

    /// <summary>
    /// Status 属性：状态
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 512, IsNullable = true)]
    public string? Remark { get; set; }
}

/// <summary>
/// SysOrg：实体/领域模型（src/backend/LunarXanadu.Core/Entities/SystemEntities.cs）
/// </summary>
[SugarTable("sys_org")]
[SugarIndex("ux_sys_org_code", nameof(Code), OrderByType.Asc, true)]
public class SysOrg : EntityBase
{
    /// <summary>
    /// ParentId 属性：父级编号
    /// </summary>
    [SugarColumn(ColumnName = "parent_id", IsNullable = false)]
    public long ParentId { get; set; }

    /// <summary>
    /// Name 属性：名称
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Code 属性：编码
    /// </summary>
    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// Sort 属性：排序
    /// </summary>
    [SugarColumn(ColumnName = "sort", IsNullable = false)]
    public int Sort { get; set; }

    /// <summary>
    /// Leader 属性：Leader
    /// </summary>
    [SugarColumn(ColumnName = "leader", Length = 64, IsNullable = true)]
    public string? Leader { get; set; }

    /// <summary>
    /// Phone 属性：电话
    /// </summary>
    [SugarColumn(ColumnName = "phone", Length = 32, IsNullable = true)]
    public string? Phone { get; set; }

    /// <summary>
    /// Email 属性：邮件
    /// </summary>
    [SugarColumn(ColumnName = "email", Length = 128, IsNullable = true)]
    public string? Email { get; set; }

    /// <summary>
    /// Status 属性：状态
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 512, IsNullable = true)]
    public string? Remark { get; set; }
}

/// <summary>
/// SysRoleDataScopeOrg：实体/领域模型（src/backend/LunarXanadu.Core/Entities/SystemEntities.cs）
/// </summary>
[SugarTable("sys_role_data_scope_org")]
[SugarIndex("ux_sys_role_data_scope_org", nameof(RoleId), OrderByType.Asc, nameof(OrgId), OrderByType.Asc, true)]
public class SysRoleDataScopeOrg
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    /// <summary>
    /// RoleId 属性：角色编号
    /// </summary>
    [SugarColumn(ColumnName = "role_id", IsNullable = false)]
    public long RoleId { get; set; }

    /// <summary>
    /// OrgId 属性：机构编号
    /// </summary>
    [SugarColumn(ColumnName = "org_id", IsNullable = false)]
    public long OrgId { get; set; }

    /// <summary>
    /// CreateTime 属性：创建时间
    /// </summary>
    [SugarColumn(ColumnName = "create_time", IsNullable = false)]
    public DateTime CreateTime { get; set; } = DateTime.Now;
}

/// <summary>
/// SysFile：类型定义（src/backend/LunarXanadu.Core/Entities/SystemEntities.cs）
/// </summary>
[SugarTable("sys_file")]
public class SysFile : EntityBase
{
    /// <summary>
    /// OriginalName 属性：Original 名称
    /// </summary>
    [SugarColumn(ColumnName = "original_name", Length = 256, IsNullable = false)]
    public string OriginalName { get; set; } = string.Empty;

    /// <summary>
    /// StoredName 属性：Stored 名称
    /// </summary>
    [SugarColumn(ColumnName = "stored_name", Length = 128, IsNullable = false)]
    public string StoredName { get; set; } = string.Empty;

    /// <summary>
    /// Extension 属性：扩展
    /// </summary>
    [SugarColumn(ColumnName = "extension", Length = 32, IsNullable = false)]
    public string Extension { get; set; } = string.Empty;

    /// <summary>
    /// Size 属性：尺寸
    /// </summary>
    [SugarColumn(ColumnName = "size", IsNullable = false)]
    public long Size { get; set; }

    /// <summary>
    /// ContentType 属性：内容类型
    /// </summary>
    [SugarColumn(ColumnName = "content_type", Length = 128, IsNullable = true)]
    public string? ContentType { get; set; }

    /// <summary>
    /// StoragePath 属性：存储路径
    /// </summary>
    [SugarColumn(ColumnName = "storage_path", Length = 512, IsNullable = false)]
    public string StoragePath { get; set; } = string.Empty;

    /// <summary>
    /// Url 属性：链接
    /// </summary>
    [SugarColumn(ColumnName = "url", Length = 256, IsNullable = false)]
    public string Url { get; set; } = string.Empty;

    /// <summary>
    /// Provider 属性：提供方
    /// </summary>
    [SugarColumn(ColumnName = "provider", Length = 32, IsNullable = false)]
    public string Provider { get; set; } = "local";
}

/// <summary>
/// SysPosition：类型定义（src/backend/LunarXanadu.Core/Entities/SystemEntities.cs）
/// </summary>
[SugarTable("sys_position")]
[SugarIndex("ux_sys_position_code", nameof(Code), OrderByType.Asc, true)]
public class SysPosition : EntityBase
{
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Code 属性：编码
    /// </summary>
    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// Sort 属性：排序
    /// </summary>
    [SugarColumn(ColumnName = "sort", IsNullable = false)]
    public int Sort { get; set; }

    /// <summary>
    /// Status 属性：状态
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 512, IsNullable = true)]
    public string? Remark { get; set; }
}

/// <summary>
/// SysUserPosition：类型定义（src/backend/LunarXanadu.Core/Entities/SystemEntities.cs）
/// </summary>
[SugarTable("sys_user_position")]
[SugarIndex("ux_sys_user_position", nameof(UserId), OrderByType.Asc, nameof(PositionId), OrderByType.Asc, true)]
public class SysUserPosition
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    /// <summary>
    /// UserId 属性：用户编号
    /// </summary>
    [SugarColumn(ColumnName = "user_id", IsNullable = false)]
    public long UserId { get; set; }

    /// <summary>
    /// PositionId 属性：Position 编号
    /// </summary>
    [SugarColumn(ColumnName = "position_id", IsNullable = false)]
    public long PositionId { get; set; }

    /// <summary>
    /// CreateTime 属性：创建时间
    /// </summary>
    [SugarColumn(ColumnName = "create_time", IsNullable = false)]
    public DateTime CreateTime { get; set; } = DateTime.Now;
}

/// <summary>
/// SysUserRole：实体/领域模型（src/backend/LunarXanadu.Core/Entities/SystemEntities.cs）
/// </summary>
[SugarTable("sys_user_role")]
[SugarIndex("ux_sys_user_role", nameof(UserId), OrderByType.Asc, nameof(RoleId), OrderByType.Asc, true)]
public class SysUserRole
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    /// <summary>
    /// UserId 属性：用户编号
    /// </summary>
    [SugarColumn(ColumnName = "user_id", IsNullable = false)]
    public long UserId { get; set; }

    /// <summary>
    /// RoleId 属性：角色编号
    /// </summary>
    [SugarColumn(ColumnName = "role_id", IsNullable = false)]
    public long RoleId { get; set; }

    /// <summary>
    /// CreateTime 属性：创建时间
    /// </summary>
    [SugarColumn(ColumnName = "create_time", IsNullable = false)]
    public DateTime CreateTime { get; set; } = DateTime.Now;
}

/// <summary>
/// SysRoleMenu：实体/领域模型（src/backend/LunarXanadu.Core/Entities/SystemEntities.cs）
/// </summary>
[SugarTable("sys_role_menu")]
[SugarIndex("ux_sys_role_menu", nameof(RoleId), OrderByType.Asc, nameof(MenuId), OrderByType.Asc, true)]
public class SysRoleMenu
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    /// <summary>
    /// RoleId 属性：角色编号
    /// </summary>
    [SugarColumn(ColumnName = "role_id", IsNullable = false)]
    public long RoleId { get; set; }

    /// <summary>
    /// MenuId 属性：菜单编号
    /// </summary>
    [SugarColumn(ColumnName = "menu_id", IsNullable = false)]
    public long MenuId { get; set; }

    /// <summary>
    /// CreateTime 属性：创建时间
    /// </summary>
    [SugarColumn(ColumnName = "create_time", IsNullable = false)]
    public DateTime CreateTime { get; set; } = DateTime.Now;
}

/// <summary>
/// SysDictType：类型定义（src/backend/LunarXanadu.Core/Entities/SystemEntities.cs）
/// </summary>
[SugarTable("sys_dict_type")]
[SugarIndex("ux_sys_dict_type_code", nameof(Code), OrderByType.Asc, true)]
public class SysDictType : EntityBase
{
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Code 属性：编码
    /// </summary>
    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// Status 属性：状态
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 512, IsNullable = true)]
    public string? Remark { get; set; }
}

/// <summary>
/// SysDictData：类型定义（src/backend/LunarXanadu.Core/Entities/SystemEntities.cs）
/// </summary>
[SugarTable("sys_dict_data")]
public class SysDictData : EntityBase
{
    /// <summary>
    /// TypeCode 属性：类型编码
    /// </summary>
    [SugarColumn(ColumnName = "type_code", Length = 64, IsNullable = false)]
    public string TypeCode { get; set; } = string.Empty;

    /// <summary>
    /// Label 属性：标签
    /// </summary>
    [SugarColumn(ColumnName = "label", Length = 128, IsNullable = false)]
    public string Label { get; set; } = string.Empty;

    /// <summary>
    /// Value 属性：值
    /// </summary>
    [SugarColumn(ColumnName = "value", Length = 128, IsNullable = false)]
    public string Value { get; set; } = string.Empty;

    /// <summary>
    /// Sort 属性：排序
    /// </summary>
    [SugarColumn(ColumnName = "sort", IsNullable = false)]
    public int Sort { get; set; }

    /// <summary>
    /// Status 属性：状态
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    /// <summary>
    /// IsDefault 属性：IsDefault
    /// </summary>
    [SugarColumn(ColumnName = "is_default", IsNullable = false)]
    public bool IsDefault { get; set; }

    /// <summary>
    /// CssClass 属性：CssClass
    /// </summary>
    [SugarColumn(ColumnName = "css_class", Length = 64, IsNullable = true)]
    public string? CssClass { get; set; }

    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 512, IsNullable = true)]
    public string? Remark { get; set; }
}

/// <summary>
/// SysConfig：实体/领域模型（src/backend/LunarXanadu.Core/Entities/SystemEntities.cs）
/// </summary>
[SugarTable("sys_config")]
[SugarIndex("ux_sys_config_key", nameof(ConfigKey), OrderByType.Asc, true)]
public class SysConfig : EntityBase
{
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// ConfigKey 属性：配置密钥
    /// </summary>
    [SugarColumn(ColumnName = "config_key", Length = 128, IsNullable = false)]
    public string ConfigKey { get; set; } = string.Empty;

    /// <summary>
    /// ConfigValue 属性：配置值
    /// </summary>
    [SugarColumn(ColumnName = "config_value", Length = 2048, IsNullable = true)]
    public string? ConfigValue { get; set; }

    /// <summary>
    /// GroupName 属性：Group 名称
    /// </summary>
    [SugarColumn(ColumnName = "group_name", Length = 64, IsNullable = false)]
    public string GroupName { get; set; } = "default";

    /// <summary>
    /// IsBuiltIn 属性：Is Built 内
    /// </summary>
    [SugarColumn(ColumnName = "is_built_in", IsNullable = false)]
    public bool IsBuiltIn { get; set; }

    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 512, IsNullable = true)]
    public string? Remark { get; set; }
}

/// <summary>
/// SysRefreshToken：类型定义（src/backend/LunarXanadu.Core/Entities/SystemEntities.cs）
/// </summary>
[SugarTable("sys_refresh_token")]
[SugarIndex("ux_sys_refresh_token_hash", nameof(TokenHash), OrderByType.Asc, true)]
public class SysRefreshToken
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    /// <summary>
    /// UserId 属性：用户编号
    /// </summary>
    [SugarColumn(ColumnName = "user_id", IsNullable = false)]
    public long UserId { get; set; }

    /// <summary>
    /// TokenHash 属性：令牌哈希
    /// </summary>
    [SugarColumn(ColumnName = "token_hash", Length = 128, IsNullable = false)]
    public string TokenHash { get; set; } = string.Empty;

    /// <summary>
    /// ExpiresAt 属性：Expires 于
    /// </summary>
    [SugarColumn(ColumnName = "expires_at", IsNullable = false)]
    public DateTime ExpiresAt { get; set; }

    /// <summary>
    /// IsRevoked 属性：IsRevoked
    /// </summary>
    [SugarColumn(ColumnName = "is_revoked", IsNullable = false)]
    public bool IsRevoked { get; set; }

    /// <summary>
    /// CreatedAt 属性：Created 于
    /// </summary>
    [SugarColumn(ColumnName = "created_at", IsNullable = false)]
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    /// <summary>
    /// RevokedAt 属性：Revoked 于
    /// </summary>
    [SugarColumn(ColumnName = "revoked_at", IsNullable = true)]
    public DateTime? RevokedAt { get; set; }
}

/// <summary>
/// SysLoginLog：实体/领域模型（src/backend/LunarXanadu.Core/Entities/SystemEntities.cs）
/// </summary>
[SugarTable("sys_login_log")]
public class SysLoginLog
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    /// <summary>
    /// Account 属性：账号
    /// </summary>
    [SugarColumn(ColumnName = "account", Length = 64, IsNullable = true)]
    public string? Account { get; set; }

    /// <summary>
    /// UserName 属性：用户名称
    /// </summary>
    [SugarColumn(ColumnName = "user_name", Length = 64, IsNullable = true)]
    public string? UserName { get; set; }

    /// <summary>
    /// Ip 属性：Ip
    /// </summary>
    [SugarColumn(ColumnName = "ip", Length = 64, IsNullable = true)]
    public string? Ip { get; set; }

    /// <summary>
    /// UserAgent 属性：用户 Agent
    /// </summary>
    [SugarColumn(ColumnName = "user_agent", Length = 512, IsNullable = true)]
    public string? UserAgent { get; set; }

    /// <summary>
    /// Success 属性：成功
    /// </summary>
    [SugarColumn(ColumnName = "success", IsNullable = false)]
    public bool Success { get; set; }

    /// <summary>
    /// Message 属性：消息
    /// </summary>
    [SugarColumn(ColumnName = "message", Length = 256, IsNullable = true)]
    public string? Message { get; set; }

    /// <summary>
    /// LoginTime 属性：登录时间
    /// </summary>
    [SugarColumn(ColumnName = "login_time", IsNullable = false)]
    public DateTime LoginTime { get; set; } = DateTime.Now;

    /// <summary>
    /// TraceId 属性：链路编号
    /// </summary>
    [SugarColumn(ColumnName = "trace_id", Length = 64, IsNullable = true)]
    public string? TraceId { get; set; }
}

/// <summary>
/// SysCodegenHistory：实体/领域模型（src/backend/LunarXanadu.Core/Entities/SystemEntities.cs）
/// </summary>
[SugarTable("sys_codegen_history")]
public class SysCodegenHistory
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    /// <summary>
    /// TableName 属性：表名称
    /// </summary>
    [SugarColumn(ColumnName = "table_name", Length = 128, IsNullable = false)]
    public string TableName { get; set; } = string.Empty;

    /// <summary>
    /// EntityName 属性：实体名称
    /// </summary>
    [SugarColumn(ColumnName = "entity_name", Length = 128, IsNullable = false)]
    public string EntityName { get; set; } = string.Empty;

    /// <summary>
    /// ModuleName 属性：Module 名称
    /// </summary>
    [SugarColumn(ColumnName = "module_name", Length = 64, IsNullable = false)]
    public string ModuleName { get; set; } = string.Empty;

    /// <summary>
    /// FileCount 属性：文件数量
    /// </summary>
    [SugarColumn(ColumnName = "file_count", IsNullable = false)]
    public int FileCount { get; set; }

    /// <summary>
    /// CreateBy 属性：创建按
    /// </summary>
    [SugarColumn(ColumnName = "create_by", Length = 64, IsNullable = false)]
    public string CreateBy { get; set; } = "system";

    /// <summary>
    /// CreateTime 属性：创建时间
    /// </summary>
    [SugarColumn(ColumnName = "create_time", IsNullable = false)]
    public DateTime CreateTime { get; set; } = DateTime.Now;
}

/// <summary>
/// SysOperationLog：实体/领域模型（src/backend/LunarXanadu.Core/Entities/SystemEntities.cs）
/// </summary>
[SugarTable("sys_operation_log")]
public class SysOperationLog
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    /// <summary>
    /// UserId 属性：用户编号
    /// </summary>
    [SugarColumn(ColumnName = "user_id", IsNullable = true)]
    public long? UserId { get; set; }

    /// <summary>
    /// Account 属性：账号
    /// </summary>
    [SugarColumn(ColumnName = "account", Length = 64, IsNullable = true)]
    public string? Account { get; set; }

    /// <summary>
    /// Module 属性：Module
    /// </summary>
    [SugarColumn(ColumnName = "module", Length = 64, IsNullable = true)]
    public string? Module { get; set; }

    /// <summary>
    /// Action 属性：动作
    /// </summary>
    [SugarColumn(ColumnName = "action", Length = 64, IsNullable = true)]
    public string? Action { get; set; }

    /// <summary>
    /// HttpMethod 属性：HttpMethod
    /// </summary>
    [SugarColumn(ColumnName = "http_method", Length = 16, IsNullable = true)]
    public string? HttpMethod { get; set; }

    /// <summary>
    /// Path 属性：路径
    /// </summary>
    [SugarColumn(ColumnName = "path", Length = 256, IsNullable = true)]
    public string? Path { get; set; }

    /// <summary>
    /// RequestSummary 属性：请求汇总
    /// </summary>
    [SugarColumn(ColumnName = "request_summary", Length = 1024, IsNullable = true)]
    public string? RequestSummary { get; set; }

    /// <summary>
    /// Success 属性：成功
    /// </summary>
    [SugarColumn(ColumnName = "success", IsNullable = false)]
    public bool Success { get; set; }

    /// <summary>
    /// StatusCode 属性：状态编码
    /// </summary>
    [SugarColumn(ColumnName = "status_code", IsNullable = false)]
    public int StatusCode { get; set; }

    /// <summary>
    /// DurationMs 属性：DurationMs
    /// </summary>
    [SugarColumn(ColumnName = "duration_ms", IsNullable = false)]
    public long DurationMs { get; set; }

    /// <summary>
    /// Ip 属性：Ip
    /// </summary>
    [SugarColumn(ColumnName = "ip", Length = 64, IsNullable = true)]
    public string? Ip { get; set; }

    /// <summary>
    /// ErrorMessage 属性：错误消息
    /// </summary>
    [SugarColumn(ColumnName = "error_message", Length = 1024, IsNullable = true)]
    public string? ErrorMessage { get; set; }

    /// <summary>
    /// TraceId 属性：链路编号
    /// </summary>
    [SugarColumn(ColumnName = "trace_id", Length = 64, IsNullable = true)]
    public string? TraceId { get; set; }

    /// <summary>
    /// CreateTime 属性：创建时间
    /// </summary>
    [SugarColumn(ColumnName = "create_time", IsNullable = false)]
    public DateTime CreateTime { get; set; } = DateTime.Now;
}
