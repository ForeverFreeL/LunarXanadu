// ------------------------------------------------------------
// 文件说明：核心实体——系统基础域数据表模型与公共实体基类（用户、角色、菜单、机构、岗位、文件、字典、配置、刷新令牌及审计日志）。
// 主要职责：定义多租户业务实体的公共字段与租户过滤契约，并承载 RBAC 权限体系（用户-角色-菜单、角色自定义数据权限机构）、组织岗位、文件元数据、系统参数、刷新令牌、登录/操作日志和代码生成历史等核心数据结构。
// ------------------------------------------------------------
using SqlSugar;

namespace LunarXanadu.Core.Entities;

/// <summary>
/// 多租户实体标记接口。实现该接口的实体会被 SqlSugar 全局查询过滤器自动追加 tenant_id 条件，并在插入时由数据执行钩子自动填充当前租户编号；用于隔离各租户的业务数据。
/// </summary>
public interface ITenantEntity
{
    /// <summary>
    /// 所属租户主键，默认值为 1（平台默认租户）；插入时由 SqlSugar AOP 自动写入当前租户上下文，查询时用于全局租户过滤。
    /// </summary>
    long TenantId { get; set; }
}

/// <summary>
/// 租户级业务实体公共基类。实现 ITenantEntity 并统一提供自增主键、租户编号、创建/修改审计字段及逻辑删除标记；除特别说明外，继承该基类的表均参与全局租户过滤，业务查询需自行过滤 IsDeleted。
/// </summary>
public abstract class EntityBase : ITenantEntity
{
    /// <summary>
    /// 数据库自增主键，作为业务表记录的唯一标识及内部关联外键。
    /// </summary>
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    /// <summary>
    /// 所属租户主键，默认值为 1 表示平台默认租户；保存时由 SqlSugar AOP 自动写入当前租户上下文，查询时全局过滤器按该字段隔离租户数据。
    /// </summary>
    [SugarColumn(ColumnName = "tenant_id", IsNullable = false)]
    public long TenantId { get; set; } = 1;

    /// <summary>
    /// 创建该记录的操作账号或系统标识，未显式赋值时默认使用 system；部分日志或关联表也用它保存触发来源（如定时任务日志记录操作账号或 schedule）。
    /// </summary>
    [SugarColumn(ColumnName = "create_by", Length = 64, IsNullable = false)]
    public string CreateBy { get; set; } = "system";

    /// <summary>
    /// 记录首次创建时的本地时间，未赋值时默认取当前时间，用于排序、审计和归档窗口判断。
    /// </summary>
    [SugarColumn(ColumnName = "create_time", IsNullable = false)]
    public DateTime CreateTime { get; set; } = DateTime.Now;

    /// <summary>
    /// 最近一次修改记录的操作账号或系统标识；创建后尚未修改时为 null。
    /// </summary>
    [SugarColumn(ColumnName = "update_by", Length = 64, IsNullable = true)]
    public string? UpdateBy { get; set; }

    /// <summary>
    /// 最近一次修改记录的本地时间；创建后尚未修改时为 null。
    /// </summary>
    [SugarColumn(ColumnName = "update_time", IsNullable = true)]
    public DateTime? UpdateTime { get; set; }

    /// <summary>
    /// 逻辑删除标记：false 表示有效记录，true 表示已软删除；业务查询需显式过滤，关联表清理与唯一性校验口径由对应服务决定。
    /// </summary>
    [SugarColumn(ColumnName = "is_deleted", IsNullable = false)]
    public bool IsDeleted { get; set; }
}

/// <summary>
/// 系统用户（sys_user）。平台登录主体，保存账号凭证、基本资料、启用状态、所属机构与超级管理员标记；账号唯一，登录失败累计达到阈值会临时锁定，登录成功或改密会清空失败计数并记录最后登录信息。
/// </summary>
[SugarTable("sys_user")]
[SugarIndex("ux_sys_user_account", nameof(TenantId), OrderByType.Asc, nameof(Account), OrderByType.Asc, true)]
public class SysUser : EntityBase
{
    /// <summary>
    /// 登录账号，与所属租户 TenantId 组成唯一索引 ux_sys_user_account：同一租户内账号唯一，不同租户之间账号允许重复；
    /// 登录时按账号跨租户候选用密码匹配唯一租户，创建后通常不修改。
    /// </summary>
    [SugarColumn(ColumnName = "account", Length = 64, IsNullable = false)]
    public string Account { get; set; } = string.Empty;

    /// <summary>
    /// 密码哈希值（由 IPasswordHasher 使用 PBKDF2 等算法生成，不保存明文）；第三方自动注册用户写入随机不可知密码的哈希，防止本地密码登录冒用。
    /// </summary>
    [SugarColumn(ColumnName = "password_hash", Length = 256, IsNullable = false)]
    public string PasswordHash { get; set; } = string.Empty;

    /// <summary>
    /// 用户显示姓名，用于列表、消息发送人、审批人等场景展示；为空时部分业务回退显示账号。
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 用户头像地址（可为相对路径或外部 URL），用于个人中心与导航栏展示，可为空。
    /// </summary>
    [SugarColumn(ColumnName = "avatar", Length = 256, IsNullable = true)]
    public string? Avatar { get; set; }

    /// <summary>
    /// 联系邮箱地址，可为空，最长 128 字符；用于资料展示与通知场景，不强制唯一。
    /// </summary>
    [SugarColumn(ColumnName = "email", Length = 128, IsNullable = true)]
    public string? Email { get; set; }

    /// <summary>
    /// 联系电话或手机号，可为空，最长 32 字符；管理端列表与导出时可按脱敏配置进行掩码显示。
    /// </summary>
    [SugarColumn(ColumnName = "phone", Length = 32, IsNullable = true)]
    public string? Phone { get; set; }

    /// <summary>
    /// 性别编码：0 未知（默认）、1 男、2 女；用于个人资料展示及导入导出时与中文文本互转。
    /// </summary>
    [SugarColumn(ColumnName = "gender", IsNullable = false)]
    public int Gender { get; set; }

