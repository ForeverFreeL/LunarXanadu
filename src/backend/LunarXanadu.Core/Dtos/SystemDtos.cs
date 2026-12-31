// ------------------------------------------------------------
// 系统管理模块 DTO 集合（SystemDtos.cs）
// 包含用户、角色、菜单、组织机构、数据字典、职位、系统参数配置和文件管理八组请求/响应模型，
// 供 api/system 下的 users、roles、menus、orgs、dicts、positions、configs、files 控制器以及
// UserService、RoleService、MenuService、OrgService、DictService、PositionService、
// ConfigService、FileService 使用。所有列表查询 DTO 均继承 PagedQuery（分页参数与 Keyword）。
// ------------------------------------------------------------
using System.ComponentModel.DataAnnotations;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Core.Dtos;

#region Users

/// <summary>
/// 用户管理分页查询条件（GET api/system/users）。在 PagedQuery 的分页与关键字能力基础上，支持按账号、姓名、手机号或邮箱模糊搜索（Keyword），并按状态和所属机构筛选；服务层还会叠加当前登录用户的数据权限范围。
/// </summary>
public class UserQuery : PagedQuery
{
    /// <summary>
    /// 按账号启用状态精确筛选：0 表示禁用，1 表示启用；为空时不限制状态。
    /// </summary>
    public int? Status { get; set; }
    /// <summary>
    /// 按所属机构主键精确筛选，仅返回归属该机构的用户；为空时不限制机构。与 Keyword、Status 可组合使用。
    /// </summary>
    public long? OrgId { get; set; }
}

/// <summary>
/// 后台用户详情与列表项响应模型，用于用户分页查询（GET api/system/users）、详情查询（GET api/system/users/{id}）以及新增/导入结果回显。包含用户基础资料、机构与角色/职位关联、最近登录信息；开启隐私脱敏后列表中的 Email 与 Phone 会替换为掩码值。
/// </summary>
public class UserDto
{
    /// <summary>
    /// 用户主键编号，对应 SysUser.Id，全局唯一，用于详情、编辑、删除、角色分配、状态切换和重置密码等操作的路径参数。
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// 登录账号，3-64 位字符串，在系统内唯一且创建后不可通过编辑接口修改；导入或第三方登录自动创建时按规则生成。
    /// </summary>
    public string Account { get; set; } = string.Empty;
    /// <summary>
    /// 用户显示姓名或昵称；为空时部分场景（如审批记录、第三方建号）回退展示账号。
    /// </summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>
    /// 用户头像图片地址（URL 或前端可解析的路径），可为空。
    /// </summary>
    public string? Avatar { get; set; }
    /// <summary>
    /// 联系邮箱地址，可为空；开启隐私脱敏后按掩码规则隐藏部分字符，仅在导出和详情中返回明文或根据配置处理。
    /// </summary>
    public string? Email { get; set; }
    /// <summary>
    /// 联系手机号，可为空；开启隐私脱敏后按掩码规则展示，格式与长度在录入时限制不超过 32 个字符。
    /// </summary>
    public string? Phone { get; set; }
    /// <summary>
    /// 性别枚举：0 未知、1 男、2 女；默认未知，供用户资料展示与 Excel 导入导出转换使用。
    /// </summary>
    public int Gender { get; set; }
    /// <summary>
    /// 账号启停状态：0 禁用、1 启用；禁用账号无法登录且其刷新令牌会被撤销。
    /// </summary>
    public int Status { get; set; }
    /// <summary>
    /// 所属组织机构主键（SysOrg.Id），可为空表示未归属任何机构；机构决定该用户的数据权限计算范围。
    /// </summary>
    public long? OrgId { get; set; }
    /// <summary>
    /// 所属机构显示名称，由服务层按 OrgId 关联查询回填，仅用于列表与详情展示，非持久化字段。
    /// </summary>
    public string? OrgName { get; set; }
    /// <summary>
    /// 是否超级管理员：true 时跳过角色与数据权限限制并拥有全部权限；系统保护超级管理员账号不可被删除、禁用或由普通接口创建。
    /// </summary>
    public bool IsSuperAdmin { get; set; }
    /// <summary>用户所属租户主键编号（SysUser.TenantId），用于用户列表与编辑表单展示。</summary>
    public long TenantId { get; set; }
    /// <summary>用户所属租户显示名称，由服务层按租户目录回填，仅用于展示与编辑回显。</summary>
    public string? TenantName { get; set; }
    /// <summary>
    /// 用户备注说明，最长 512 个字符，可为空。
    /// </summary>
    public string? Remark { get; set; }
    /// <summary>
    /// 最近一次成功登录的系统时间，可为空表示从未登录；由登录流程在认证成功时回写。
    /// </summary>
    public DateTime? LastLoginTime { get; set; }
    /// <summary>
    /// 最近一次成功登录的客户端 IP 地址，可为空；由认证服务从请求来源提取后记录，用于安全审计。
    /// </summary>
    public string? LastLoginIp { get; set; }
    /// <summary>
    /// 用户记录创建时间，由服务端写入，格式为服务器本地时间。
    /// </summary>
    public DateTime CreateTime { get; set; }
    /// <summary>
    /// 该用户已分配的角色简要列表（Id、编码、名称），由用户角色关联表加载，用于列表/详情展示；分页查询批量加载以避免逐行查询。
    /// </summary>
    public List<RoleSimpleDto> Roles { get; set; } = [];
    /// <summary>
    /// 该用户已分配的角色主键编号列表，与 Roles 对应，供编辑表单和授权回显使用。
    /// </summary>
    public List<long> RoleIds { get; set; } = [];
    /// <summary>
    /// 该用户已分配的职位简要列表（Id、编码、名称），由用户职位关联表加载，用于列表/详情展示；用户与职位为多对多关系。
    /// </summary>
    public List<PositionSimpleDto> Positions { get; set; } = [];
    /// <summary>
    /// 该用户已分配的职位主键编号列表，与 Positions 对应，供表单回显和覆盖式更新使用。
    /// </summary>
    public List<long> PositionIds { get; set; } = [];
}

/// <summary>
/// 角色/职位等下拉或关联信息的精简 DTO，用户 DTO 中的 Positions 项使用本类型，仅返回主键、业务编码和显示名称。
/// </summary>
public class PositionSimpleDto
{
    /// <summary>
    /// 职位主键编号（SysPosition.Id）。
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// 职位业务编码，2-64 位字母、数字、下划线、冒号或短横线，全局唯一，用于导入导出与程序识别。
    /// </summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>
    /// 职位显示名称，最长 64 个字符。
    /// </summary>
    public string Name { get; set; } = string.Empty;
}

/// <summary>
/// 新增后台用户请求体（POST api/system/users）。除基础资料外可一次性指定角色列表与职位列表；服务端校验账号与密码必填、账号唯一、机构/角色/职位有效性及机构数据权限，并在事务内写入用户及关联关系。
/// </summary>
public class CreateUserRequest
{
    /// <summary>
    /// 登录账号，必填，不做格式与长度限制（仅去除首尾空白并校验非空），在当前租户内唯一，重复时返回 409。
    /// </summary>
    [Required(ErrorMessage = "账号不能为空")]
    public string Account { get; set; } = string.Empty;

    /// <summary>
    /// 初始登录密码，必填，不做长度与复杂度限制，仅校验非空；落库前使用密码哈希器加密保存。
    /// </summary>
    [Required(ErrorMessage = "密码不能为空")]
    public string Password { get; set; } = string.Empty;

