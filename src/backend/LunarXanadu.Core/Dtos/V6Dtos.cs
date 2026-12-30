// ------------------------------------------------------------
// 系统集成与扩展工具 · V6 DTO（V6Dtos.cs）
// 按分组包含：LDAP 目录登录（Ldap*，api/auth/ldap）、企业通讯录钉钉/企业微信拉取与同步
// （Contacts* / External*，api/system/contacts）、二维码 SVG 生成（QrCodeResultDto，api/tools/qrcode）、
// 数据库只读视图元数据与预览（DbView*，api/system/db-views）以及外部插件包安装/调用/加载清单
// （Plugin* / InstallPluginPackageRequest / LoadedPluginDto，api/system/plugin-packages），
// 由 LdapService、ContactsService、ToolService、DbViewService 与 PluginRuntimeService 使用。
// ------------------------------------------------------------
using System.ComponentModel.DataAnnotations;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Core.Dtos;

#region LDAP

/// <summary>
/// LDAP 登录配置开关响应模型（GET api/auth/ldap/config，匿名公开接口）。仅返回 LDAP 登录是否启用，供登录页决定是否展示目录账号登录入口，不暴露服务器地址、绑定账号等敏感配置。
/// </summary>
public class LdapConfigDto
{
    /// <summary>
    /// LDAP 目录登录功能是否启用（对应 LdapSettings.Enabled）；未启用时 LDAP 登录接口会返回业务异常。
    /// </summary>
    public bool Enabled { get; set; }
}

/// <summary>
/// LDAP 目录账号登录请求体（POST api/auth/ldap/login，匿名并受登录限流保护）。服务端按配置的 BindDn 搜索模式或 UserDnTemplate 模板模式进行目录绑定认证，成功后匹配本地同账号用户（允许时自动建号）并签发令牌，同时写入登录日志与审计信息。
/// </summary>
public class LdapLoginRequest
{
    /// <summary>
    /// LDAP 目录登录用户名，必填，长度不超过 128 个字符；服务端去除首尾空白后用于搜索过滤器/DN 拼接（已做 RFC 4515/4514 转义防注入）并匹配本地用户账号。
    /// </summary>
    [Required(ErrorMessage = "账号不能为空")]
    [StringLength(128)]
    public string Username { get; set; } = string.Empty;

    /// <summary>
    /// LDAP 目录账号密码，必填，长度不超过 128 个字符；仅用于向目录服务器执行绑定验证，不落库保存。
    /// </summary>
    [Required(ErrorMessage = "密码不能为空")]
    [StringLength(128)]
    public string Password { get; set; } = string.Empty;
}

#endregion

#region 企业通讯录

/// <summary>
/// 企业通讯录渠道状态响应模型（GET api/system/contacts/status），返回钉钉与企业微信渠道的启用开关及必要凭据是否配置完整，供前端判断可拉取或同步的渠道。
/// </summary>
public class ContactsStatusDto
{
    /// <summary>
    /// 钉钉通讯录渠道是否启用（对应 DingTalkSettings.Enabled）。
    /// </summary>
    public bool DingTalkEnabled { get; set; }
    /// <summary>
    /// 钉钉通讯录凭据是否配置完整：渠道已启用且 AppKey 与 AppSecret 均非空时为 true。
    /// </summary>
    public bool DingTalkConfigured { get; set; }
    /// <summary>
    /// 企业微信通讯录渠道是否启用（对应 WeComSettings.Enabled）。
    /// </summary>
    public bool WeComEnabled { get; set; }
    /// <summary>
    /// 企业微信通讯录凭据是否配置完整：渠道已启用且 CorpId 与 Secret 均非空时为 true。
    /// </summary>
    public bool WeComConfigured { get; set; }
}

/// <summary>
/// 远端通讯录部门模型，表示钉钉或企业微信返回的单个部门节点，用于拉取结果展示及同步本地机构（SysOrg）时的层级映射。
/// </summary>
public class ExternalDepartmentDto
{
    /// <summary>
    /// 远端部门标识（钉钉 dept_id / 企业微信 department id，均转为字符串保存），作为部门唯一键；同步到本地机构时编码为 dd_{id} 或 wc_{id}。
    /// </summary>
    public string Id { get; set; } = string.Empty;
    /// <summary>
    /// 远端部门名称，同步时写入本地机构 Name。
    /// </summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>
    /// 远端父部门标识，可为空；根部门的父标识通常为 0 或空，同步时用于构建本地机构 ParentId 父子关系。
    /// </summary>
    public string? ParentId { get; set; }
}