    /// <summary>
    /// 账号启用状态：1 启用（允许登录并参与权限、消息接收等），0 禁用；超级管理员账号禁止被禁用或删除。
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    /// <summary>
    /// 所属机构主键（SysOrg.Id），可为空；数据权限计算会基于该机构及下级机构确定可见数据范围。
    /// </summary>
    [SugarColumn(ColumnName = "org_id", IsNullable = true)]
    public long? OrgId { get; set; }

    /// <summary>
    /// 是否为平台超级管理员：true 时跳过角色权限明细直接拥有全部权限与全部数据范围，并可跨租户管理；系统初始化时设置，普通编辑不可修改。
    /// </summary>
    [SugarColumn(ColumnName = "is_super_admin", IsNullable = false)]
    public bool IsSuperAdmin { get; set; }

    /// <summary>
    /// 用户备注或补充说明，最长 512 字符，可为空。
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 512, IsNullable = true)]
    public string? Remark { get; set; }

    /// <summary>
    /// 最近一次成功登录的时间；从未成功登录时为 null，用于用户列表与安全审计展示。
    /// </summary>
    [SugarColumn(ColumnName = "last_login_time", IsNullable = true)]
    public DateTime? LastLoginTime { get; set; }

    /// <summary>
    /// 最近一次成功登录的客户端 IP 地址，可为空，用于登录安全审计。
    /// </summary>
    [SugarColumn(ColumnName = "last_login_ip", Length = 64, IsNullable = true)]
    public string? LastLoginIp { get; set; }

    /// <summary>
    /// 当前连续登录失败次数：登录失败时递增，达到安全配置的最大尝试次数后触发临时锁定；登录成功、锁定期满自动解锁或重置密码时清零。
    /// </summary>
    [SugarColumn(ColumnName = "failed_login_count", IsNullable = false)]
    public int FailedLoginCount { get; set; }

    /// <summary>
    /// 账号临时锁定截止时间；存在且晚于当前时间时拒绝登录，到期后首次登录会清除锁定并清零失败次数；未锁定为 null。
    /// </summary>
    [SugarColumn(ColumnName = "lockout_end_time", IsNullable = true)]
    public DateTime? LockoutEndTime { get; set; }

    /// <summary>
    /// 最近一次修改或重置密码的时间，用户创建时也会初始化为当前时间；用于密码过期策略判断，缺失时回退账号创建时间。
    /// </summary>
    [SugarColumn(ColumnName = "password_changed_time", IsNullable = true)]
    public DateTime? PasswordChangedTime { get; set; }

    /// <summary>
    /// 是否需要强制修改密码：管理员新建用户或重置密码且安全策略开启 ForceChangeOnFirstLogin 时置为 true，
    /// 用户登录成功后返回 PasswordExpired=true 触发前端强制改密，并在修改密码成功时清零。
    /// </summary>
    [SugarColumn(ColumnName = "must_change_password", IsNullable = false)]
    public bool MustChangePassword { get; set; }
}

/// <summary>
/// 系统角色（sys_role）。权限与数据范围载体：必须绑定所属机构（OrgId）并受全局租户过滤器约束；通过 SysRoleMenu 绑定可访问菜单和按钮权限码，通过 DataScope 控制数据可见范围，自定义范围使用 SysRoleDataScopeOrg；编码全表唯一，内置 super_admin 角色禁止改名、禁用和删除。
/// </summary>
[SugarTable("sys_role")]
[SugarIndex("ux_sys_role_code", nameof(Code), OrderByType.Asc, true)]
public class SysRole : EntityBase
{
    /// <summary>
    /// 角色业务编码，数据库建有唯一索引 ux_sys_role_code（包含软删除记录）；内置超级管理员角色使用固定编码 super_admin 并受服务层保护。
    /// </summary>
    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 角色显示名称，用于角色列表与用户分配角色时展示。
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 所属机构主键（SysOrg.Id）：角色必须绑定当前租户内未删除机构，新增/编辑角色时由服务端校验机构有效性，
    /// 历史角色由迁移脚本回填至租户根机构；实体随全局租户过滤器隔离，不跨租户引用机构。
    /// </summary>
    [SugarColumn(ColumnName = "org_id", IsNullable = false)]
    public long OrgId { get; set; }

    /// <summary>
    /// 角色列表排序值，数值越小越靠前，列表按 Sort 升序、Id 升序排列。
    /// </summary>
    [SugarColumn(ColumnName = "sort", IsNullable = false)]
    public int Sort { get; set; }

    /// <summary>
    /// 角色启用状态：1 启用、0 禁用；只有未删除且启用的角色才参与权限计算与数据范围合并。
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    /// <summary>
    /// 数据权限范围类型：1 全部数据、2 本机构及所有下级机构、3 仅本机构、4 仅本人、5 自定义机构（取 SysRoleDataScopeOrg 中该角色绑定的机构集合）；多角色权限按并集合并。
    /// </summary>
    [SugarColumn(ColumnName = "data_scope", IsNullable = false)]
    public int DataScope { get; set; } = 1;

    /// <summary>
    /// 角色职责或授权范围说明，最长 512 字符，可为空。
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 512, IsNullable = true)]
    public string? Remark { get; set; }
}

/// <summary>
/// 菜单资源（sys_menu，平台级全局表，不按租户隔离）。以 ParentId 构成树形的前端路由与按钮权限点：类型 1 是目录、2 是页面菜单、3 是按钮权限；按钮必须配置权限码，菜单必须配置路由与组件路径，用于前端动态路由和后端权限码匹配。
/// </summary>
[SugarTable("sys_menu")]
public class SysMenu : GlobalEntityBase
{
    /// <summary>
    /// 父菜单主键，0 表示根节点；父节点必须存在、未删除且不能是按钮，同时禁止指向自身或后代以避免树形环。
    /// </summary>
    [SugarColumn(ColumnName = "parent_id", IsNullable = false)]
    public long ParentId { get; set; }