    /// <summary>
    /// 用户姓名，必填，最长 64 个字符；保存时去除首尾空白。
    /// </summary>
    [Required(ErrorMessage = "姓名不能为空")]
    [StringLength(64, ErrorMessage = "姓名长度不能超过 64")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 联系邮箱，可选，需符合邮箱格式且长度不超过 128 个字符；空白值按 null 保存。
    /// </summary>
    [EmailAddress(ErrorMessage = "邮箱格式不正确")]
    [StringLength(128, ErrorMessage = "邮箱长度不能超过 128")]
    public string? Email { get; set; }

    /// <summary>
    /// 联系手机号，可选，长度不超过 32 个字符；不限制具体号段格式，空白值按 null 保存。
    /// </summary>
    [StringLength(32, ErrorMessage = "手机号长度不能超过 32")]
    public string? Phone { get; set; }

    /// <summary>
    /// 性别枚举，取值范围 0-2：0 未知、1 男、2 女，默认 0。
    /// </summary>
    [Range(0, 2, ErrorMessage = "性别取值不正确")]
    public int Gender { get; set; }

    /// <summary>
    /// 账号初始状态：0 禁用、1 启用，取值范围 0-1，默认 1（启用）。
    /// </summary>
    [Range(0, 1, ErrorMessage = "状态取值不正确")]
    public int Status { get; set; } = 1;

    /// <summary>
    /// 所属机构主键，必填；用户租户由所选机构 SysOrg.TenantId 自动确定，创建/编辑用户必须选择机构。
    /// </summary>
    [Required(ErrorMessage = "请选择所属机构")]
    public long? OrgId { get; set; }

    /// <summary>
    /// 所属租户主键兼容字段：用户租户由所属机构决定，普通管理员提交的该字段忽略，任何人与机构租户不一致时后端拒绝；
    /// 前端用户表单不再直接编辑该字段。
    /// </summary>
    public long? TenantId { get; set; }

    /// <summary>
    /// 备注说明，可选，最长 512 个字符。
    /// </summary>
    [StringLength(512, ErrorMessage = "备注长度不能超过 512")]
    public string? Remark { get; set; }

    /// <summary>
    /// 初始角色主键列表，可为空；服务端过滤非正数并去重，校验所有角色均存在且未删除，任一无效应报“包含无效的角色”。空列表表示不分配角色。
    /// </summary>
    public List<long> RoleIds { get; set; } = [];

    /// <summary>
    /// 初始职位主键列表，可为空；服务端过滤非正数并去重，校验所有职位均存在且未删除，空列表表示不分配职位。
    /// </summary>
    public List<long> PositionIds { get; set; } = [];
}

/// <summary>
/// 编辑后台用户请求体（PUT api/system/users/{id}）。不支持修改登录账号与密码，采用覆盖式更新基础资料、角色列表和职位列表；服务端校验数据权限与关联有效性，禁止禁用超级管理员或当前登录用户，禁用时会撤销该用户刷新令牌并刷新权限缓存。
/// </summary>
public class UpdateUserRequest
{
    /// <summary>
    /// 用户姓名，必填，最长 64 个字符。
    /// </summary>
    [Required(ErrorMessage = "姓名不能为空")]
    [StringLength(64, ErrorMessage = "姓名长度不能超过 64")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 联系邮箱，可选，需符合邮箱格式且长度不超过 128 个字符。
    /// </summary>
    [EmailAddress(ErrorMessage = "邮箱格式不正确")]
    [StringLength(128, ErrorMessage = "邮箱长度不能超过 128")]
    public string? Email { get; set; }

    /// <summary>
    /// 联系手机号，可选，长度不超过 32 个字符。
    /// </summary>
    [StringLength(32, ErrorMessage = "手机号长度不能超过 32")]
    public string? Phone { get; set; }

    /// <summary>
    /// 性别枚举，取值范围 0-2：0 未知、1 男、2 女。
    /// </summary>
    [Range(0, 2, ErrorMessage = "性别取值不正确")]
    public int Gender { get; set; }

    /// <summary>
    /// 账号状态：0 禁用、1 启用；由启用改为禁用时会在事务内撤销该用户未撤销的刷新令牌，禁止禁用超级管理员与当前登录用户。
    /// </summary>
    [Range(0, 1, ErrorMessage = "状态取值不正确")]
    public int Status { get; set; } = 1;

    /// <summary>
    /// 所属机构主键：普通用户必填，变更时校验机构存在及当前操作人的机构数据权限，用户租户由所属机构 TenantId 自动确定；
    /// 超级管理员为平台级账号不归属具体机构，编辑自身时可传 null，服务端会清空其机构绑定。
    /// </summary>
    public long? OrgId { get; set; }

    /// <summary>
    /// 所属租户主键兼容字段：普通用户租户由所属机构决定，提交值与机构租户不一致时后端拒绝；
    /// 超级管理员为平台级账号不归属具体租户，该字段不参与超级管理员资料保存。
    /// </summary>
    public long? TenantId { get; set; }

    /// <summary>
    /// 备注说明，可选，最长 512 个字符。
    /// </summary>
    [StringLength(512, ErrorMessage = "备注长度不能超过 512")]
    public string? Remark { get; set; }

    /// <summary>
    /// 覆盖式角色主键列表：服务端校验有效后删除原有用户角色关联并写入新关联，传空列表表示清空该用户全部角色。
    /// </summary>
    public List<long> RoleIds { get; set; } = [];

    /// <summary>
    /// 覆盖式职位主键列表：服务端校验有效后重建用户职位关联，传空列表表示清空全部职位。
    /// </summary>
    public List<long> PositionIds { get; set; } = [];
}

/// <summary>
/// 管理员重置指定用户密码请求体（POST api/system/users/{id}/reset-password）。重置后服务端清零失败次数、解除锁定并撤销该用户全部刷新令牌，强制重新登录。
/// </summary>
public class ResetPasswordRequest
{
    /// <summary>
    /// 新密码，必填，不做长度与复杂度限制，仅校验非空；服务端仅保存哈希值。
    /// </summary>
    [Required(ErrorMessage = "新密码不能为空")]
    public string NewPassword { get; set; } = string.Empty;
}

/// <summary>
/// 覆盖式分配用户角色请求体（PUT api/system/users/{id}/roles）。
/// </summary>
public class AssignRolesRequest
{
    /// <summary>
    /// 目标角色主键列表，过滤非正数并去重后校验角色均存在且未删除；服务端在事务内先删除原关联再重建，传空列表表示清空角色。变更后立即失效该用户权限缓存。
    /// </summary>
    public List<long> RoleIds { get; set; } = [];
}

/// <summary>
/// 单独修改用户启用状态请求体（PUT api/system/users/{id}/status）。
/// </summary>
public class UpdateUserStatusRequest
{
    /// <summary>
    /// 目标状态：0 禁用、1 启用；禁用超级管理员或当前登录用户会被拒绝，禁用时会撤销该用户的刷新令牌并刷新权限缓存。
    /// </summary>
    [Range(0, 1, ErrorMessage = "状态取值不正确")]
    public int Status { get; set; }
}

#endregion

#region Roles

/// <summary>
/// 角色管理分页查询条件（GET api/system/roles）。继承 PagedQuery 的分页与 Keyword 能力（关键字同时模糊匹配角色编码与名称），并可按启停状态筛选。
/// </summary>
public class RoleQuery : PagedQuery
{
    /// <summary>
    /// 按角色状态精确筛选：0 停用、1 启用；为空时不过滤。
    /// </summary>
    public int? Status { get; set; }
}

/// <summary>
/// 角色信息响应模型，用于角色分页（GET api/system/roles）、启用角色下拉（GET api/system/roles/all）和角色详情（GET api/system/roles/{id}）。分页与下拉场景不填充 MenuIds 与 DataScopeOrgIds，详情接口才返回完整关联集合；超级管理员角色（编码 super_admin）受保护不可修改编码、禁用或删除。
/// </summary>
public class RoleDto
{
    /// <summary>
    /// 角色主键编号（SysRole.Id）。
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// 角色所属租户主键（SysRole.TenantId）：超级管理员角色属于平台默认租户但在每个租户列表均可见，
    /// 前端结合当前租户判断其是否为跨租户全局角色并限制编辑等写操作。
    /// </summary>
    public long TenantId { get; set; }
    /// <summary>
    /// 角色业务编码，2-64 位字母、数字、下划线、冒号或短横线，全局唯一（含已软删除记录）且用于权限判断与超级管理员角色识别（super_admin）。
    /// </summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>
    /// 角色显示名称，最长 64 个字符。
    /// </summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>
    /// 角色绑定的所属机构主键（SysOrg.Id），用于角色列表与编辑表单回显。
    /// </summary>
    public long OrgId { get; set; }
    /// <summary>
    /// 所属机构显示名称，由服务层按 OrgId 关联未删除机构回填，仅用于列表与详情展示。
    /// </summary>
    public string? OrgName { get; set; }
    /// <summary>
    /// 显示排序值，数值越小越靠前；列表按 Sort 升序再按 Id 升序排列。
    /// </summary>
    public int Sort { get; set; }
    /// <summary>
    /// 角色启停状态：0 停用、1 启用；停用角色不参与用户权限与数据范围计算，也不会出现在启用角色下拉中。
    /// </summary>
    public int Status { get; set; }
    /// <summary>
    /// 角色数据权限范围枚举：1 全部数据（不限机构）、2 本机构及下级机构、3 仅本机构、4 仅本人、5 自定义机构；多个角色同时生效时服务端合并计算可访问机构集合。
    /// </summary>
    public int DataScope { get; set; }
    /// <summary>
    /// 角色备注说明，最长 512 个字符，可为空。
    /// </summary>
    public string? Remark { get; set; }
    /// <summary>
    /// 角色记录创建时间，由服务端写入。
    /// </summary>
    public DateTime CreateTime { get; set; }
    /// <summary>
    /// 该角色已分配的菜单/按钮主键编号列表，仅在角色详情接口中加载，用于权限配置页回显；分页与启用列表为空集合。
    /// </summary>
    public List<long> MenuIds { get; set; } = [];
    /// <summary>
    /// 自定义数据范围（DataScope=5）下选中的机构主键编号列表，仅在角色详情接口中加载；其他数据范围时为空集合。
    /// </summary>
    public List<long> DataScopeOrgIds { get; set; } = [];
}

/// <summary>
/// 角色接口级数据范围配置 DTO：展示某个受支持业务接口的当前覆盖范围（DataScope 为 null 表示沿用角色基础范围），
/// 自定义机构范围（5）时附带机构编号集合，供角色管理页面配置与回显。
/// </summary>
public class RoleApiScopeDto
{
    /// <summary>接口编码，例如 system:user:list、system:org:list。</summary>
    public string ApiCode { get; set; } = string.Empty;
    /// <summary>接口中文名称，用于管理端展示。</summary>
    public string ApiName { get; set; } = string.Empty;
    /// <summary>接口覆盖的数据范围：null 表示继承角色基础数据范围，1-5 含义与角色基础数据范围一致。</summary>
    public int? DataScope { get; set; }
    /// <summary>覆盖为自定义机构范围（DataScope=5）时使用的机构编号集合。</summary>
    public List<long> OrgIds { get; set; } = [];
}

/// <summary>
/// 保存角色接口级数据范围请求体：Scopes 中只提交需要覆盖的接口配置，未提交的接口将清除覆盖并恢复继承角色基础范围。
/// </summary>
public class SaveRoleApiScopesRequest
{
    /// <summary>接口数据范围覆盖项列表，可为空表示清除该角色的全部接口覆盖。</summary>
    public List<SaveRoleApiScopeItem> Scopes { get; set; } = [];
}

/// <summary>
/// 单个接口的数据范围覆盖项：ApiCode 必须在系统支持的接口目录内，DataScope 取值 1-5，自定义范围需要机构编号。
/// </summary>
public class SaveRoleApiScopeItem
{
    /// <summary>接口编码，必填，最长 128 字符。</summary>
    [Required(ErrorMessage = "接口编码不能为空")]
    [StringLength(128, ErrorMessage = "接口编码长度不能超过 128")]
    public string ApiCode { get; set; } = string.Empty;
    /// <summary>接口数据范围：1 全部、2 本机构及下级、3 本机构、4 仅本人、5 自定义机构。</summary>
    [Range(1, 5, ErrorMessage = "数据范围仅支持 1-5")]
    public int DataScope { get; set; } = 1;
    /// <summary>自定义机构编号集合，DataScope=5 时必填。</summary>
    public List<long>? OrgIds { get; set; }
}

/// <summary>
/// 新增角色请求体（POST api/system/roles）。服务端校验所属机构有效、角色编码唯一（含已软删除记录），当数据范围为自定义（5）时必须至少选择一个有效机构，并在事务内写入角色及数据范围机构关联。
/// </summary>
public class CreateRoleRequest
{
    /// <summary>
    /// 角色编码：未配置编码规则时必填且需匹配 ^[a-zA-Z0-9_:-]{2,64}$（2-64 位字母、数字、下划线、冒号或短横线）；
    /// 当“角色管理”菜单配置了 sys_role.code 的编码规则时可为空，由角色服务在新增时按规则自动生成，编辑时保持原编码不变。
    /// </summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 角色名称，必填，最长 64 个字符。
    /// </summary>
    [Required(ErrorMessage = "角色名称不能为空")]
    [StringLength(64, ErrorMessage = "角色名称长度不能超过 64")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 所属机构主键（SysOrg.Id），必填；创建/编辑角色时必须选择当前租户内存在且未删除的机构完成角色与机构绑定。
    /// </summary>
    [Required(ErrorMessage = "请选择所属机构")]
    public long? OrgId { get; set; }

    /// <summary>
    /// 显示排序值，数值越小越靠前，默认 0。
    /// </summary>
    public int Sort { get; set; }

    /// <summary>
    /// 角色状态，取值范围 0-1：0 停用、1 启用，默认 1。
    /// </summary>
    [Range(0, 1, ErrorMessage = "状态取值不正确")]
    public int Status { get; set; } = 1;

    /// <summary>
    /// 数据权限范围枚举，取值范围 1-5：1 全部数据、2 本机构及下级、3 仅本机构、4 仅本人、5 自定义机构，默认 1。
    /// </summary>
    [Range(1, 5, ErrorMessage = "数据范围取值不正确")]
    public int DataScope { get; set; } = 1;

    /// <summary>
    /// 自定义数据范围机构主键列表，仅在 DataScope=5 时生效且必须非空；服务端过滤非正数去重并校验机构均存在且未删除。其他数据范围下该列表会被忽略并清空。
    /// </summary>
    public List<long> DataScopeOrgIds { get; set; } = [];

    /// <summary>
    /// 角色备注说明，可选，最长 512 个字符。
    /// </summary>
    [StringLength(512, ErrorMessage = "备注长度不能超过 512")]
    public string? Remark { get; set; }
}

/// <summary>
/// 编辑角色请求体（PUT api/system/roles/{id}）。字段与校验规则与新增角色一致（继承 CreateRoleRequest），采用覆盖式更新并重建数据范围机构关联；超级管理员角色禁止修改编码或禁用，变更后使全员权限缓存失效。
/// </summary>
public class UpdateRoleRequest : CreateRoleRequest
{
}

/// <summary>
/// 覆盖式分配角色菜单权限请求体（PUT api/system/roles/{id}/menus）。
/// </summary>
public class AssignMenusRequest
{
    /// <summary>
    /// 目标菜单/按钮主键列表，服务端过滤非正数并去重，非空时校验所有菜单均存在且未删除；分配采用全量替换（先删后插），传空集合表示清空该角色全部菜单权限；成功后清除权限缓存。不校验菜单父级链完整性。
    /// </summary>
    public List<long> MenuIds { get; set; } = [];
}

#endregion

#region Menus

/// <summary>
/// 菜单节点响应模型，用于菜单管理树（GET api/system/menus/tree、GET api/system/menus/{id}）以及登录后动态路由/权限菜单（GET api/auth/menus）。通过 Children 递归组成树，同一层按 Sort 升序、Id 升序排列；前端据此生成侧边栏、动态路由与按钮权限码。
/// </summary>
public class MenuDto
{
    /// <summary>
    /// 菜单主键编号（SysMenu.Id）。
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// 父菜单主键编号：0 表示顶层根节点，非 0 指向所属父菜单；构成父子树结构，父子节点不能循环且按钮类型不可作为父节点。
    /// </summary>
    public long ParentId { get; set; }
    /// <summary>
    /// 菜单/按钮显示名称，最长 64 个字符，用于侧边栏文本和权限树节点标签。
    /// </summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>
    /// 菜单类型枚举：1 目录（可包含子菜单/按钮）、2 菜单（对应可访问页面，必须配置 Path 与 Component）、3 按钮（仅权限点，必须配置 PermissionCode，不能有子节点）。
    /// </summary>
    public int Type { get; set; }
    /// <summary>
    /// 前端路由路径（如 /system/user），目录与页面类菜单必填，按钮类型通常为空；最长 256 个字符。
    /// </summary>
    public string? Path { get; set; }
    /// <summary>
    /// 前端页面组件路径或布局标识（如 system/user/index），菜单类型（Type=2）必填，用于动态路由映射；最长 256 个字符。
    /// </summary>
    public string? Component { get; set; }
    /// <summary>
    /// 接口/按钮权限码（如 system:user:list），按钮类型（Type=3）必填，后端接口鉴权与前端按钮显隐均依赖该编码；最长 128 个字符。
    /// </summary>
    public string? PermissionCode { get; set; }
    /// <summary>
    /// 侧边栏菜单图标名称（前端图标组件标识，如 UserOutlined），最长 64 个字符，可为空。
    /// </summary>
    public string? Icon { get; set; }
    /// <summary>
    /// 同级菜单显示排序值，数值越小越靠前；相同排序再按主键 Id 升序。
    /// </summary>
    public int Sort { get; set; }
    /// <summary>
    /// 菜单是否在侧边栏可见：false 时隐藏但仍可作路由/权限使用；默认 true。
    /// </summary>
    public bool Visible { get; set; }
    /// <summary>
    /// 前端页面是否启用路由缓存（keep-alive）：true 时切换标签页保留组件状态，默认 false。
    /// </summary>
    public bool KeepAlive { get; set; }
    /// <summary>
    /// 是否为外部链接菜单：true 时 Path 表示外部 URL，前端以新窗口方式打开，不加载内部 Component。
    /// </summary>
    public bool IsExternal { get; set; }
    /// <summary>
    /// 页面是否启用软删除：true 表示该页面业务数据删除时采用标记删除并保留历史记录，默认 false。
    /// </summary>
    public bool SoftDelete { get; set; }
    /// <summary>
    /// 启用状态：0 停用、1 启用；停用的菜单不参与动态路由与权限判定。
    /// </summary>
    public int Status { get; set; }
    /// <summary>
    /// 菜单备注说明，可选，最长 512 个字符。
    /// </summary>
    public string? Remark { get; set; }
    /// <summary>菜单绑定的打印数据源类型：table 数据表、view 数据库视图，为空表示未绑定。</summary>
    public string? DataSourceType { get; set; }
    /// <summary>菜单绑定的数据表名或数据库视图名，未绑定时为空；多表绑定时与主表数据源保持一致。</summary>
    public string? DataSourceName { get; set; }
    /// <summary>
    /// 菜单多数据源绑定列表：包含一张主表与零到多张表体（明细表），按 Sort、Id 排序；
    /// 旧版本仅绑定单表的数据会以一条主表记录返回。
    /// </summary>
    public List<MenuDataBindingDto> DataBindings { get; set; } = [];
    /// <summary>
    /// 编码规则绑定的业务数据表名，页面菜单可选配置；为空表示未启用编码规则。
    /// </summary>
    public string? CodeTable { get; set; }
    /// <summary>
    /// 编码规则生成编码写入的目标字段名，必须属于 CodeTable 对应的数据表。
    /// </summary>
    public string? CodeField { get; set; }
    /// <summary>
    /// 编码规则中选中用于组成编码的字段名集合，用于编辑弹窗回显勾选状态。
    /// </summary>
    public List<string> CodeFields { get; set; } = [];
    /// <summary>
    /// 可自定义的编码规则模板，支持字段占位符、日期占位符与流水号占位符。
    /// </summary>
    public string? CodeRule { get; set; }
    /// <summary>
    /// 关联的在线表单定义主键（页面菜单或按钮节点使用），为空表示未关联在线表单。
    /// </summary>
    public long? FormDefId { get; set; }
    /// <summary>
    /// 菜单记录创建时间，由服务端写入。
    /// </summary>
    public DateTime CreateTime { get; set; }
    /// <summary>
    /// 子菜单/按钮节点列表，由后端按 ParentId 组装并按 Sort、Id 排序；叶子节点为空集合。
    /// </summary>
    public List<MenuDto> Children { get; set; } = [];
}

/// <summary>
/// 菜单数据绑定响应模型：描述页面菜单绑定的一张主表或表体（明细表）数据源，
/// 表体需携带主表关联字段与表体关联字段。
/// </summary>
public class MenuDataBindingDto
{
    /// <summary>绑定记录主键编号。</summary>
    public long Id { get; set; }
    /// <summary>绑定显示名称，菜单内唯一，例如“主表”“表体”。</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>是否为主表：同一菜单最多且必须有一个主表。</summary>
    public bool IsMaster { get; set; }
    /// <summary>数据源类型：table 数据表、view 数据库视图。</summary>
    public string DataSourceType { get; set; } = string.Empty;
    /// <summary>数据源名称（表名或视图名）。</summary>
    public string DataSourceName { get; set; } = string.Empty;
    /// <summary>表体关联的主表字段名；主表为空。</summary>
    public string? MasterField { get; set; }
    /// <summary>表体自身关联字段名；主表为空。</summary>
    public string? DetailField { get; set; }
    /// <summary>绑定排序值。</summary>
    public int Sort { get; set; }
}

/// <summary>
/// 菜单数据绑定保存请求：用于页面菜单保存时提交主表与表体绑定列表，
/// 表体通过主表关联字段与表体关联字段建立打印查询关联。
/// </summary>
public class SaveMenuDataBindingRequest
{
    /// <summary>绑定显示名称，必填，同一菜单内唯一且不能包含英文句点。</summary>
    [Required(ErrorMessage = "绑定名称不能为空")]
    [StringLength(64, ErrorMessage = "绑定名称长度不能超过 64")]
    public string Name { get; set; } = string.Empty;
    /// <summary>是否为主表：有绑定时必须且只能有一个 true。</summary>
    public bool IsMaster { get; set; }
    /// <summary>数据源类型：table 数据表或 view 数据库视图。</summary>
    [Required(ErrorMessage = "数据源类型不能为空")]
    [StringLength(16, ErrorMessage = "数据源类型长度不能超过 16")]
    public string DataSourceType { get; set; } = string.Empty;
    /// <summary>数据源名称（数据表名或视图名）。</summary>
    [Required(ErrorMessage = "数据源名称不能为空")]
    [StringLength(128, ErrorMessage = "数据源名称长度不能超过 128")]
    public string DataSourceName { get; set; } = string.Empty;
    /// <summary>表体关联的主表字段名，仅表体必填。</summary>
    [StringLength(128, ErrorMessage = "主表关联字段长度不能超过 128")]
    public string? MasterField { get; set; }
    /// <summary>表体自身关联字段名，仅表体必填。</summary>
    [StringLength(128, ErrorMessage = "表体关联字段长度不能超过 128")]
    public string? DetailField { get; set; }
    /// <summary>绑定排序值，默认 0。</summary>
    public int Sort { get; set; }
}

/// <summary>
/// 页面按钮权限响应模型，用于菜单管理页在页面编辑弹窗中加载该页面下的按钮权限列表（GET api/system/menus/{id}/buttons）。
/// 按钮仍然作为 SysMenu 中 Type=3 的权限节点存储以兼容角色菜单授权，但不再出现在菜单管理主树的独立行中。
/// </summary>
public class MenuButtonDto
{
    /// <summary>按钮权限节点主键编号（SysMenu.Id），更新时用于定位已有按钮。</summary>
    public long Id { get; set; }
    /// <summary>所属页面菜单主键编号（SysMenu.ParentId）。</summary>
    public long ParentId { get; set; }
    /// <summary>按钮显示名称，例如“新增用户”“导出用户”，最长 64 个字符。</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>按钮对应的接口/前端权限码，例如 system:user:create，最长 128 个字符。</summary>
    public string PermissionCode { get; set; } = string.Empty;
    /// <summary>页面内按钮显示排序值，数值越小越靠前，相同时按主键 Id 升序。</summary>
    public int Sort { get; set; }
    /// <summary>按钮启用状态：0 停用、1 启用；停用的按钮权限码不参与权限判定。</summary>
    public int Status { get; set; } = 1;
    /// <summary>按钮备注说明，可选，最长 512 个字符。</summary>
    public string? Remark { get; set; }
    /// <summary>关联的在线表单定义主键（可选），页面菜单或按钮节点点击时打开对应在线表单界面。</summary>
    public long? FormDefId { get; set; }
}

/// <summary>
/// 页面编辑弹窗内嵌按钮的保存请求模型，随页面菜单的新增/编辑请求一起提交，由服务端在同一事务中按 Id 新增、更新或软删除对应按钮节点。
/// </summary>
/// <summary>
/// 菜单关联在线表单下拉选项：供菜单管理弹窗选择页面菜单或按钮要打开的在线表单。
/// </summary>
public class MenuFormOptionDto
{
    /// <summary>在线表单定义主键。</summary>
    public long Id { get; set; }
    /// <summary>在线表单名称。</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>在线表单编码。</summary>
    public string Code { get; set; } = string.Empty;
}

public class SaveMenuButtonRequest
{
    /// <summary>已有按钮主键：为空表示新增按钮；有值时必须属于当前正在编辑的页面菜单。</summary>
    public long? Id { get; set; }
    /// <summary>按钮显示名称，必填，最长 64 个字符，保存时去除首尾空白。</summary>
    [Required(ErrorMessage = "按钮名称不能为空")]
    [StringLength(64, ErrorMessage = "按钮名称长度不能超过 64")]
    public string Name { get; set; } = string.Empty;
    /// <summary>按钮权限码，必填，最长 128 个字符，用于后端 [Permission] 校验与前端按钮显隐控制。</summary>
    [Required(ErrorMessage = "按钮权限码不能为空")]
    [StringLength(128, ErrorMessage = "按钮权限码长度不能超过 128")]
    public string PermissionCode { get; set; } = string.Empty;
    /// <summary>按钮在页面内的排序值，数值越小越靠前，默认 0。</summary>
    public int Sort { get; set; }
    /// <summary>按钮启用状态：0 停用、1 启用，默认 1。</summary>
    [Range(0, 1, ErrorMessage = "状态取值不正确")]
    public int Status { get; set; } = 1;
    /// <summary>按钮备注说明，可选，最长 512 个字符。</summary>
    [StringLength(512, ErrorMessage = "备注长度不能超过 512")]
    public string? Remark { get; set; }
    /// <summary>关联的在线表单定义主键（可选），页面菜单或按钮节点点击时打开对应在线表单界面。</summary>
    public long? FormDefId { get; set; }
}

/// <summary>
/// 新增菜单请求体（POST api/system/menus）。服务端校验父节点存在且非按钮类型、不能将父节点设为自身或自身子节点，并按类型校验必填项（菜单需 Path 与 Component，按钮需 PermissionCode 且不能作为父节点），成功后清空权限缓存。
/// </summary>
public class CreateMenuRequest
{
    /// <summary>
    /// 父菜单主键编号，必填；0 表示根节点，非 0 时父菜单必须存在、未删除且不能为按钮类型，编辑时还不能选择自身或自身子孙节点。
    /// </summary>
    public long ParentId { get; set; }

