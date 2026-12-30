using SqlSugar;

namespace LunarXanadu.Core.Entities;

public interface ITenantEntity
{
    long TenantId { get; set; }
}

public abstract class EntityBase : ITenantEntity
{
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    [SugarColumn(ColumnName = "tenant_id", IsNullable = false)]
    public long TenantId { get; set; } = 1;

    [SugarColumn(ColumnName = "create_by", Length = 64, IsNullable = false)]
    public string CreateBy { get; set; } = "system";

    [SugarColumn(ColumnName = "create_time", IsNullable = false)]
    public DateTime CreateTime { get; set; } = DateTime.Now;

    [SugarColumn(ColumnName = "update_by", Length = 64, IsNullable = true)]
    public string? UpdateBy { get; set; }

    [SugarColumn(ColumnName = "update_time", IsNullable = true)]
    public DateTime? UpdateTime { get; set; }

    [SugarColumn(ColumnName = "is_deleted", IsNullable = false)]
    public bool IsDeleted { get; set; }
}

[SugarTable("sys_user")]
[SugarIndex("ux_sys_user_account", nameof(Account), OrderByType.Asc, true)]
public class SysUser : EntityBase
{
    [SugarColumn(ColumnName = "account", Length = 64, IsNullable = false)]
    public string Account { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "password_hash", Length = 256, IsNullable = false)]
    public string PasswordHash { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "avatar", Length = 256, IsNullable = true)]
    public string? Avatar { get; set; }

    [SugarColumn(ColumnName = "email", Length = 128, IsNullable = true)]
    public string? Email { get; set; }

    [SugarColumn(ColumnName = "phone", Length = 32, IsNullable = true)]
    public string? Phone { get; set; }

    [SugarColumn(ColumnName = "gender", IsNullable = false)]
    public int Gender { get; set; }

    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    [SugarColumn(ColumnName = "org_id", IsNullable = true)]
    public long? OrgId { get; set; }

    [SugarColumn(ColumnName = "is_super_admin", IsNullable = false)]
    public bool IsSuperAdmin { get; set; }

    [SugarColumn(ColumnName = "remark", Length = 512, IsNullable = true)]
    public string? Remark { get; set; }

    [SugarColumn(ColumnName = "last_login_time", IsNullable = true)]
    public DateTime? LastLoginTime { get; set; }

    [SugarColumn(ColumnName = "last_login_ip", Length = 64, IsNullable = true)]
    public string? LastLoginIp { get; set; }

    [SugarColumn(ColumnName = "failed_login_count", IsNullable = false)]
    public int FailedLoginCount { get; set; }

    [SugarColumn(ColumnName = "lockout_end_time", IsNullable = true)]
    public DateTime? LockoutEndTime { get; set; }

    [SugarColumn(ColumnName = "password_changed_time", IsNullable = true)]
    public DateTime? PasswordChangedTime { get; set; }
}

[SugarTable("sys_role")]
[SugarIndex("ux_sys_role_code", nameof(Code), OrderByType.Asc, true)]
public class SysRole : EntityBase
{
    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "sort", IsNullable = false)]
    public int Sort { get; set; }

    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    [SugarColumn(ColumnName = "data_scope", IsNullable = false)]
    public int DataScope { get; set; } = 1;

    [SugarColumn(ColumnName = "remark", Length = 512, IsNullable = true)]
    public string? Remark { get; set; }
}

[SugarTable("sys_menu")]
public class SysMenu : GlobalEntityBase
{
    [SugarColumn(ColumnName = "parent_id", IsNullable = false)]
    public long ParentId { get; set; }

    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>1 目录，2 菜单，3 按钮</summary>
    [SugarColumn(ColumnName = "type", IsNullable = false)]
    public int Type { get; set; } = 2;

    [SugarColumn(ColumnName = "path", Length = 256, IsNullable = true)]
    public string? Path { get; set; }