    /// <summary>
    /// 菜单、目录或按钮的显示名称，用于侧边导航、面包屑与权限树展示。
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 菜单节点类型：1 目录（分组导航，路径与组件可为空）、2 页面菜单（必须同时配置 Path 与 Component）、3 按钮（叶子权限点，必须配置 PermissionCode，不能拥有子节点）。
    /// </summary>
    [SugarColumn(ColumnName = "type", IsNullable = false)]
    public int Type { get; set; } = 2;

    /// <summary>
    /// 前端路由访问路径（例如 /system/user），页面菜单必填；目录可选，按钮通常为空，前端据此注册路由。
    /// </summary>
    [SugarColumn(ColumnName = "path", Length = 256, IsNullable = true)]
    public string? Path { get; set; }

    /// <summary>
    /// 前端视图组件路径（例如 system/user/index，对应 src/views 下的视图），页面菜单必填；目录和按钮通常为空。
    /// </summary>
    [SugarColumn(ColumnName = "component", Length = 256, IsNullable = true)]
    public string? Component { get; set; }

    /// <summary>
    /// 权限授权码（例如 system:user:list、system:user:create）；按钮节点必填，菜单、目录可选。权限服务只收集启用菜单上的非空权限码并忽略大小写去重。
    /// </summary>
    [SugarColumn(ColumnName = "permission_code", Length = 128, IsNullable = true)]
    public string? PermissionCode { get; set; }

    /// <summary>
    /// 前端菜单图标名称（Ant Design 图标组件名，例如 UserOutlined），可为空。
    /// </summary>
    [SugarColumn(ColumnName = "icon", Length = 64, IsNullable = true)]
    public string? Icon { get; set; }

    /// <summary>
    /// 同级菜单排序值，数值越小越靠前；菜单树与列表均按 Sort 升序、Id 升序排列。
    /// </summary>
    [SugarColumn(ColumnName = "sort", IsNullable = false)]
    public int Sort { get; set; }

    /// <summary>
    /// 是否在侧边导航栏显示：true 显示，false 隐藏；隐藏菜单仍可被前端路由或权限点使用。
    /// </summary>
    [SugarColumn(ColumnName = "visible", IsNullable = false)]
    public bool Visible { get; set; } = true;

    /// <summary>
    /// 前端路由是否启用页面缓存（keep-alive）：true 切换页面时保留组件状态，false 不缓存。
    /// </summary>
    [SugarColumn(ColumnName = "keep_alive", IsNullable = false)]
    public bool KeepAlive { get; set; }

    /// <summary>
    /// 是否外部链接菜单：true 表示该菜单指向外部地址而非内部视图组件，用于前端外链菜单逻辑；普通内部菜单为 false。
    /// </summary>
    [SugarColumn(ColumnName = "is_external", IsNullable = false)]
    public bool IsExternal { get; set; }

    /// <summary>
    /// 页面是否启用软删除：true 表示该页面业务数据删除时采用标记删除并保留历史记录，false 表示普通删除模式；默认 false。
    /// </summary>
    [SugarColumn(ColumnName = "soft_delete", IsNullable = false)]
    public bool SoftDelete { get; set; }

    /// <summary>
    /// 关联的在线表单定义主键（SysFormDef.Id），可为空：页面菜单关联后打开对应在线表单内容，
    /// 按钮权限节点关联后点击按钮以弹窗打开对应在线表单；目录节点不关联表单。
    /// </summary>
    [SugarColumn(ColumnName = "form_def_id", IsNullable = true)]
    public long? FormDefId { get; set; }

    /// <summary>
    /// 菜单启用状态：1 启用、0 禁用；权限计算仅统计未删除且启用菜单上的权限码，禁用菜单不产生授权。
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    /// <summary>
    /// 菜单用途或维护备注，最长 512 字符，可为空。
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 512, IsNullable = true)]
    public string? Remark { get; set; }

    /// <summary>
    /// 编码规则绑定的业务数据表名（SQLite 实际表名）；为空表示该页面菜单未配置编码规则。
    /// </summary>
    [SugarColumn(ColumnName = "code_table", Length = 128, IsNullable = true)]
    public string? CodeTable { get; set; }

    /// <summary>
    /// 自动生成编码写入的目标字段名，必须是 CodeTable 对应数据表中的真实字段；为空表示未配置编码规则。
    /// </summary>
    [SugarColumn(ColumnName = "code_field", Length = 128, IsNullable = true)]
    public string? CodeField { get; set; }

    /// <summary>
    /// 编码规则中选中用于组成编码的字段名列表，以 JSON 数组文本存储（如 ["name","category"]），供编辑弹窗回显。
    /// </summary>
    [SugarColumn(ColumnName = "code_fields", ColumnDataType = "TEXT", IsNullable = true)]
    public string? CodeFieldsJson { get; set; }

    /// <summary>
    /// 可自定义的编码规则模板，支持 {字段名}、{yyyyMMdd} 等日期占位符以及 {seq:4} 流水号占位符，最长 512 字符。
    /// </summary>
    [SugarColumn(ColumnName = "code_rule", Length = 512, IsNullable = true)]
    public string? CodeRule { get; set; }

    /// <summary>
    /// 菜单绑定的数据对象类型：table 表示数据表、view 表示数据库视图、为空表示未绑定；
    /// 打印模板绑定菜单后通过该数据源读取字段与记录数据。
    /// </summary>
    [SugarColumn(ColumnName = "data_source_type", Length = 16, IsNullable = true)]
    public string? DataSourceType { get; set; }

    /// <summary>
    /// 菜单绑定的数据表名或数据库视图名（SQLite 实际对象名），仅当 DataSourceType 非空时生效。
    /// </summary>
    [SugarColumn(ColumnName = "data_source_name", Length = 128, IsNullable = true)]
    public string? DataSourceName { get; set; }
}