    /// <summary>
    /// 菜单名称，必填，最长 64 个字符，保存时去除首尾空白。
    /// </summary>
    [Required(ErrorMessage = "菜单名称不能为空")]
    [StringLength(64, ErrorMessage = "菜单名称长度不能超过 64")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 菜单类型，取值范围 1-3：1 目录、2 菜单、3 按钮，默认 2。类型 2 必须填写 Path 与 Component，类型 3 必须填写 PermissionCode 且不能拥有子节点。
    /// </summary>
    [Range(1, 3, ErrorMessage = "菜单类型取值不正确")]
    public int Type { get; set; } = 2;

    /// <summary>
    /// 前端路由路径，长度不超过 256 个字符；菜单类型（Type=2）必填，目录可选，空白保存为 null。
    /// </summary>
    [StringLength(256, ErrorMessage = "路由路径长度不能超过 256")]
    public string? Path { get; set; }

    /// <summary>
    /// 前端组件路径，长度不超过 256 个字符；菜单类型（Type=2）必填，空白保存为 null。
    /// </summary>
    [StringLength(256, ErrorMessage = "组件路径长度不能超过 256")]
    public string? Component { get; set; }

    /// <summary>
    /// 权限标识码，长度不超过 128 个字符；按钮类型（Type=3）必填，空白保存为 null。
    /// </summary>
    [StringLength(128, ErrorMessage = "权限码长度不能超过 128")]
    public string? PermissionCode { get; set; }

    /// <summary>
    /// 菜单图标名称，长度不超过 64 个字符，可为空。
    /// </summary>
    [StringLength(64, ErrorMessage = "图标长度不能超过 64")]
    public string? Icon { get; set; }

    /// <summary>
    /// 同级排序值，数值越小越靠前，默认 0。
    /// </summary>
    public int Sort { get; set; }
    /// <summary>
    /// 侧边栏是否可见，默认 true（可见）。
    /// </summary>
    public bool Visible { get; set; } = true;
    /// <summary>
    /// 是否启用页面缓存，默认 false。
    /// </summary>
    public bool KeepAlive { get; set; }
    /// <summary>
    /// 是否外部链接，默认 false。
    /// </summary>
    public bool IsExternal { get; set; }
    /// <summary>
    /// 页面是否启用软删除：true 表示该页面业务数据删除时采用标记删除并保留历史记录，默认 false。
    /// </summary>
    public bool SoftDelete { get; set; }

    /// <summary>
    /// 状态：0 停用、1 启用，取值范围 0-1，默认 1。
    /// </summary>
    [Range(0, 1, ErrorMessage = "状态取值不正确")]
    public int Status { get; set; } = 1;

    /// <summary>
    /// 备注说明，可选，最长 512 个字符。
    /// </summary>
    [StringLength(512, ErrorMessage = "备注长度不能超过 512")]
    public string? Remark { get; set; }

    /// <summary>
    /// 页面菜单或按钮关联的在线表单定义主键（可选）：页面菜单关联后自动使用在线表单运行时组件并打开表单内容；
    /// 按钮关联后点击按钮以弹窗打开对应在线表单；目录类型不允许关联。
    /// </summary>
    public long? FormDefId { get; set; }

    /// <summary>
    /// 页面内嵌按钮权限列表：仅 Type=2 页面菜单生效。创建页面时在事务中插入这些按钮；编辑页面时按 Id 同步（有 Id 更新、无 Id 新增、未出现的旧按钮软删除），传空集合表示清空该页面全部按钮，传 null 表示不修改按钮。
    /// </summary>
    public List<SaveMenuButtonRequest>? Buttons { get; set; }

    /// <summary>菜单绑定的打印数据源类型：table 数据表、view 数据库视图，为空表示未绑定。</summary>
    [StringLength(16, ErrorMessage = "数据源类型长度不能超过 16")]
    public string? DataSourceType { get; set; }

    /// <summary>菜单绑定的数据表名或数据库视图名，最长 128 个字符；与 DataSourceType 同时为空表示未绑定。</summary>
    [StringLength(128, ErrorMessage = "数据源名称长度不能超过 128")]
    public string? DataSourceName { get; set; }

    /// <summary>
    /// 页面菜单多数据源绑定列表：支持一张主表与多张表体（明细表）；显式传入时以此为准并同步旧单表字段，
    /// 传 null 表示兼容旧客户端：按旧 DataSourceType/DataSourceName 处理或保留已有绑定。
    /// </summary>
    public List<SaveMenuDataBindingRequest>? DataBindings { get; set; }

    /// <summary>
    /// 编码规则绑定的业务数据表名，最长 128 个字符；配置编码规则时必填，且必须为当前数据库真实存在的表。
    /// </summary>
    [StringLength(128, ErrorMessage = "编码数据表长度不能超过 128")]
    public string? CodeTable { get; set; }

    /// <summary>
    /// 编码规则生成编码写入的目标字段名，最长 128 个字符；配置编码规则时必填且必须属于 CodeTable。
    /// </summary>
    [StringLength(128, ErrorMessage = "编码字段长度不能超过 128")]
    public string? CodeField { get; set; }

    /// <summary>
    /// 规则中选中的字段名集合，保存时转换为 JSON 文本存入 sys_menu.code_fields，所有字段必须属于 CodeTable。
    /// </summary>
    public List<string>? CodeFields { get; set; }

    /// <summary>
    /// 可自定义的编码规则模板，支持 {字段名}、{yyyyMMdd} 等日期占位符以及 {seq:N} 每日流水号占位符，最长 512 个字符。
    /// </summary>
    [StringLength(512, ErrorMessage = "编码规则长度不能超过 512")]
    public string? CodeRule { get; set; }
}

/// <summary>
/// 编码规则预览请求体（POST api/system/menus/code-rule/preview）：传入数据表、自定义规则和可选字段示例值，返回替换占位符后的编码示例，不占用真实流水号。
/// </summary>
public class CodeRulePreviewRequest
{
    /// <summary>
    /// 数据表名，必须为当前数据库存在的表，用于解析规则中的字段占位符。
    /// </summary>
    public string TableName { get; set; } = string.Empty;