/// <summary>
/// 远端通讯录用户模型，表示钉钉或企业微信返回的单个成员，用于拉取结果展示及同步本地用户（SysUser）时的资料映射。
/// </summary>
public class ExternalContactUserDto
{
    /// <summary>
    /// 远端用户唯一标识（钉钉 userid / 企业微信 userid），同步到本地用户时账号编码为 dd_{userId} 或 wc_{userId}（超长截断至 64 位）。
    /// </summary>
    public string UserId { get; set; } = string.Empty;
    /// <summary>
    /// 远端用户姓名或昵称，同步时写入本地用户 Name（为空时回退编码账号）。
    /// </summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>
    /// 远端用户手机号，可为空；同步时写入本地用户 Phone。
    /// </summary>
    public string? Mobile { get; set; }
    /// <summary>
    /// 远端用户邮箱，可为空；同步时写入本地用户 Email。
    /// </summary>
    public string? Email { get; set; }
    /// <summary>
    /// 远端用户所属部门标识列表；同步时按顺序取首个能映射到本地机构的部门作为用户 OrgId，无有效部门时 OrgId 为 null。
    /// </summary>
    public List<string> DepartmentIds { get; set; } = [];
}

/// <summary>
/// 远端通讯录拉取结果响应模型（GET api/system/contacts/{provider}），汇总指定渠道返回的部门列表、用户列表及拉取时间，仅返回数据不写入本地数据库。
/// </summary>
public class ExternalContactsDto
{
    /// <summary>
    /// 通讯录渠道标识，规范化为小写：dingtalk 或 wecom。
    /// </summary>
    public string Provider { get; set; } = string.Empty;
    /// <summary>
    /// 远端部门列表，包含部门 Id、名称与父部门 Id。
    /// </summary>
    public List<ExternalDepartmentDto> Departments { get; set; } = [];
    /// <summary>
    /// 远端用户列表，包含用户 Id、姓名、手机号、邮箱及所属部门 Id 列表。
    /// </summary>
    public List<ExternalContactUserDto> Users { get; set; } = [];
    /// <summary>
    /// 本次拉取远端通讯录的时间，默认取当前服务器本地时间（DateTime.Now）。
    /// </summary>
    public DateTime FetchedAt { get; set; } = DateTime.Now;
}

/// <summary>
/// 通讯录同步结果响应模型（POST api/system/contacts/{provider}/sync），返回渠道标识、远端统计数量、本地新增/更新用户数量及中文摘要消息。
/// </summary>
public class ContactsSyncResultDto
{
    /// <summary>
    /// 本次同步的渠道标识，规范化为小写：dingtalk 或 wecom。
    /// </summary>
    public string Provider { get; set; } = string.Empty;
    /// <summary>
    /// 本次拉取到的远端部门总数（包含已存在和新建的部门）。
    /// </summary>
    public int DepartmentCount { get; set; }
    /// <summary>
    /// 本次拉取到的远端用户总数（去重后）。
    /// </summary>
    public int UserCount { get; set; }
    /// <summary>
    /// 本次同步在本地新建的用户数量。
    /// </summary>
    public int CreatedUsers { get; set; }
    /// <summary>
    /// 本次同步在本地更新了资料（姓名/邮箱/手机号/归属部门）的用户数量。
    /// </summary>
    public int UpdatedUsers { get; set; }
    /// <summary>
    /// 同步摘要消息，包含新建部门数以及用户新增、更新数量（如“同步完成：部门 2 新建，用户新增 3、更新 1”）。
    /// </summary>
    public string Message { get; set; } = string.Empty;
}

#endregion

#region 二维码工具

/// <summary>
/// 二维码生成结果响应模型（GET api/tools/qrcode）。服务端将查询参数 text 使用 M 级纠错编码为 SVG 矢量二维码，并返回原始文本与 SVG 内容。
/// </summary>
public class QrCodeResultDto
{
    /// <summary>
    /// 生成二维码所承载的原始文本内容，来源为查询参数 text（非空白且长度不超过 1000 个字符）。
    /// </summary>
    public string Text { get; set; } = string.Empty;
    /// <summary>
    /// 二维码的 SVG 矢量图字符串，图像边长由查询参数 size 指定（默认 240 像素，允许范围 80-800）。
    /// </summary>
    public string Svg { get; set; } = string.Empty;
}

#endregion

#region 数据库视图