/// <summary>
/// 编码规则流水号表（sys_code_sequence），按菜单与重置周期（当前为 yyyyMMdd）持久化当前递增序号，保证 {seq:N} 占位符生成的编码在重启后仍连续不重复。
/// </summary>
[SugarTable("sys_code_sequence")]
[SugarIndex("ux_sys_code_sequence_menu_key", nameof(MenuId), OrderByType.Asc, nameof(SequenceKey), OrderByType.Asc, true)]
public class SysCodeSequence
{
    /// <summary>
    /// 流水号记录自增主键。
    /// </summary>
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    /// <summary>
    /// 所属菜单主键编号（SysMenu.Id），不同菜单各自维护独立流水号。
    /// </summary>
    [SugarColumn(ColumnName = "menu_id", IsNullable = false)]
    public long MenuId { get; set; }

    /// <summary>
    /// 流水号周期键，当前按自然日 yyyyMMdd 分隔，实现每日从 1 重新计数。
    /// </summary>
    [SugarColumn(ColumnName = "sequence_key", Length = 32, IsNullable = false)]
    public string SequenceKey { get; set; } = string.Empty;

    /// <summary>
    /// 该周期内最近一次生成并占用的流水号值。
    /// </summary>
    [SugarColumn(ColumnName = "current_value", IsNullable = false)]
    public int CurrentValue { get; set; }

    /// <summary>
    /// 最近一次更新流水号的时间，便于审计与后续清理历史周期数据。
    /// </summary>
    [SugarColumn(ColumnName = "update_time", IsNullable = false)]
    public DateTime UpdateTime { get; set; } = DateTime.Now;
}

/// <summary>
/// 组织机构（sys_org）。以 ParentId 构成机构树，用于用户归属和数据权限范围划分；编码建有唯一索引，数据权限会按该树计算“本机构及所有下级机构”。
/// </summary>
[SugarTable("sys_org")]
[SugarIndex("ux_sys_org_code", nameof(TenantId), OrderByType.Asc, nameof(Code), OrderByType.Asc, true)]
public class SysOrg : EntityBase
{
    /// <summary>
    /// 父机构主键，0 表示顶级机构；用于构建机构树以及数据权限中查找下级机构。
    /// </summary>
    [SugarColumn(ColumnName = "parent_id", IsNullable = false)]
    public long ParentId { get; set; }

    /// <summary>
    /// 机构名称，用于机构树、用户归属展示及审批、消息等场景。
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 机构业务编码，数据库建有唯一索引 ux_sys_org_code，用于唯一识别与外部系统对接。
    /// </summary>
    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 同级机构排序值，数值越小越靠前。
    /// </summary>
    [SugarColumn(ColumnName = "sort", IsNullable = false)]
    public int Sort { get; set; }

    /// <summary>
    /// 机构负责人姓名或称呼，最长 64 字符，可为空，仅用于机构信息展示。
    /// </summary>
    [SugarColumn(ColumnName = "leader", Length = 64, IsNullable = true)]
    public string? Leader { get; set; }

    /// <summary>
    /// 机构联系电话，可为空，最长 32 字符。
    /// </summary>
    [SugarColumn(ColumnName = "phone", Length = 32, IsNullable = true)]
    public string? Phone { get; set; }

    /// <summary>
    /// 机构联系邮箱，可为空，最长 128 字符。
    /// </summary>
    [SugarColumn(ColumnName = "email", Length = 128, IsNullable = true)]
    public string? Email { get; set; }

    /// <summary>
    /// 机构启用状态：1 启用、0 停用；停用机构保留历史关联，主要用于展示与选择过滤。
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    /// <summary>
    /// 机构说明或备注，最长 512 字符，可为空。
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 512, IsNullable = true)]
    public string? Remark { get; set; }
}

/// <summary>
/// 角色自定义数据范围机构关联（sys_role_data_scope_org）。仅当角色 DataScope 为 5（自定义机构）时使用，表示该角色可查看这些指定机构的数据；RoleId 与 OrgId 建有唯一索引，修改数据范围时整体替换，角色删除时物理清理。
/// </summary>
[SugarTable("sys_role_data_scope_org")]
[SugarIndex("ux_sys_role_data_scope_org", nameof(RoleId), OrderByType.Asc, nameof(OrgId), OrderByType.Asc, true)]
public class SysRoleDataScopeOrg
{
    /// <summary>
    /// 数据库自增主键，仅用于唯一标识关联记录。
    /// </summary>
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    /// <summary>
    /// 角色主键（SysRole.Id），关联到具体角色。
    /// </summary>
    [SugarColumn(ColumnName = "role_id", IsNullable = false)]
    public long RoleId { get; set; }

    /// <summary>
    /// 被授权的机构主键（SysOrg.Id），表示该角色可见该机构的数据。
    /// </summary>
    [SugarColumn(ColumnName = "org_id", IsNullable = false)]
    public long OrgId { get; set; }

    /// <summary>
    /// 关联记录创建时间，默认取当前时间；该表没有修改与软删除字段，变更时采用先删后插全量替换。
    /// </summary>
    [SugarColumn(ColumnName = "create_time", IsNullable = false)]
    public DateTime CreateTime { get; set; } = DateTime.Now;
}

/// <summary>
/// 文件元数据（sys_file）。记录通过文件服务上传的文件信息与存储位置，支持本地磁盘和 MinIO 对象存储；物理文件按 yyyyMM/GUID 加扩展名存储，删除记录采用逻辑删除并尽力清理物理或对象文件，下载地址统一为 /api/system/files/{id}/download。
/// </summary>
[SugarTable("sys_file")]
public class SysFile : EntityBase
{
    /// <summary>
    /// 上传时的原始文件名（仅保留文件名部分并截断到 240 字符，防止路径注入与列溢出），用于下载展示和列表搜索。
    /// </summary>
    [SugarColumn(ColumnName = "original_name", Length = 256, IsNullable = false)]
    public string OriginalName { get; set; } = string.Empty;

    /// <summary>
    /// 实际存储文件名，格式为 32 位 GUID 加小写扩展名，用于避免重名覆盖、特殊字符和路径注入。
    /// </summary>
    [SugarColumn(ColumnName = "stored_name", Length = 128, IsNullable = false)]
    public string StoredName { get; set; } = string.Empty;