    /// <summary>
    /// 待预览的编码规则模板，例如 {name}-{yyyyMMdd}-{seq:4}。
    /// </summary>
    public string Rule { get; set; } = string.Empty;

    /// <summary>
    /// 字段示例值映射，键为字段名、值为示例字段内容；未提供的字段在预览时使用“示例”占位。
    /// </summary>
    public Dictionary<string, string?>? FieldValues { get; set; }
}

/// <summary>
/// 编码规则预览响应模型，返回按规则渲染出的编码示例与解析使用的数据表名。
/// </summary>
public class CodeRulePreviewDto
{
    /// <summary>
    /// 根据规则模板与示例字段值生成的编码示例。
    /// </summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>
    /// 实际解析的规范化数据表名。
    /// </summary>
    public string TableName { get; set; } = string.Empty;
}

/// <summary>
/// 按数据表与字段查询编码规则配置的响应模型（GET api/system/menus/code-rule/config）：
/// 供业务表单判断当前字段是否启用了自动编码，以决定新增时是否禁用输入并在编辑时保持编码不变。
/// </summary>
public class CodeRuleConfigDto
{
    /// <summary>
    /// 是否已配置启用的编码规则：true 表示存在启用页面菜单绑定了该数据表与目标字段。
    /// </summary>
    public bool Configured { get; set; }
    /// <summary>
    /// 查询的数据表名称。
    /// </summary>
    public string TableName { get; set; } = string.Empty;
    /// <summary>
    /// 查询的目标编码字段名称。
    /// </summary>
    public string FieldName { get; set; } = string.Empty;
    /// <summary>
    /// 匹配到的编码规则模板，未配置时为空字符串。
    /// </summary>
    public string Rule { get; set; } = string.Empty;
}

/// <summary>
/// 业务数据新增/编辑时生成编码的请求体（POST api/system/menus/{id}/code-rule/generate）：新增时按菜单配置规则生成编码并递增流水号，编辑时直接返回原编码不重新生成。
/// </summary>
public class CodeRuleGenerateRequest
{
    /// <summary>
    /// 当前业务记录字段值映射，用于替换规则中的 {字段名} 占位符；键为字段名、值为字段内容。
    /// </summary>
    public Dictionary<string, string?>? FieldValues { get; set; }