    [SugarColumn(ColumnName = "component", Length = 256, IsNullable = true)]
    public string? Component { get; set; }

    [SugarColumn(ColumnName = "permission_code", Length = 128, IsNullable = true)]
    public string? PermissionCode { get; set; }

    [SugarColumn(ColumnName = "icon", Length = 64, IsNullable = true)]
    public string? Icon { get; set; }

    [SugarColumn(ColumnName = "sort", IsNullable = false)]
    public int Sort { get; set; }

    [SugarColumn(ColumnName = "visible", IsNullable = false)]
    public bool Visible { get; set; } = true;

    [SugarColumn(ColumnName = "keep_alive", IsNullable = false)]
    public bool KeepAlive { get; set; }

    [SugarColumn(ColumnName = "is_external", IsNullable = false)]
    public bool IsExternal { get; set; }

    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    [SugarColumn(ColumnName = "remark", Length = 512, IsNullable = true)]
    public string? Remark { get; set; }
}

[SugarTable("sys_org")]
[SugarIndex("ux_sys_org_code", nameof(Code), OrderByType.Asc, true)]
public class SysOrg : EntityBase
{
    [SugarColumn(ColumnName = "parent_id", IsNullable = false)]
    public long ParentId { get; set; }

    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "sort", IsNullable = false)]
    public int Sort { get; set; }

    [SugarColumn(ColumnName = "leader", Length = 64, IsNullable = true)]
    public string? Leader { get; set; }

    [SugarColumn(ColumnName = "phone", Length = 32, IsNullable = true)]
    public string? Phone { get; set; }

    [SugarColumn(ColumnName = "email", Length = 128, IsNullable = true)]
    public string? Email { get; set; }

    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    [SugarColumn(ColumnName = "remark", Length = 512, IsNullable = true)]
    public string? Remark { get; set; }
}

[SugarTable("sys_role_data_scope_org")]
[SugarIndex("ux_sys_role_data_scope_org", nameof(RoleId), OrderByType.Asc, nameof(OrgId), OrderByType.Asc, true)]
public class SysRoleDataScopeOrg
{
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    [SugarColumn(ColumnName = "role_id", IsNullable = false)]
    public long RoleId { get; set; }

    [SugarColumn(ColumnName = "org_id", IsNullable = false)]
    public long OrgId { get; set; }

    [SugarColumn(ColumnName = "create_time", IsNullable = false)]
    public DateTime CreateTime { get; set; } = DateTime.Now;
}

[SugarTable("sys_file")]
public class SysFile : EntityBase
{
    [SugarColumn(ColumnName = "original_name", Length = 256, IsNullable = false)]
    public string OriginalName { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "stored_name", Length = 128, IsNullable = false)]
    public string StoredName { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "extension", Length = 32, IsNullable = false)]
    public string Extension { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "size", IsNullable = false)]
    public long Size { get; set; }

    [SugarColumn(ColumnName = "content_type", Length = 128, IsNullable = true)]
    public string? ContentType { get; set; }

    [SugarColumn(ColumnName = "storage_path", Length = 512, IsNullable = false)]
    public string StoragePath { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "url", Length = 256, IsNullable = false)]
    public string Url { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "provider", Length = 32, IsNullable = false)]
    public string Provider { get; set; } = "local";
}

[SugarTable("sys_position")]
[SugarIndex("ux_sys_position_code", nameof(Code), OrderByType.Asc, true)]
public class SysPosition : EntityBase
{
    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "sort", IsNullable = false)]
    public int Sort { get; set; }

    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    [SugarColumn(ColumnName = "remark", Length = 512, IsNullable = true)]
    public string? Remark { get; set; }
}

[SugarTable("sys_user_position")]
[SugarIndex("ux_sys_user_position", nameof(UserId), OrderByType.Asc, nameof(PositionId), OrderByType.Asc, true)]
public class SysUserPosition
{
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    [SugarColumn(ColumnName = "user_id", IsNullable = false)]
    public long UserId { get; set; }