    /// <summary>
    /// 文件扩展名，统一为带点的小写形式（如 .pdf、.png），用于上传白名单校验和按扩展名筛选。
    /// </summary>
    [SugarColumn(ColumnName = "extension", Length = 32, IsNullable = false)]
    public string Extension { get; set; } = string.Empty;

    /// <summary>
    /// 文件字节数，上传时由请求内容长度传入，必须大于 0 且不超过配置的大小上限。
    /// </summary>
    [SugarColumn(ColumnName = "size", IsNullable = false)]
    public long Size { get; set; }

    /// <summary>
    /// 文件 MIME 类型（如 application/pdf、image/png），上传未声明时默认 application/octet-stream，下载时写入响应。
    /// </summary>
    [SugarColumn(ColumnName = "content_type", Length = 128, IsNullable = true)]
    public string? ContentType { get; set; }

    /// <summary>
    /// 文件在存储后端中的相对路径，格式为 yyyyMM/{StoredName}，交由当前 IFileStorageProvider（本地根目录或 MinIO bucket）读写。
    /// </summary>
    [SugarColumn(ColumnName = "storage_path", Length = 512, IsNullable = false)]
    public string StoragePath { get; set; } = string.Empty;

    /// <summary>
    /// 文件下载访问地址，上传落库后回填为 /api/system/files/{自增Id}/download。
    /// </summary>
    [SugarColumn(ColumnName = "url", Length = 256, IsNullable = false)]
    public string Url { get; set; } = string.Empty;

    /// <summary>
    /// 上传时实际使用的存储提供方名称（由 IFileStorageProvider.Name 提供，通常为 local 或 minio），用于区分文件所在存储后端。
    /// </summary>
    [SugarColumn(ColumnName = "provider", Length = 32, IsNullable = false)]
    public string Provider { get; set; } = "local";

    /// <summary>
    /// 文件关联的业务对象类型（多态关联，例如 form_data、pay_order、approval_instance），为空表示未关联业务对象。
    /// </summary>
    [SugarColumn(ColumnName = "biz_type", Length = 64, IsNullable = true)]
    public string? BizType { get; set; }

    /// <summary>
    /// 文件关联的业务对象主键（与 BizType 共同定位业务记录），为空表示未关联业务对象。
    /// </summary>
    [SugarColumn(ColumnName = "biz_id", IsNullable = true)]
    public long? BizId { get; set; }

    /// <summary>
    /// 文件夹上传时保留的父级目录相对路径（例如「制度文件/财务」），仅作展示与检索元数据，不参与底层存储路径拼接；单个文件上传时为空。
    /// </summary>
    [SugarColumn(ColumnName = "relative_path", Length = 512, IsNullable = true)]
    public string? RelativePath { get; set; }
}

/// <summary>
/// 岗位（sys_position）。定义组织内可分配的职务或岗位字典，用户通过 SysUserPosition 多对多关联岗位；编码建有唯一索引。
/// </summary>
[SugarTable("sys_position")]
[SugarIndex("ux_sys_position_code", nameof(Code), OrderByType.Asc, true)]
public class SysPosition : EntityBase
{
    /// <summary>
    /// 岗位名称（如总经理、开发工程师），用于岗位管理与用户岗位分配展示。
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 岗位业务编码，数据库建有唯一索引 ux_sys_position_code，用于系统识别与对接。
    /// </summary>
    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 岗位列表排序值，数值越小越靠前。
    /// </summary>
    [SugarColumn(ColumnName = "sort", IsNullable = false)]
    public int Sort { get; set; }

    /// <summary>
    /// 岗位启用状态：1 启用、0 停用；停用岗位不再作为新分配推荐，历史关联保留。
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    /// <summary>
    /// 岗位职责或备注，最长 512 字符，可为空。
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 512, IsNullable = true)]
    public string? Remark { get; set; }
}

/// <summary>
/// 用户-岗位关联（sys_user_position）。多对多关联用户与岗位，UserId 与 PositionId 建有唯一索引；用户保存时按需全量同步岗位关联。
/// </summary>
[SugarTable("sys_user_position")]
[SugarIndex("ux_sys_user_position", nameof(UserId), OrderByType.Asc, nameof(PositionId), OrderByType.Asc, true)]
public class SysUserPosition
{
    /// <summary>
    /// 数据库自增主键，仅用于唯一标识关联记录。
    /// </summary>
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    /// <summary>
    /// 用户主键（SysUser.Id）。
    /// </summary>
    [SugarColumn(ColumnName = "user_id", IsNullable = false)]
    public long UserId { get; set; }

    /// <summary>
    /// 岗位主键（SysPosition.Id）。
    /// </summary>
    [SugarColumn(ColumnName = "position_id", IsNullable = false)]
    public long PositionId { get; set; }

    /// <summary>
    /// 关联建立时间，默认取当前时间；解除关联时物理删除记录。
    /// </summary>
    [SugarColumn(ColumnName = "create_time", IsNullable = false)]
    public DateTime CreateTime { get; set; } = DateTime.Now;
}

/// <summary>
/// 用户-角色关联（sys_user_role）。多对多关联用户与角色，UserId 与 RoleId 建有唯一索引；角色分配变化后相关用户权限缓存会失效并重新计算。
/// </summary>
[SugarTable("sys_user_role")]
[SugarIndex("ux_sys_user_role", nameof(UserId), OrderByType.Asc, nameof(RoleId), OrderByType.Asc, true)]
public class SysUserRole
{
    /// <summary>
    /// 数据库自增主键，仅用于唯一标识关联记录。
    /// </summary>
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    /// <summary>
    /// 用户主键（SysUser.Id）。
    /// </summary>
    [SugarColumn(ColumnName = "user_id", IsNullable = false)]
    public long UserId { get; set; }

    /// <summary>
    /// 角色主键（SysRole.Id）。
    /// </summary>
    [SugarColumn(ColumnName = "role_id", IsNullable = false)]
    public long RoleId { get; set; }