    /// <summary>
    /// 是否为编辑场景：true 表示编辑数据时保持现有编码不变，不重新生成也不占用流水号。
    /// </summary>
    public bool IsEdit { get; set; }

    /// <summary>
    /// 编辑场景下的现有编码值，当 IsEdit=true 时原样返回给调用方。
    /// </summary>
    public string? CurrentCode { get; set; }
}

/// <summary>
/// 编码生成响应模型，返回最终编码、是否为新生成结果以及关联的数据表和目标字段。
/// </summary>
public class CodeRuleGenerateDto
{
    /// <summary>
    /// 最终编码：新增场景为新生成编码，编辑场景为原编码保持不变。
    /// </summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>
    /// 是否本次新生成编码：true 表示新增生成，false 表示编辑场景沿用原编码。
    /// </summary>
    public bool Generated { get; set; }
    /// <summary>
    /// 编码规则绑定的数据表名。
    /// </summary>
    public string? TableName { get; set; }
    /// <summary>
    /// 编码规则关联的目标字段名。
    /// </summary>
    public string? FieldName { get; set; }
}

/// <summary>
/// 编辑菜单请求体（PUT api/system/menus/{id}）。字段与校验规则与 CreateMenuRequest 完全一致；编辑时额外校验父节点不能是自身或自身子孙，已存在子节点时不允许改为按钮类型（Type=3），页面菜单可通过 Buttons 同步内嵌按钮权限，更新后清空权限缓存。
/// </summary>
public class UpdateMenuRequest : CreateMenuRequest
{
}

#endregion

#region Orgs

/// <summary>
/// 组织机构信息响应模型，用于机构树（GET api/system/orgs/tree）、机构详情（GET api/system/orgs/{id}）以及用户归属机构选择。通过 Children 递归表达上下级关系；删除机构前需保证无未删除下级机构且无归属用户。
/// </summary>
public class OrgDto
{
    /// <summary>
    /// 机构主键编号（SysOrg.Id）。
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// 父机构主键编号：0 表示根机构，非 0 表示归属上级机构；机构树与数据权限（本机构及下级）按该层级计算。
    /// </summary>
    public long ParentId { get; set; }
    /// <summary>
    /// 机构所属租户主键编号（SysOrg.TenantId）：根机构创建时必须选择所属租户，子机构默认继承上级机构租户且创建后不可修改。
    /// </summary>
    public long TenantId { get; set; }
    /// <summary>
    /// 机构所属租户显示名称，由服务层按租户目录回填，仅用于列表与编辑回显。
    /// </summary>
    public string? TenantName { get; set; }
    /// <summary>
    /// 跨租户场景下的前端行唯一键（格式为 tenantId:id）：不同独立库租户的机构自增主键可能重复，
    /// 供机构树表格、展开行键与上级机构选择使用；同一租户内仍可与 Id 一一对应。
    /// </summary>
    public string RowKey { get; set; } = string.Empty;
    /// <summary>
    /// 机构名称，最长 64 个字符。
    /// </summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>
    /// 机构编码，2-64 位字母、数字、下划线、冒号或短横线，全局唯一；通讯录同步创建的机构使用 dd_/wc_ 前缀编码。
    /// </summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>
    /// 同级机构排序值，数值越小越靠前；相同排序按 Id 升序。
    /// </summary>
    public int Sort { get; set; }
    /// <summary>
    /// 机构负责人姓名，最长 64 个字符，可为空。
    /// </summary>
    public string? Leader { get; set; }
    /// <summary>
    /// 机构联系电话，最长 32 个字符，可为空。
    /// </summary>
    public string? Phone { get; set; }
    /// <summary>
    /// 机构联系邮箱，需符合邮箱格式且长度不超过 128 个字符，可为空。
    /// </summary>
    public string? Email { get; set; }
    /// <summary>
    /// 机构状态：0 停用、1 启用；停用机构仍保留层级关系但通常不在可选范围中展示。
    /// </summary>
    public int Status { get; set; }
    /// <summary>
    /// 机构备注说明，可选，最长 512 个字符。
    /// </summary>
    public string? Remark { get; set; }
    /// <summary>
    /// 机构记录创建时间，由服务端写入。
    /// </summary>
    public DateTime CreateTime { get; set; }
    /// <summary>
    /// 下级机构列表，由后端按 ParentId 组装并按 Sort、Id 排序；叶子机构为空集合。
    /// </summary>
    public List<OrgDto> Children { get; set; } = [];
}

/// <summary>
/// 新增组织机构请求体（POST api/system/orgs）。服务端校验父机构存在且未删除、机构编码唯一，写入当前登录账号为创建人。
/// </summary>
public class CreateOrgRequest
{
    /// <summary>
    /// 父机构主键编号，必填；0 表示新建根机构，非 0 时父机构必须存在且未删除。
    /// </summary>
    public long ParentId { get; set; }