    [SugarColumn(ColumnName = "position_id", IsNullable = false)]
    public long PositionId { get; set; }

    [SugarColumn(ColumnName = "create_time", IsNullable = false)]
    public DateTime CreateTime { get; set; } = DateTime.Now;
}

[SugarTable("sys_user_role")]
[SugarIndex("ux_sys_user_role", nameof(UserId), OrderByType.Asc, nameof(RoleId), OrderByType.Asc, true)]
public class SysUserRole
{
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    [SugarColumn(ColumnName = "user_id", IsNullable = false)]
    public long UserId { get; set; }

    [SugarColumn(ColumnName = "role_id", IsNullable = false)]
    public long RoleId { get; set; }

    [SugarColumn(ColumnName = "create_time", IsNullable = false)]
    public DateTime CreateTime { get; set; } = DateTime.Now;
}

[SugarTable("sys_role_menu")]
[SugarIndex("ux_sys_role_menu", nameof(RoleId), OrderByType.Asc, nameof(MenuId), OrderByType.Asc, true)]
public class SysRoleMenu
{
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    [SugarColumn(ColumnName = "role_id", IsNullable = false)]
    public long RoleId { get; set; }

    [SugarColumn(ColumnName = "menu_id", IsNullable = false)]
    public long MenuId { get; set; }

    [SugarColumn(ColumnName = "create_time", IsNullable = false)]
    public DateTime CreateTime { get; set; } = DateTime.Now;
}

[SugarTable("sys_dict_type")]
[SugarIndex("ux_sys_dict_type_code", nameof(Code), OrderByType.Asc, true)]
public class SysDictType : EntityBase
{
    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    [SugarColumn(ColumnName = "remark", Length = 512, IsNullable = true)]
    public string? Remark { get; set; }
}

[SugarTable("sys_dict_data")]
public class SysDictData : EntityBase
{
    [SugarColumn(ColumnName = "type_code", Length = 64, IsNullable = false)]
    public string TypeCode { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "label", Length = 128, IsNullable = false)]
    public string Label { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "value", Length = 128, IsNullable = false)]
    public string Value { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "sort", IsNullable = false)]
    public int Sort { get; set; }

    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    [SugarColumn(ColumnName = "is_default", IsNullable = false)]
    public bool IsDefault { get; set; }

    [SugarColumn(ColumnName = "css_class", Length = 64, IsNullable = true)]
    public string? CssClass { get; set; }

    [SugarColumn(ColumnName = "remark", Length = 512, IsNullable = true)]
    public string? Remark { get; set; }
}

[SugarTable("sys_config")]
[SugarIndex("ux_sys_config_key", nameof(ConfigKey), OrderByType.Asc, true)]
public class SysConfig : EntityBase
{
    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "config_key", Length = 128, IsNullable = false)]
    public string ConfigKey { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "config_value", Length = 2048, IsNullable = true)]
    public string? ConfigValue { get; set; }

    [SugarColumn(ColumnName = "group_name", Length = 64, IsNullable = false)]
    public string GroupName { get; set; } = "default";

    [SugarColumn(ColumnName = "is_built_in", IsNullable = false)]
    public bool IsBuiltIn { get; set; }

    [SugarColumn(ColumnName = "remark", Length = 512, IsNullable = true)]
    public string? Remark { get; set; }
}

[SugarTable("sys_refresh_token")]
[SugarIndex("ux_sys_refresh_token_hash", nameof(TokenHash), OrderByType.Asc, true)]
public class SysRefreshToken
{
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    [SugarColumn(ColumnName = "user_id", IsNullable = false)]
    public long UserId { get; set; }