    /// <summary>
    /// 关联建立时间，默认取当前时间；解除角色时物理删除关联记录。
    /// </summary>
    [SugarColumn(ColumnName = "create_time", IsNullable = false)]
    public DateTime CreateTime { get; set; } = DateTime.Now;
}

/// <summary>
/// 角色-菜单授权关联（sys_role_menu）。多对多关联角色与可访问菜单或按钮，RoleId 与 MenuId 建有唯一索引；重新授权时全量替换，角色或菜单删除时物理清理。
/// </summary>
[SugarTable("sys_role_menu")]
[SugarIndex("ux_sys_role_menu", nameof(RoleId), OrderByType.Asc, nameof(MenuId), OrderByType.Asc, true)]
public class SysRoleMenu
{
    /// <summary>
    /// 数据库自增主键，仅用于唯一标识关联记录。
    /// </summary>
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    /// <summary>
    /// 角色主键（SysRole.Id）。
    /// </summary>
    [SugarColumn(ColumnName = "role_id", IsNullable = false)]
    public long RoleId { get; set; }

    /// <summary>
    /// 被授权的菜单或按钮主键（SysMenu.Id），应指向存在且未删除的菜单节点。
    /// </summary>
    [SugarColumn(ColumnName = "menu_id", IsNullable = false)]
    public long MenuId { get; set; }

    /// <summary>
    /// 授权建立时间，默认取当前时间；重新授权时先删后插，不保留旧记录。
    /// </summary>
    [SugarColumn(ColumnName = "create_time", IsNullable = false)]
    public DateTime CreateTime { get; set; } = DateTime.Now;
}

/// <summary>
/// 数据字典类型（sys_dict_type）。字典分类定义，以 Code 作为业务标识；其下字典项通过 SysDictData.TypeCode 字符串关联，编码全表唯一，编码变更会级联更新字典项。
/// </summary>
[SugarTable("sys_dict_type")]
[SugarIndex("ux_sys_dict_type_code", nameof(Code), OrderByType.Asc, true)]
public class SysDictType : EntityBase
{
    /// <summary>
    /// 字典类型显示名称（如用户性别、审批状态），用于管理端与前端字典选择展示。
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 字典类型业务编码，数据库建有唯一索引 ux_sys_dict_type_code，作为字典项 TypeCode 的关联键；修改编码时会在同一事务内更新其下未删除字典项。
    /// </summary>
    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 类型启用状态：1 启用、0 停用；仅未删除且启用的类型在启用下拉查询中返回。
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    /// <summary>
    /// 字典类型用途说明，最长 512 字符，可为空。
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 512, IsNullable = true)]
    public string? Remark { get; set; }
}

/// <summary>
/// 数据字典项（sys_dict_data）。属于某个字典类型的具体可选值，同一 TypeCode 下 Value 在未删除记录中唯一；Label 用于展示，Value 为业务实际存取的值，可按 Sort 排序并标记默认项。
/// </summary>
[SugarTable("sys_dict_data")]
public class SysDictData : EntityBase
{
    /// <summary>
    /// 所属字典类型编码（对应 SysDictType.Code），通过字符串关联；字典类型编码变更时会级联更新。
    /// </summary>
    [SugarColumn(ColumnName = "type_code", Length = 64, IsNullable = false)]
    public string TypeCode { get; set; } = string.Empty;

    /// <summary>
    /// 字典项展示文本（如男、女、进行中），用于前端下拉选项与状态标签显示。
    /// </summary>
    [SugarColumn(ColumnName = "label", Length = 128, IsNullable = false)]
    public string Label { get; set; } = string.Empty;

    /// <summary>
    /// 字典项实际存储与提交值（如 1、0、approved），同一 TypeCode 下在未删除记录中唯一。
    /// </summary>
    [SugarColumn(ColumnName = "value", Length = 128, IsNullable = false)]
    public string Value { get; set; } = string.Empty;

    /// <summary>
    /// 同一字典类型内字典项排序值，数值越小越靠前。
    /// </summary>
    [SugarColumn(ColumnName = "sort", IsNullable = false)]
    public int Sort { get; set; }

    /// <summary>
    /// 字典项启用状态：1 启用、0 停用；仅启用项在 OnlyEnabled 查询中返回。
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    /// <summary>
    /// 是否为该字典类型的默认选中项：true 表示前端初始化时默认选中；业务上通常每个类型设置一个默认项，服务层不强制唯一。
    /// </summary>
    [SugarColumn(ColumnName = "is_default", IsNullable = false)]
    public bool IsDefault { get; set; }

    /// <summary>
    /// 前端展示样式类名，可为空，用于给字典标签附加自定义 CSS 样式（如状态颜色）。
    /// </summary>
    [SugarColumn(ColumnName = "css_class", Length = 64, IsNullable = true)]
    public string? CssClass { get; set; }

    /// <summary>
    /// 字典项补充说明，最长 512 字符，可为空。
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 512, IsNullable = true)]
    public string? Remark { get; set; }
}

/// <summary>
/// 系统参数配置（sys_config）。键值型系统参数，供管理端维护水印、安全策略等运行参数；ConfigKey 全表唯一，内置配置允许修改配置值但禁止删除，普通配置可软删除。
/// </summary>
[SugarTable("sys_config")]
[SugarIndex("ux_sys_config_key", nameof(ConfigKey), OrderByType.Asc, true)]
public class SysConfig : EntityBase
{
    /// <summary>
    /// 参数显示名称，用于配置管理页面说明配置项的业务含义。
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 参数唯一键（如 system.watermark.enabled），数据库建有唯一索引 ux_sys_config_key，代码按该键读取配置值，新增和修改时校验重复。
    /// </summary>
    [SugarColumn(ColumnName = "config_key", Length = 128, IsNullable = false)]
    public string ConfigKey { get; set; } = string.Empty;

    /// <summary>
    /// 参数值字符串（最长 2048 字符），按原文保存不裁剪；由读取方按需解析为布尔值、数字或 JSON，可为空。
    /// </summary>
    [SugarColumn(ColumnName = "config_value", Length = 2048, IsNullable = true)]
    public string? ConfigValue { get; set; }