    /// <summary>
    /// 所属租户主键：创建根机构（ParentId=0）时必填且仅超级管理员可指定非当前租户（需通过 X-Tenant-Id 切换到目标租户）；
    /// 创建子机构时忽略传入的租户，后端强制继承父机构 TenantId。编辑机构时该字段不可修改所属租户。
    /// </summary>
    public long? TenantId { get; set; }

    /// <summary>
    /// 机构名称，必填，最长 64 个字符，保存时去除首尾空白。
    /// </summary>
    [Required(ErrorMessage = "机构名称不能为空")]
    [StringLength(64, ErrorMessage = "机构名称长度不能超过 64")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 机构编码，必填，需匹配 ^[a-zA-Z0-9_:-]{2,64}$（2-64 位字母、数字、下划线、冒号或短横线），全局唯一，重复时拒绝保存。
    /// </summary>
    [Required(ErrorMessage = "机构编码不能为空")]
    [RegularExpression("^[a-zA-Z0-9_:-]{2,64}$", ErrorMessage = "机构编码需为 2-64 位字母、数字、下划线、冒号或短横线")]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 同级排序值，数值越小越靠前，默认 0。
    /// </summary>
    public int Sort { get; set; }

    /// <summary>
    /// 机构负责人姓名，可选，最长 64 个字符。
    /// </summary>
    [StringLength(64, ErrorMessage = "负责人长度不能超过 64")]
    public string? Leader { get; set; }

    /// <summary>
    /// 联系电话，可选，最长 32 个字符。
    /// </summary>
    [StringLength(32, ErrorMessage = "联系电话长度不能超过 32")]
    public string? Phone { get; set; }

    /// <summary>
    /// 联系邮箱，可选，需符合邮箱格式且长度不超过 128 个字符。
    /// </summary>
    [EmailAddress(ErrorMessage = "邮箱格式不正确")]
    [StringLength(128, ErrorMessage = "邮箱长度不能超过 128")]
    public string? Email { get; set; }

    /// <summary>
    /// 机构状态：0 停用、1 启用，取值范围 0-1，默认 1。
    /// </summary>
    [Range(0, 1, ErrorMessage = "状态取值不正确")]
    public int Status { get; set; } = 1;

    /// <summary>
    /// 备注说明，可选，最长 512 个字符。
    /// </summary>
    [StringLength(512, ErrorMessage = "备注长度不能超过 512")]
    public string? Remark { get; set; }
}

/// <summary>
/// 编辑组织机构请求体（PUT api/system/orgs/{id}）。字段与校验规则继承 CreateOrgRequest；服务端额外校验父机构不能是自身或自身子孙节点，编码除自身外不可重复，删除前还会检查下级机构与归属用户。
/// </summary>
public class UpdateOrgRequest : CreateOrgRequest
{
}

#endregion

#region Dictionaries

/// <summary>
/// 字典类型分页查询条件（GET api/system/dicts/types）。继承 PagedQuery 的分页与 Keyword 能力（关键字模糊匹配字典类型名称或编码），并可按状态筛选，结果按 Id 升序。
/// </summary>
public class DictTypeQuery : PagedQuery
{
    /// <summary>
    /// 按字典类型状态精确筛选：0 停用、1 启用；为空时不过滤。
    /// </summary>
    public int? Status { get; set; }
}

/// <summary>
/// 字典类型响应模型，用于字典类型分页（GET api/system/dicts/types）、启用类型下拉（GET api/system/dicts/types/all）及类型详情。类型编码 Code 是字典数据项 TypeCode 的关联键，修改编码会联动迁移其下数据项。
/// </summary>
public class DictTypeDto
{
    /// <summary>
    /// 字典类型主键编号（SysDictType.Id）。
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// 字典类型显示名称，最长 64 个字符。
    /// </summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>
    /// 字典类型业务编码，2-64 位字母、数字、下划线、冒号或短横线，全局唯一（含已软删除记录），供字典数据项通过 TypeCode 引用及前端按编码加载字典。
    /// </summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>
    /// 字典类型状态：0 停用、1 启用；停用类型不作为启用下拉返回。
    /// </summary>
    public int Status { get; set; }
    /// <summary>
    /// 字典类型备注说明，可选，最长 512 个字符。
    /// </summary>
    public string? Remark { get; set; }
    /// <summary>
    /// 字典类型记录创建时间，由服务端写入。
    /// </summary>
    public DateTime CreateTime { get; set; }
}

/// <summary>
/// 新增字典类型请求体（POST api/system/dicts/types）。服务端校验编码全局唯一（冲突返回 409），编码保存时去除首尾空白。
/// </summary>
public class CreateDictTypeRequest
{
    /// <summary>
    /// 字典类型名称，必填，最长 64 个字符。
    /// </summary>
    [Required(ErrorMessage = "字典名称不能为空")]
    [StringLength(64, ErrorMessage = "字典名称长度不能超过 64")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 字典类型编码，必填，需匹配 ^[a-zA-Z0-9_:-]{2,64}$（2-64 位字母、数字、下划线、冒号或短横线），全局唯一。
    /// </summary>
    [Required(ErrorMessage = "字典编码不能为空")]
    [RegularExpression("^[a-zA-Z0-9_:-]{2,64}$", ErrorMessage = "字典编码需为 2-64 位字母、数字、下划线、冒号或短横线")]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 字典类型状态：0 停用、1 启用，取值范围 0-1，默认 1。
    /// </summary>
    [Range(0, 1, ErrorMessage = "状态取值不正确")]
    public int Status { get; set; } = 1;

    /// <summary>
    /// 备注说明，可选，最长 512 个字符。
    /// </summary>
    [StringLength(512, ErrorMessage = "备注长度不能超过 512")]
    public string? Remark { get; set; }
}

/// <summary>
/// 编辑字典类型请求体（PUT api/system/dicts/types/{id}）。字段与校验规则继承 CreateDictTypeRequest；编码变化时服务端在同一事务中同步更新该类型下所有未删除字典数据项的 TypeCode，保证关联不断裂。
/// </summary>
public class UpdateDictTypeRequest : CreateDictTypeRequest
{
}

/// <summary>
/// 字典数据项查询条件（GET api/system/dicts/data），不分页。按所属字典类型编码必填查询，结果按 Sort 升序、Id 升序返回，供业务表单和下拉框按类型加载选项。
/// </summary>
public class DictDataQuery
{
    /// <summary>
    /// 所属字典类型的编码，必填，服务端会去除首尾空白并按 TypeCode 精确匹配字典数据项；类型不存在时返回空列表而非报错。
    /// </summary>
    [Required(ErrorMessage = "字典编码不能为空")]
    public string TypeCode { get; set; } = string.Empty;