    [SugarColumn(ColumnName = "token_hash", Length = 128, IsNullable = false)]
    public string TokenHash { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "expires_at", IsNullable = false)]
    public DateTime ExpiresAt { get; set; }

    [SugarColumn(ColumnName = "is_revoked", IsNullable = false)]
    public bool IsRevoked { get; set; }

    [SugarColumn(ColumnName = "created_at", IsNullable = false)]
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    [SugarColumn(ColumnName = "revoked_at", IsNullable = true)]
    public DateTime? RevokedAt { get; set; }
}

[SugarTable("sys_login_log")]
public class SysLoginLog
{
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    [SugarColumn(ColumnName = "account", Length = 64, IsNullable = true)]
    public string? Account { get; set; }

    [SugarColumn(ColumnName = "user_name", Length = 64, IsNullable = true)]
    public string? UserName { get; set; }

    [SugarColumn(ColumnName = "ip", Length = 64, IsNullable = true)]
    public string? Ip { get; set; }

    [SugarColumn(ColumnName = "user_agent", Length = 512, IsNullable = true)]
    public string? UserAgent { get; set; }

    [SugarColumn(ColumnName = "success", IsNullable = false)]
    public bool Success { get; set; }

    [SugarColumn(ColumnName = "message", Length = 256, IsNullable = true)]
    public string? Message { get; set; }

    [SugarColumn(ColumnName = "login_time", IsNullable = false)]
    public DateTime LoginTime { get; set; } = DateTime.Now;

    [SugarColumn(ColumnName = "trace_id", Length = 64, IsNullable = true)]
    public string? TraceId { get; set; }
}

[SugarTable("sys_codegen_history")]
public class SysCodegenHistory
{
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    [SugarColumn(ColumnName = "table_name", Length = 128, IsNullable = false)]
    public string TableName { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "entity_name", Length = 128, IsNullable = false)]
    public string EntityName { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "module_name", Length = 64, IsNullable = false)]
    public string ModuleName { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "file_count", IsNullable = false)]
    public int FileCount { get; set; }

    [SugarColumn(ColumnName = "create_by", Length = 64, IsNullable = false)]
    public string CreateBy { get; set; } = "system";

    [SugarColumn(ColumnName = "create_time", IsNullable = false)]
    public DateTime CreateTime { get; set; } = DateTime.Now;
}

[SugarTable("sys_operation_log")]
public class SysOperationLog
{
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    [SugarColumn(ColumnName = "user_id", IsNullable = true)]
    public long? UserId { get; set; }

    [SugarColumn(ColumnName = "account", Length = 64, IsNullable = true)]
    public string? Account { get; set; }

    [SugarColumn(ColumnName = "module", Length = 64, IsNullable = true)]
    public string? Module { get; set; }

    [SugarColumn(ColumnName = "action", Length = 64, IsNullable = true)]
    public string? Action { get; set; }

    [SugarColumn(ColumnName = "http_method", Length = 16, IsNullable = true)]
    public string? HttpMethod { get; set; }

    [SugarColumn(ColumnName = "path", Length = 256, IsNullable = true)]
    public string? Path { get; set; }

    [SugarColumn(ColumnName = "request_summary", Length = 1024, IsNullable = true)]
    public string? RequestSummary { get; set; }

    [SugarColumn(ColumnName = "success", IsNullable = false)]
    public bool Success { get; set; }

    [SugarColumn(ColumnName = "status_code", IsNullable = false)]
    public int StatusCode { get; set; }

    [SugarColumn(ColumnName = "duration_ms", IsNullable = false)]
    public long DurationMs { get; set; }

    [SugarColumn(ColumnName = "ip", Length = 64, IsNullable = true)]
    public string? Ip { get; set; }

    [SugarColumn(ColumnName = "error_message", Length = 1024, IsNullable = true)]
    public string? ErrorMessage { get; set; }

    [SugarColumn(ColumnName = "trace_id", Length = 64, IsNullable = true)]
    public string? TraceId { get; set; }

    [SugarColumn(ColumnName = "create_time", IsNullable = false)]
    public DateTime CreateTime { get; set; } = DateTime.Now;
}