    /// <summary>
    /// 参数分组名称（默认 default），用于配置列表按业务模块或分组筛选和归类展示。
    /// </summary>
    [SugarColumn(ColumnName = "group_name", Length = 64, IsNullable = false)]
    public string GroupName { get; set; } = "default";

    /// <summary>
    /// 是否为系统预置内置配置：true 时禁止通过删除接口移除，但仍允许修改配置值；新增接口固定写入 false。
    /// </summary>
    [SugarColumn(ColumnName = "is_built_in", IsNullable = false)]
    public bool IsBuiltIn { get; set; }

    /// <summary>
    /// 参数用途与取值说明，最长 512 字符，可为空。
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 512, IsNullable = true)]
    public string? Remark { get; set; }
}

/// <summary>
/// 刷新令牌记录（sys_refresh_token）。保存登录签发的 Refresh Token 哈希与吊销状态，用于无感刷新访问令牌；刷新时旧令牌会被标记吊销（令牌轮换），登出、改密与强制下线会吊销用户对应令牌。
/// </summary>
[SugarTable("sys_refresh_token")]
[SugarIndex("ux_sys_refresh_token_hash", nameof(TokenHash), OrderByType.Asc, true)]
public class SysRefreshToken
{
    /// <summary>
    /// 数据库自增主键，用于定位和更新单条刷新令牌记录。
    /// </summary>
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    /// <summary>
    /// 令牌所属用户主键（SysUser.Id），用于按用户批量吊销以及校验令牌归属。
    /// </summary>
    [SugarColumn(ColumnName = "user_id", IsNullable = false)]
    public long UserId { get; set; }

    /// <summary>
    /// Refresh Token 的哈希值（不保存明文，建有唯一索引 ux_sys_refresh_token_hash）；刷新请求时对提交令牌计算哈希后匹配记录。
    /// </summary>
    [SugarColumn(ColumnName = "token_hash", Length = 128, IsNullable = false)]
    public string TokenHash { get; set; } = string.Empty;

    /// <summary>
    /// 刷新令牌过期时间（登录时按配置的有效天数计算）；过期后不能用于刷新访问令牌。
    /// </summary>
    [SugarColumn(ColumnName = "expires_at", IsNullable = false)]
    public DateTime ExpiresAt { get; set; }

    /// <summary>
    /// 是否已吊销：false 表示有效，true 表示已轮换、登出、改密或其他安全原因失效；吊销后不可再次使用。
    /// </summary>
    [SugarColumn(ColumnName = "is_revoked", IsNullable = false)]
    public bool IsRevoked { get; set; }

    /// <summary>
    /// 刷新令牌签发与记录创建时间，默认取当前时间。
    /// </summary>
    [SugarColumn(ColumnName = "created_at", IsNullable = false)]
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    /// <summary>
    /// 令牌被吊销的时间；未吊销时为 null。
    /// </summary>
    [SugarColumn(ColumnName = "revoked_at", IsNullable = true)]
    public DateTime? RevokedAt { get; set; }
}

/// <summary>
/// 登录日志（sys_login_log）。记录每次登录尝试的账号、用户、IP、UserAgent、成功与否和失败原因，并写入链路 TraceId；该表为全局审计表，不继承 EntityBase（无租户和软删除字段），仅支持物理清理或按归档窗口删除。
/// </summary>
[SugarTable("sys_login_log")]
public class SysLoginLog
{
    /// <summary>
    /// 数据库自增主键，用于日志排序、分页与归档导出。
    /// </summary>
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    /// <summary>
    /// 登录时提交的账号（截断到 64 字符），登录失败时也可能记录不存在的账号，可为空。
    /// </summary>
    [SugarColumn(ColumnName = "account", Length = 64, IsNullable = true)]
    public string? Account { get; set; }

    /// <summary>
    /// 登录用户的显示姓名快照，可为空，用于列表展示。
    /// </summary>
    [SugarColumn(ColumnName = "user_name", Length = 64, IsNullable = true)]
    public string? UserName { get; set; }

    /// <summary>
    /// 客户端 IP 地址（截断到 64 字符），查询时可结合 IP 归属地规则解析地理位置。
    /// </summary>
    [SugarColumn(ColumnName = "ip", Length = 64, IsNullable = true)]
    public string? Ip { get; set; }

    /// <summary>
    /// 客户端 User-Agent 原始文本（截断到 512 字符），用于识别浏览器或操作系统。
    /// </summary>
    [SugarColumn(ColumnName = "user_agent", Length = 512, IsNullable = true)]
    public string? UserAgent { get; set; }

    /// <summary>
    /// 本次登录是否成功：true 成功，false 失败。
    /// </summary>
    [SugarColumn(ColumnName = "success", IsNullable = false)]
    public bool Success { get; set; }

    /// <summary>
    /// 登录结果说明或失败原因（截断到 256 字符），如登录成功、账号或密码错误、账号已锁定等，可为空。
    /// </summary>
    [SugarColumn(ColumnName = "message", Length = 256, IsNullable = true)]
    public string? Message { get; set; }

    /// <summary>
    /// 登录尝试发生时间，默认取当前时间；用于日志排序、时间区间筛选以及日志归档窗口判断。
    /// </summary>
    [SugarColumn(ColumnName = "login_time", IsNullable = false)]
    public DateTime LoginTime { get; set; } = DateTime.Now;

    /// <summary>
    /// 请求链路追踪标识（截断到 64 字符），用于关联应用日志排查登录问题，可为空。
    /// </summary>
    [SugarColumn(ColumnName = "trace_id", Length = 64, IsNullable = true)]
    public string? TraceId { get; set; }
}

/// <summary>
/// 代码生成历史（sys_codegen_history）。每次使用代码生成器从数据库表生成一套后端与前端代码时写入一条记录，保留目标表、实体名、模块名与生成文件数，管理端按主键倒序展示最近 20 条。
/// </summary>
[SugarTable("sys_codegen_history")]
public class SysCodegenHistory
{
    /// <summary>
    /// 数据库自增主键，用于标识生成记录及返回给前端的历史编号。
    /// </summary>
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    /// <summary>
    /// 被生成代码的数据库表名（已解析并校验存在于当前数据库）。
    /// </summary>
    [SugarColumn(ColumnName = "table_name", Length = 128, IsNullable = false)]
    public string TableName { get; set; } = string.Empty;