    /// <summary>
    /// 是否仅返回启用（Status=1）的字典项，默认 true；设为 false 时同时返回停用项供管理端维护。
    /// </summary>
    public bool OnlyEnabled { get; set; } = true;
    /// <summary>
    /// 可选关键字，模糊匹配字典项的 Label 或 Value，保存值查询时会去除首尾空白。
    /// </summary>
    public string? Keyword { get; set; }
}

/// <summary>
/// 字典数据项响应模型，用于按类型加载字典选项（GET api/system/dicts/data）和字典项详情（GET api/system/dicts/data/{id}）。同类型下 Value 不可重复，Label 为前端显示文本，Value 为业务存储值。
/// </summary>
public class DictDataDto
{
    /// <summary>
    /// 字典数据项主键编号（SysDictData.Id）。
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// 所属字典类型编码，对应字典类型的 Code，用于将数据项归组到具体字典类型；修改类型编码时会联动更新此字段。
    /// </summary>
    public string TypeCode { get; set; } = string.Empty;
    /// <summary>
    /// 字典项显示标签，最长 128 个字符，用于下拉选项与列表展示。
    /// </summary>
    public string Label { get; set; } = string.Empty;
    /// <summary>
    /// 字典项业务值，最长 128 个字符，同一 TypeCode 下未删除数据项中不可重复；业务数据保存与匹配时使用该值。
    /// </summary>
    public string Value { get; set; } = string.Empty;
    /// <summary>
    /// 同类型下显示排序值，数值越小越靠前；相同排序按 Id 升序。
    /// </summary>
    public int Sort { get; set; }
    /// <summary>
    /// 字典项状态：0 停用、1 启用；OnlyEnabled=true 查询时仅返回启用项。
    /// </summary>
    public int Status { get; set; }
    /// <summary>
    /// 是否为该字典类型的默认选中项：true 时前端下拉可默认选中该项。
    /// </summary>
    public bool IsDefault { get; set; }
    /// <summary>
    /// 前端展示样式类名（如标签颜色类），最长 64 个字符，可为空。
    /// </summary>
    public string? CssClass { get; set; }
    /// <summary>
    /// 备注说明，可选，最长 512 个字符。
    /// </summary>
    public string? Remark { get; set; }
    /// <summary>
    /// 字典数据项创建时间，由服务端写入。
    /// </summary>
    public DateTime CreateTime { get; set; }
}

/// <summary>
/// 新增字典数据项请求体（POST api/system/dicts/data）。服务端先校验 TypeCode 对应字典类型存在且未删除，再校验同一类型下 Value 不重复（冲突返回 409），并记录当前登录账号为创建人。
/// </summary>
public class CreateDictDataRequest
{
    /// <summary>
    /// 所属字典类型编码，必填，长度不超过 64 个字符，必须指向已存在且未删除的字典类型。
    /// </summary>
    [Required(ErrorMessage = "字典编码不能为空")]
    [StringLength(64, ErrorMessage = "字典编码长度不能超过 64")]
    public string TypeCode { get; set; } = string.Empty;

    /// <summary>
    /// 字典项显示标签，必填，最长 128 个字符。
    /// </summary>
    [Required(ErrorMessage = "字典标签不能为空")]
    [StringLength(128, ErrorMessage = "字典标签长度不能超过 128")]
    public string Label { get; set; } = string.Empty;

    /// <summary>
    /// 字典项业务值，必填，最长 128 个字符，同一字典类型下不可与其它未删除数据项重复；保存时去除首尾空白。
    /// </summary>
    [Required(ErrorMessage = "字典值不能为空")]
    [StringLength(128, ErrorMessage = "字典值长度不能超过 128")]
    public string Value { get; set; } = string.Empty;

    /// <summary>
    /// 同类型下的显示排序值，默认 0，数值越小越靠前。
    /// </summary>
    public int Sort { get; set; }

    /// <summary>
    /// 字典项状态：0 停用、1 启用，取值范围 0-1，默认 1。
    /// </summary>
    [Range(0, 1, ErrorMessage = "状态取值不正确")]
    public int Status { get; set; } = 1;

    /// <summary>
    /// 是否为默认项，默认 false。
    /// </summary>
    public bool IsDefault { get; set; }

    /// <summary>
    /// 前端样式类名，可选，长度不超过 64 个字符。
    /// </summary>
    [StringLength(64, ErrorMessage = "样式类名长度不能超过 64")]
    public string? CssClass { get; set; }