/// <summary>
/// 数据库视图元数据分页查询条件（GET api/system/db-views）。继承 PagedQuery 的分页与 Keyword 能力（关键字模糊匹配视图名称、编码或描述），可按状态筛选，结果按编号倒序。
/// </summary>
public class DbViewQuery : PagedQuery
{
    /// <summary>
    /// 按视图元数据状态精确筛选：0 停用、1 启用；为空时不过滤。
    /// </summary>
    public int? Status { get; set; }
}

/// <summary>
/// 数据库视图元数据响应模型，用于数据视图分页、详情和保存回显。每个视图对应数据库中的物理视图 view_{code}，其 SQL 仅允许单条只读 SELECT/WITH 查询。
/// </summary>
public class DbViewDto
{
    /// <summary>
    /// 数据库视图元数据主键编号（SysDbView.Id）。
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// 视图显示名称，最长 128 个字符。
    /// </summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>
    /// 视图业务编码，最长 48 个字符，需匹配 ^[a-zA-Z][a-zA-Z0-9_]{1,47}$（字母开头，仅字母/数字/下划线），全局唯一并统一保存为小写；物理视图名为 view_{code}。
    /// </summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>
    /// 视图的只读查询 SQL 定义，最长 5000 个字符；保存时经规范化（去首尾空白与末尾分号）与只读安全校验，必须为单条 SELECT 或 WITH 查询，禁止分号多语句、注释及写操作/管理关键字。
    /// </summary>
    public string SqlDefinition { get; set; } = string.Empty;
    /// <summary>
    /// 视图描述说明，可选，最长 500 个字符。
    /// </summary>
    public string? Description { get; set; }
    /// <summary>
    /// 视图元数据状态：0 停用、1 启用。
    /// </summary>
    public int Status { get; set; }
    /// <summary>
    /// 创建该视图的操作人账号，由当前登录用户上下文写入。
    /// </summary>
    public string CreateBy { get; set; } = string.Empty;
    /// <summary>
    /// 视图元数据创建时间，由服务端写入。
    /// </summary>
    public DateTime CreateTime { get; set; }
    /// <summary>
    /// 视图元数据最近一次修改时间，未修改时为 null。
    /// </summary>
    public DateTime? UpdateTime { get; set; }
}

/// <summary>
/// 新增或编辑数据库视图请求体（POST /api/system/db-views 或 PUT /api/system/db-views/{id}）。服务端校验编码唯一并统一转小写，校验 SQL 只读安全后同步创建/替换物理视图 view_{code}；编辑时若编码变化会清理旧物理视图。
/// </summary>
public class SaveDbViewRequest
{
    /// <summary>
    /// 视图名称，必填，长度不超过 128 个字符，保存时去除首尾空白。
    /// </summary>
    [Required(ErrorMessage = "视图名称不能为空")]
    [StringLength(128)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 视图编码，必填，长度不超过 48 个字符，需匹配 ^[a-zA-Z][a-zA-Z0-9_]{1,47}$（字母开头，2-48 位字母/数字/下划线），在未删除视图中唯一；服务端保存时统一转小写。
    /// </summary>
    [Required(ErrorMessage = "视图编码不能为空")]
    [StringLength(48)]
    [RegularExpression("^[a-zA-Z][a-zA-Z0-9_]{1,47}$", ErrorMessage = "视图编码必须以字母开头，仅包含字母、数字、下划线")]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 视图查询 SQL，必填，长度不超过 5000 个字符；仅支持单条 SELECT/WITH 只读查询，禁止多语句（分号）、SQL 注释及 insert/update/delete/drop/alter/create 等写操作或管理关键字，末尾分号会被自动剥离。
    /// </summary>
    [Required(ErrorMessage = "查询 SQL 不能为空")]
    [StringLength(5000)]
    public string SqlDefinition { get; set; } = string.Empty;

    /// <summary>
    /// 视图描述说明，可选，最长 500 个字符，保存时去除首尾空白。
    /// </summary>
    [StringLength(500)]
    public string? Description { get; set; }

    /// <summary>
    /// 视图状态：0 停用、1 启用，取值范围 0-1，默认 1。
    /// </summary>
    [Range(0, 1)]
    public int Status { get; set; } = 1;
}

/// <summary>
/// 数据库视图数据预览响应模型（POST api/system/db-views/{id}/preview）。对物理视图 view_{code} 执行 SELECT * ... LIMIT 100，返回物理视图名、列名列表、最多 100 行数据及实际行数。
/// </summary>
public class DbViewPreviewDto
{
    /// <summary>
    /// 被预览的数据库视图元数据主键编号。
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// 实际查询的物理视图名称，格式为 view_{code}（code 为视图小写编码）。
    /// </summary>
    public string ViewName { get; set; } = string.Empty;
    /// <summary>
    /// 查询结果列名列表，保持数据库返回的列顺序。
    /// </summary>
    public List<string> Columns { get; set; } = [];
    /// <summary>
    /// 查询结果行数据列表，每行为“列名→单元格值”的字典，数据库 NULL 值转为 null。
    /// </summary>
    public List<Dictionary<string, object?>> Rows { get; set; } = [];
    /// <summary>
    /// 本次预览实际返回的行数（最多 100）。
    /// </summary>
    public int ReturnedCount { get; set; }
}

#endregion

#region 外部插件包

/// <summary>
/// 上传安装外部插件包请求体（POST api/system/plugin-packages/install）。PackageBase64 解码后应为 ZIP 压缩包，内含 plugin.json 清单和入口 DLL，安装后从独立目录加载并记录 SysPlugin/SysPluginVersion。
/// </summary>
public class InstallPluginPackageRequest
{
    /// <summary>
    /// 外部插件 ZIP 包的 Base64 编码内容，必填；服务端校验 Base64 合法性、包大小上限（配置 MaxPackageBytes）、文件数量、路径穿越与文件类型（仅允许 .dll/.json/.pdb/.deps/.xml），要求包含 plugin.json（code、name、version、entryType 等）及 DLL 文件。
    /// </summary>
    [Required(ErrorMessage = "插件包内容不能为空")]
    public string PackageBase64 { get; set; } = string.Empty;
}

/// <summary>
/// 调用外部插件包动作请求体（POST api/system/plugin-packages/{code}/invoke）。服务端定位已加载的插件实例并调用其 Execute(action, payload)，将返回文本放入 PluginPackageResultDto.Message。
/// </summary>
public class PluginInvokeRequest
{
    /// <summary>
    /// 插件动作名称，必填，长度不超过 64 个字符，默认 echo；传给插件实现的 Execute 方法以区分业务动作。
    /// </summary>
    [Required(ErrorMessage = "动作名称不能为空")]
    [StringLength(64)]
    public string Action { get; set; } = "echo";