    /// <summary>
    /// 生成的实体类名，需为 PascalCase 且仅包含字母和数字，长度 2 到 64 位。
    /// </summary>
    [SugarColumn(ColumnName = "entity_name", Length = 128, IsNullable = false)]
    public string EntityName { get; set; } = string.Empty;

    /// <summary>
    /// 生成的业务模块名，小写字母开头，2 到 32 位，可含数字和下划线；影响前端目录、API 文件与权限前缀。
    /// </summary>
    [SugarColumn(ColumnName = "module_name", Length = 64, IsNullable = false)]
    public string ModuleName { get; set; } = string.Empty;

    /// <summary>
    /// 本次生成并返回（以及按配置写入磁盘）的文件总数，包含实体、DTO、服务、控制器、前端 API、前端页面与菜单 SQL。
    /// </summary>
    [SugarColumn(ColumnName = "file_count", IsNullable = false)]
    public int FileCount { get; set; }

    /// <summary>
    /// 执行代码生成的操作账号。
    /// </summary>
    [SugarColumn(ColumnName = "create_by", Length = 64, IsNullable = false)]
    public string CreateBy { get; set; } = "system";

    /// <summary>
    /// 生成记录创建时间，默认取当前时间。
    /// </summary>
    [SugarColumn(ColumnName = "create_time", IsNullable = false)]
    public DateTime CreateTime { get; set; } = DateTime.Now;
}

/// <summary>
/// 操作审计日志（sys_operation_log）。由 OperationLogAttribute 对标注的写接口自动记录，保存操作人、模块动作、HTTP 方法与路径、请求参数摘要、状态码、耗时、IP、异常消息与 TraceId；该表为全局审计表，不继承 EntityBase（无租户和软删除字段）。
/// </summary>
[SugarTable("sys_operation_log")]
public class SysOperationLog
{
    /// <summary>
    /// 数据库自增主键，用于日志排序、分页与归档导出。
    /// </summary>
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    /// <summary>
    /// 操作人用户主键；未登录或无法识别用户时可为空。
    /// </summary>
    [SugarColumn(ColumnName = "user_id", IsNullable = true)]
    public long? UserId { get; set; }

    /// <summary>
    /// 操作人账号快照，可为空，用于日志展示与关键字检索。
    /// </summary>
    [SugarColumn(ColumnName = "account", Length = 64, IsNullable = true)]
    public string? Account { get; set; }

    /// <summary>
    /// 业务模块名称（如用户管理、角色管理），由操作日志特性标注传入，用于按模块筛选审计日志。
    /// </summary>
    [SugarColumn(ColumnName = "module", Length = 64, IsNullable = true)]
    public string? Module { get; set; }

    /// <summary>
    /// 具体业务动作名称（如新增用户、重置密码），由操作日志特性标注传入，用于描述写操作语义。
    /// </summary>
    [SugarColumn(ColumnName = "action", Length = 64, IsNullable = true)]
    public string? Action { get; set; }

    /// <summary>
    /// HTTP 请求方法（如 GET、POST、PUT、DELETE，截断到 16 字符）。
    /// </summary>
    [SugarColumn(ColumnName = "http_method", Length = 16, IsNullable = true)]
    public string? HttpMethod { get; set; }

    /// <summary>
    /// 被调用的请求路径（截断到 256 字符），用于定位接口。
    /// </summary>
    [SugarColumn(ColumnName = "path", Length = 256, IsNullable = true)]
    public string? Path { get; set; }

    /// <summary>
    /// 请求参数摘要，只记录参数键名（形如参数键：id, request）而不记录参数值，避免密码、密钥等敏感信息落库；无参数时为 null。
    /// </summary>
    [SugarColumn(ColumnName = "request_summary", Length = 1024, IsNullable = true)]
    public string? RequestSummary { get; set; }

    /// <summary>
    /// 本次操作是否成功：仅当没有异常且最终状态码为 2xx 或 3xx 时为 true，业务异常和其他异常为 false。
    /// </summary>
    [SugarColumn(ColumnName = "success", IsNullable = false)]
    public bool Success { get; set; }

    /// <summary>
    /// 最终响应或异常对应的 HTTP 状态码：业务异常码在 400 到 599 时取业务码，否则归为 400；非业务异常记 500；正常响应取结果状态码或默认 200。
    /// </summary>
    [SugarColumn(ColumnName = "status_code", IsNullable = false)]
    public int StatusCode { get; set; }

    /// <summary>
    /// 本次业务动作执行耗时，单位为毫秒，由操作日志过滤器的秒表测量。
    /// </summary>
    [SugarColumn(ColumnName = "duration_ms", IsNullable = false)]
    public long DurationMs { get; set; }

    /// <summary>
    /// 操作客户端 IP 地址（截断到 64 字符），可为空。
    /// </summary>
    [SugarColumn(ColumnName = "ip", Length = 64, IsNullable = true)]
    public string? Ip { get; set; }

    /// <summary>
    /// 操作抛出异常时的异常消息（截断到 1024 字符）；成功时为 null。
    /// </summary>
    [SugarColumn(ColumnName = "error_message", Length = 1024, IsNullable = true)]
    public string? ErrorMessage { get; set; }

    /// <summary>
    /// 请求链路追踪标识（截断到 64 字符），用于关联应用日志与操作审计记录。
    /// </summary>
    [SugarColumn(ColumnName = "trace_id", Length = 64, IsNullable = true)]
    public string? TraceId { get; set; }

    /// <summary>
    /// 操作日志记录时间，默认取当前时间，也作为日志归档窗口判断依据。
    /// </summary>
    [SugarColumn(ColumnName = "create_time", IsNullable = false)]
    public DateTime CreateTime { get; set; } = DateTime.Now;
}