    /// <summary>
    /// 备注说明，可选，最长 512 个字符。
    /// </summary>
    [StringLength(512, ErrorMessage = "备注长度不能超过 512")]
    public string? Remark { get; set; }
}

/// <summary>
/// 编辑字典数据项请求体（PUT api/system/dicts/data/{id}）。字段与校验规则继承 CreateDictDataRequest；允许修改 TypeCode 将数据项移动到另一字典类型，服务端同样校验目标类型存在与本类型内 Value 唯一。
/// </summary>
public class UpdateDictDataRequest : CreateDictDataRequest
{
}

#endregion

#region Positions

/// <summary>
/// 职位管理分页查询条件（GET api/system/positions）。继承 PagedQuery 的分页与 Keyword 能力（关键字模糊匹配职位名称或编码），并可按状态筛选，结果按 Sort、Id 升序。
/// </summary>
public class PositionQuery : PagedQuery
{
    /// <summary>
    /// 按职位状态精确筛选：0 停用、1 启用；为空时不过滤。
    /// </summary>
    public int? Status { get; set; }
}

/// <summary>
/// 职位信息响应模型，用于职位分页（GET api/system/positions）、启用职位下拉（GET api/system/positions/all）和详情查询。职位用于分配给用户（多对多），已被用户引用的职位不允许删除。
/// </summary>
public class PositionDto
{
    /// <summary>
    /// 职位主键编号（SysPosition.Id）。
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// 职位显示名称，最长 64 个字符。
    /// </summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>
    /// 职位业务编码，2-64 位字母、数字、下划线、冒号或短横线，全局唯一，用于用户导入导出中的职位匹配。
    /// </summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>
    /// 显示排序值，数值越小越靠前；相同排序按 Id 升序。
    /// </summary>
    public int Sort { get; set; }
    /// <summary>
    /// 职位状态：0 停用、1 启用；停用职位不出现在启用职位下拉中。
    /// </summary>
    public int Status { get; set; }
    /// <summary>
    /// 职位备注说明，可选，最长 512 个字符。
    /// </summary>
    public string? Remark { get; set; }
    /// <summary>
    /// 职位记录创建时间，由服务端写入。
    /// </summary>
    public DateTime CreateTime { get; set; }
}

/// <summary>
/// 新增职位请求体（POST api/system/positions）。服务端校验职位编码唯一（未删除范围），记录当前登录账号为创建人。
/// </summary>
public class CreatePositionRequest
{
    /// <summary>
    /// 职位名称，必填，最长 64 个字符。
    /// </summary>
    [Required(ErrorMessage = "职位名称不能为空")]
    [StringLength(64, ErrorMessage = "职位名称长度不能超过 64")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 职位编码，必填，需匹配 ^[a-zA-Z0-9_:-]{2,64}$（2-64 位字母、数字、下划线、冒号或短横线），全局唯一；保存时去除首尾空白。
    /// </summary>
    [Required(ErrorMessage = "职位编码不能为空")]
    [RegularExpression("^[a-zA-Z0-9_:-]{2,64}$", ErrorMessage = "职位编码需为 2-64 位字母、数字、下划线、冒号或短横线")]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 排序值，默认 0，数值越小越靠前。
    /// </summary>
    public int Sort { get; set; }

    /// <summary>
    /// 职位状态：0 停用、1 启用，取值范围 0-1，默认 1。
    /// </summary>
    [Range(0, 1, ErrorMessage = "状态取值不正确")]
    public int Status { get; set; } = 1;

    /// <summary>
    /// 备注说明，可选，最长 512 个字符。
    /// </summary>
    [StringLength(512, ErrorMessage = "备注长度不能超过 512")]
    public string? Remark { get; set; }
}

/// <summary>
/// 编辑职位请求体（PUT api/system/positions/{id}）。字段与校验规则继承 CreatePositionRequest；服务端排除自身校验职位编码唯一，若职位已分配给用户则禁止删除。
/// </summary>
public class UpdatePositionRequest : CreatePositionRequest
{
}

#endregion

#region Configs

/// <summary>
/// 系统参数配置分页查询条件（GET api/system/configs）。继承 PagedQuery 的分页与 Keyword 能力（关键字模糊匹配配置名称或配置键），并可按配置分组精确筛选，结果按 Id 升序。
/// </summary>
public class ConfigQuery : PagedQuery
{
    /// <summary>
    /// 按配置分组名称精确筛选（如 default、security 等分组标识），服务端会去除首尾空白；为空时返回所有分组。
    /// </summary>
    public string? GroupName { get; set; }
}

/// <summary>
/// 系统参数配置响应模型，用于配置分页、详情和编辑回显。配置以 ConfigKey 全局唯一标识，ConfigValue 保存原文；内置配置（IsBuiltIn=true）允许修改值但禁止删除。
/// </summary>
public class ConfigDto
{
    /// <summary>
    /// 配置项主键编号（SysConfig.Id）。
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// 配置项显示名称，最长 64 个字符。
    /// </summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>
    /// 配置键，2-128 位字母、数字、下划线、点或短横线，全局唯一（含已软删除记录）；业务代码通过该键读取配置值，如 screen.goview.url、system.watermark.enabled。
    /// </summary>
    public string ConfigKey { get; set; } = string.Empty;
    /// <summary>
    /// 配置值原文，最长 2048 个字符，可为空；服务端保存时不做裁剪与格式转换，由具体使用方自行解析。
    /// </summary>
    public string? ConfigValue { get; set; }
    /// <summary>
    /// 配置分组名称，长度不超过 64 个字符，用于页面归类展示与按组筛选，新增时默认 default。
    /// </summary>
    public string GroupName { get; set; } = string.Empty;
    /// <summary>
    /// 是否系统内置配置：true 表示由初始化写入、供系统运行依赖，普通删除接口会拒绝删除，仅允许修改配置值。
    /// </summary>
    public bool IsBuiltIn { get; set; }
    /// <summary>
    /// 配置备注说明，可选，最长 512 个字符。
    /// </summary>
    public string? Remark { get; set; }
    /// <summary>
    /// 配置项创建时间，由服务端写入。
    /// </summary>
    public DateTime CreateTime { get; set; }
}

/// <summary>
/// 新增系统参数配置请求体（POST api/system/configs）。服务端校验配置键全局唯一（包含已软删除记录，冲突返回 409），新增记录一律标记为非内置（IsBuiltIn=false）。
/// </summary>
public class CreateConfigRequest
{
    /// <summary>
    /// 配置名称，必填，最长 64 个字符，保存时去除首尾空白。
    /// </summary>
    [Required(ErrorMessage = "配置名称不能为空")]
    [StringLength(64, ErrorMessage = "配置名称长度不能超过 64")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 配置键，必填，需匹配 ^[a-zA-Z0-9_.-]{2,128}$（2-128 位字母、数字、下划线、点或短横线），保存时去除首尾空白，全局唯一。
    /// </summary>
    [Required(ErrorMessage = "配置键不能为空")]
    [RegularExpression("^[a-zA-Z0-9_.-]{2,128}$", ErrorMessage = "配置键需为 2-128 位字母、数字、下划线、点或短横线")]
    public string ConfigKey { get; set; } = string.Empty;

    /// <summary>
    /// 配置值，可选，最长 2048 个字符；保存时保留原文（不去除空白）。
    /// </summary>
    [StringLength(2048, ErrorMessage = "配置值长度不能超过 2048")]
    public string? ConfigValue { get; set; }

    /// <summary>
    /// 配置分组名称，必填，最长 64 个字符，默认 default；保存时去除首尾空白。
    /// </summary>
    [Required(ErrorMessage = "配置分组不能为空")]
    [StringLength(64, ErrorMessage = "配置分组长度不能超过 64")]
    public string GroupName { get; set; } = "default";

    /// <summary>
    /// 备注说明，可选，最长 512 个字符。
    /// </summary>
    [StringLength(512, ErrorMessage = "备注长度不能超过 512")]
    public string? Remark { get; set; }
}

/// <summary>
/// 编辑系统参数配置请求体（PUT api/system/configs/{id}）。字段与校验规则继承 CreateConfigRequest；服务端排除自身校验配置键唯一，保持原 IsBuiltIn 标记不变。
/// </summary>
public class UpdateConfigRequest : CreateConfigRequest
{
}

#endregion

#region Files

/// <summary>
/// 系统文件分页查询条件（GET api/system/files）。继承 PagedQuery 的分页与 Keyword 能力（关键字模糊匹配原始文件名），并可按扩展名精确筛选，结果按 Id 倒序排列。
/// </summary>
public class FileQuery : PagedQuery
{
    /// <summary>
    /// 按文件扩展名精确筛选，需包含前导点（如 .pdf、.png），服务端会统一转为小写并去除首尾空白后与库中值比较；为空时不过滤。
    /// </summary>
    public string? Extension { get; set; }
    /// <summary>按关联业务对象类型精确筛选文件，可为空。</summary>
    public string? BizType { get; set; }
    /// <summary>按关联业务对象主键精确筛选文件，可为空。</summary>
    public long? BizId { get; set; }
    /// <summary>
    /// 按目录层级筛选文件（可空）：传入目录相对路径（如「制度文件/财务」）时返回该目录及其所有子目录下的文件；
    /// 为空时返回全部目录文件，服务端会按相对路径规范化规则去除空段与 . / .. 段。
    /// </summary>
    public string? DirectoryPath { get; set; }
}

/// <summary>
/// 系统文件元数据响应模型，用于文件分页查询（GET api/system/files）和上传返回（POST api/system/files/upload）。下载通过 Url 字段对应的受控接口完成，文件名与大小等仅作展示与审计。
/// </summary>
public class FileDto
{
    /// <summary>
    /// 文件主键编号（SysFile.Id），同时作为下载路径 /api/system/files/{id}/download 的标识。
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// 上传时的原始文件名（已去除路径部分，超过 240 个字符会截断），用于界面展示和下载时作为默认文件名；实际存储使用随机 GUID 名称。
    /// </summary>
    public string OriginalName { get; set; } = string.Empty;
    /// <summary>
    /// 文件扩展名，统一保存为带点小写形式（如 .png、.xlsx）；上传时需在系统配置的扩展名白名单内。
    /// </summary>
    public string Extension { get; set; } = string.Empty;
    /// <summary>
    /// 文件字节大小（Bytes），上传时必须大于 0 且不超过系统配置的单文件大小上限（MaxSizeMb）。
    /// </summary>
    public long Size { get; set; }
    /// <summary>
    /// 文件 MIME 类型，上传时取客户端声明值，缺省回退为 application/octet-stream；下载响应时用于设置 Content-Type。
    /// </summary>
    public string? ContentType { get; set; }
    /// <summary>
    /// 文件下载访问地址，由服务端在上传后生成，格式为 /api/system/files/{id}/download；下载时按系统水印配置对文本类文件追加水印。
    /// </summary>
    public string Url { get; set; } = string.Empty;
    /// <summary>
    /// 实际存储提供方标识：默认 local 表示本地磁盘存储，配置为 MinIO 时为配置名（缺省 minio）；用于区分文件落地的存储类型。
    /// </summary>
    public string Provider { get; set; } = "local";
    /// <summary>
    /// 上传该文件的用户账号，由服务端从当前登录用户上下文写入，用于审计追踪。
    /// </summary>
    public string? CreateBy { get; set; }
    /// <summary>
    /// 文件记录创建时间，由服务端写入。
    /// </summary>
    public DateTime CreateTime { get; set; }
    /// <summary>关联业务对象类型（多态关联，例如 form_data、pay_order、approval_instance），未关联时为 null。</summary>
    public string? BizType { get; set; }
    /// <summary>关联业务对象主键，未关联时为 null。</summary>
    public long? BizId { get; set; }
    /// <summary>文件夹上传时保留的父级目录相对路径（如「资料/制度」），单文件上传时为 null。</summary>
    public string? RelativePath { get; set; }
}

/// <summary>
/// 文件在线预览的表格工作表模型：用于 xls/xlsx 按工作表返回二维字符串矩阵，供前端渲染为只读表格。
/// </summary>
public class FilePreviewSheetDto
{
    /// <summary>工作表名称（来自工作簿内 sheet 名称）。</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>工作表行数据：每行为单元格显示文本数组，空单元格使用空字符串占位。</summary>
    public List<List<string>> Rows { get; set; } = new();
}

/// <summary>
/// 文件在线预览的压缩包条目模型：用于 zip/rar 展示压缩包内部目录与文件列表，不执行解压落盘。
/// </summary>
public class FilePreviewArchiveEntryDto
{
    /// <summary>压缩包内条目的相对路径（目录以 / 结尾）。</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>条目原始字节大小；目录或未知大小显示为 0。</summary>
    public long Size { get; set; }
    /// <summary>是否为目录条目。</summary>
    public bool IsDirectory { get; set; }
}

/// <summary>
/// 文件在线预览响应模型（GET api/system/files/{id}/preview）：由服务端解析 Office 文档与压缩包并返回安全结构化内容，
/// 图片、PDF、纯文本、CSV 与 Markdown 由前端通过下载接口读取 Blob 后直接渲染，无需调用本接口。
/// </summary>
public class FilePreviewDto
{
    /// <summary>预览类型：html 表示服务端已转义的文档 HTML，text 表示纯文本，sheets 表示电子表格，archive 表示压缩包目录。</summary>
    public string Kind { get; set; } = "text";
    /// <summary>文档 HTML 内容（仅 docx 使用，服务端已对正文文本做 HTML 转义，可安全用于只读展示容器）。</summary>
    public string? Html { get; set; }
    /// <summary>纯文本内容（doc 旧格式使用）。</summary>
    public string? Text { get; set; }
    /// <summary>电子表格工作表集合（xls/xlsx 使用）。</summary>
    public List<FilePreviewSheetDto> Sheets { get; set; } = new();
    /// <summary>压缩包条目列表（zip/rar 使用）。</summary>
    public List<FilePreviewArchiveEntryDto> Entries { get; set; } = new();
    /// <summary>解析结果是否因保护上限被截断（超出工作表行/列、压缩包条目或文本长度限制时为 true）。</summary>
    public bool Truncated { get; set; }
}

/// <summary>
/// 文件目录树节点模型（GET api/system/files/directories）：由 sys_file.relative_path 按斜杠路径拆分聚合而成，
/// 支持多级目录嵌套展示；节点带目录自身直属文件数与包含所有下级子目录的累计文件数。
/// </summary>
public class FileDirectoryNodeDto
{
    /// <summary>当前层级目录名称（路径最后一段）。</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>目录完整相对路径（如「制度文件/财务」），用于目录筛选参数与前端节点唯一标识。</summary>
    public string Path { get; set; } = string.Empty;
    /// <summary>父级目录完整相对路径，顶级目录为空字符串。</summary>
    public string ParentPath { get; set; } = string.Empty;
    /// <summary>直接位于该目录下的文件数量（不包含子目录中的文件）。</summary>
    public int DirectFileCount { get; set; }
    /// <summary>该目录及全部下级子目录中的累计文件数量，用于树节点展示。</summary>
    public int TotalFileCount { get; set; }
    /// <summary>按名称排序的下级子目录集合。</summary>
    public List<FileDirectoryNodeDto> Children { get; set; } = new();
}

/// <summary>
/// 文件目录树总览模型（GET api/system/files/directories）：返回当前租户未删除文件总数与按层级组织的目录树。
/// </summary>
public class FileDirectoryOverviewDto
{
    /// <summary>当前租户全部未删除文件数量（包含未分组到目录的单文件上传文件），用于“全部文件”根节点计数。</summary>
    public int TotalFileCount { get; set; }
    /// <summary>顶级目录节点集合，children 字段递归嵌套下级目录。</summary>
    public List<FileDirectoryNodeDto> Directories { get; set; } = new();
}

#endregion