    /// <summary>
    /// 传递给插件动作的可选负载字符串，长度不超过 4000 个字符，可为空；原样传入插件 Execute 方法。
    /// </summary>
    [StringLength(4000)]
    public string? Payload { get; set; }
}

/// <summary>
/// 外部插件包操作结果响应模型，用于安装（POST install）、动作调用（POST {code}/invoke）等接口返回插件标识、版本、入口类型、加载状态及消息。
/// </summary>
public class PluginPackageResultDto
{
    /// <summary>
    /// 插件主记录主键编号（SysPlugin.Id）；动作调用场景未返回主记录 Id 时为 0。
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// 插件编码，来自 plugin.json 的 code（小写字母、数字与短横线，2-64 位），动作调用时回显为规范化小写编码。
    /// </summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>
    /// 插件名称，来自 plugin.json 的 name；动作调用结果中为空字符串。
    /// </summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>
    /// 插件版本号（x.y.z 格式），来自 plugin.json 或运行时已加载版本。
    /// </summary>
    public string Version { get; set; } = string.Empty;
    /// <summary>
    /// 插件入口类型全名，来自 plugin.json 的 entryType，需实现 ILunarPlugin 接口（如 Namespace.TypeName）。
    /// </summary>
    public string EntryType { get; set; } = string.Empty;
    /// <summary>
    /// 插件当前是否已成功加载到运行时内存中（安装后根据加载结果、动作调用固定为 true）。
    /// </summary>
    public bool Loaded { get; set; }
    /// <summary>
    /// 结果信息：安装成功时为提示文本“插件包安装并加载成功”，动作调用时为插件 Execute 方法返回的文本。
    /// </summary>
    public string Message { get; set; } = string.Empty;
}

/// <summary>
/// 运行时已加载外部插件清单项响应模型（GET api/system/plugin-packages/loaded），来自进程内存中的已加载字典，用于确认插件当前是否生效。
/// </summary>
public class LoadedPluginDto
{
    /// <summary>
    /// 已加载插件的编码（字典键，大小写不敏感）。
    /// </summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>
    /// 已加载插件的版本号。
    /// </summary>
    public string Version { get; set; } = string.Empty;
    /// <summary>
    /// 已加载插件的入口类型全名（实现 ILunarPlugin 的类型）。
    /// </summary>
    public string EntryType { get; set; } = string.Empty;
}

#endregion
