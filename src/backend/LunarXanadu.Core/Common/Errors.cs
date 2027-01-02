// ------------------------------------------------------------
// 文件说明：业务异常、JWT 配置与角色/权限码常量（Core 通用层）。
// 主要职责：定义可预期业务失败使用的异常类型及错误码；提供 JWT 签发配置模型；
//           集中维护系统内置角色编码与全部菜单/按钮权限码，供全局异常处理、鉴权过滤器与数据初始化共用。
// ------------------------------------------------------------

namespace LunarXanadu.Core.Common;

/// <summary>
/// 可预期的业务异常。
/// 用于表达参数校验失败、权限不足、资源不存在或业务状态冲突等应返回给调用方的错误；
/// 全局异常处理会以 Warning 记录该异常，并把 <see cref="Code"/> 归一化到 400-599 后作为响应状态码、将 <see cref="Exception.Message"/> 作为提示消息生成统一响应。
/// </summary>
public class BusinessException : Exception
{
    /// <summary>
    /// 业务错误码，通常采用 HTTP 语义状态码：默认 400 表示请求或业务规则不满足；401 未登录/令牌失效、403 无权限、404 资源不存在、409 状态冲突、500 内部错误等由抛出方指定。
    /// 全局异常处理仅原样采用 400-599 范围内的值作为响应状态码，其他取值会归一为 400。
    /// </summary>
    public int Code { get; }

    /// <summary>
    /// 创建业务异常并指定面向用户的错误消息与业务错误码。
    /// </summary>
    /// <param name="message">可直接展示给调用方的错误原因说明。</param>
    /// <param name="code">业务错误码，默认 400；常用 401、403、404、409、500 表达对应语义。</param>
    public BusinessException(string message, int code = 400) : base(message)
    {
        Code = code;
    }
}

/// <summary>
/// JWT 令牌配置（Jwt 配置节）。
/// 控制访问令牌的签发者、受众、HMAC-SHA256 签名密钥与有效期，以及刷新令牌的续期窗口；
/// 应用启动时校验密钥长度（至少 32 字节），密钥缺失或过短会直接阻止启动。
/// </summary>
public class JwtSettings
{
    /// <summary>
    /// JWT 签发者标识（iss 声明），默认 LunarXanadu；签发令牌与验证令牌时必须保持一致。
    /// </summary>
    public string Issuer { get; set; } = "LunarXanadu";
    /// <summary>
    /// JWT 受众标识（aud 声明），默认 LunarXanadu.Client；用于限定令牌被哪些客户端或资源接受。
    /// </summary>
    public string Audience { get; set; } = "LunarXanadu.Client";
    /// <summary>
    /// HMAC-SHA256 对称签名密钥，默认空字符串；应用启动要求 UTF-8 字节数至少 32，生产环境必须通过环境变量或密钥管理注入高熵随机值，泄露后可伪造访问令牌。
    /// </summary>
    public string SecretKey { get; set; } = string.Empty;
    /// <summary>
    /// 访问令牌有效期，单位分钟，默认 120；用于计算 JWT 过期时间与登录响应中的有效秒数，过期后需通过刷新令牌续期。
    /// </summary>
    public int AccessTokenMinutes { get; set; } = 120;
    /// <summary>
    /// 刷新令牌有效期，单位天，默认 7；控制登录会话可续期的窗口，超过后刷新失败需重新登录。
    /// </summary>
    public int RefreshTokenDays { get; set; } = 7;
}

/// <summary>
/// 系统内置角色编码常量集合。
/// 角色编码写入角色表并关联用户角色，初始化数据和鉴权逻辑依赖这些固定值判断内置角色身份，修改时需同步数据库种子数据。
/// </summary>
public static class RoleCodes
{
    /// <summary>
    /// 超级管理员角色编码（super_admin）；种子数据为其授予全部菜单与权限，系统按该编码识别可执行跨租户或全局管理操作的角色。
    /// </summary>
    public const string SuperAdmin = "super_admin";
}

/// <summary>
/// 全系统菜单与按钮权限码常量集合。
/// 每个字符串对应菜单/按钮表的 PermissionCode，由后端 [Permission] 鉴权过滤器校验，并供前端按钮权限判断与启动初始化种子数据使用；
/// 命名采用“模块:资源:动作”格式，新增、改名或删除权限码时必须同步初始化数据与前端权限映射。
/// </summary>
public static class PermissionCodes
{
    /// <summary>
    /// 查看仪表盘首页及统计概览数据的权限码。
    /// </summary>
    public const string DashboardView = "dashboard:view";

    // 用户管理权限组：用于控制后台用户账号的全生命周期操作以及批量导入导出入口。
    /// <summary>
    /// 用户管理相关权限码分组（system:user:*），覆盖用户查询、新增、编辑、删除、重置密码、角色分配与导入导出。
    /// </summary>
    public static class User
    {
        /// <summary>
        /// 查询用户列表与用户详情的权限码；控制用户管理页面访问及列表接口。
        /// </summary>
        public const string List = "system:user:list";
        /// <summary>
        /// 新增用户的权限码；允许创建新的后台登录账号并填写基础资料。
        /// </summary>
        public const string Create = "system:user:create";
        /// <summary>
        /// 编辑用户资料、联系方式与状态的权限码；允许修改已有用户信息。
        /// </summary>
        public const string Update = "system:user:update";
        /// <summary>
        /// 删除用户的权限码；允许对指定用户执行删除操作。
        /// </summary>
        public const string Delete = "system:user:delete";
        /// <summary>
        /// 重置指定用户登录密码的权限码；管理员无需知道旧密码即可为他人设置新密码。
        /// </summary>
        public const string ResetPassword = "system:user:reset-password";
        /// <summary>
        /// 为用户分配或调整角色的权限码；决定用户可获得的菜单与操作权限范围。
        /// </summary>
        public const string AssignRole = "system:user:assign-role";
        /// <summary>
        /// 导出用户数据的权限码；允许将用户列表按条件导出为文件。
        /// </summary>
        public const string Export = "system:user:export";
        /// <summary>
        /// 导入用户数据的权限码；允许批量导入用户账号及基础信息。
        /// </summary>
        public const string Import = "system:user:import";
    }

    // 角色管理权限组：用于控制角色定义维护和角色菜单授权操作。
    /// <summary>
    /// 角色管理相关权限码分组（system:role:*），覆盖角色维护与菜单权限分配。
    /// </summary>
    public static class Role
    {
        /// <summary>
        /// 查询角色列表与角色详情的权限码。
        /// </summary>
        public const string List = "system:role:list";
        /// <summary>
        /// 新增角色的权限码；允许创建新的权限角色。
        /// </summary>
        public const string Create = "system:role:create";
        /// <summary>
        /// 编辑角色名称、编码、状态等信息的权限码；允许修改已有角色。
        /// </summary>
        public const string Update = "system:role:update";
        /// <summary>
        /// 删除角色的权限码；允许移除不再使用的角色定义。
        /// </summary>
        public const string Delete = "system:role:delete";
        /// <summary>
        /// 为角色分配菜单与按钮权限的权限码；决定该角色可见菜单和可操作按钮。
        /// </summary>
        public const string AssignMenu = "system:role:assign-menu";
    }

    // 菜单管理权限组：用于控制导航菜单与按钮资源的配置维护。
    /// <summary>
    /// 菜单与按钮资源管理权限码分组（system:menu:*），覆盖菜单树查询和增删改。
    /// </summary>
    public static class Menu
    {
        /// <summary>
        /// 查询菜单树与菜单详情的权限码；用于菜单管理页面及权限配置选择。
        /// </summary>
        public const string List = "system:menu:list";
        /// <summary>
        /// 新增菜单或按钮资源的权限码；允许扩展系统导航与操作项。
        /// </summary>
        public const string Create = "system:menu:create";
        /// <summary>
        /// 编辑菜单或按钮资源名称、路径、权限码等属性的权限码。
        /// </summary>
        public const string Update = "system:menu:update";
        /// <summary>
        /// 删除菜单或按钮资源的权限码；删除后对应导航或按钮不再展示。
        /// </summary>
        public const string Delete = "system:menu:delete";
    }

    // 组织管理权限组：用于控制部门/组织树查询及节点维护。
    /// <summary>
    /// 组织/部门管理权限码分组（system:org:*），覆盖组织树查询与部门增删改。
    /// </summary>
    public static class Org
    {
        /// <summary>
        /// 查询组织/部门树与部门详情列表的权限码。
        /// </summary>
        public const string List = "system:org:list";
        /// <summary>
        /// 新增组织或部门的权限码；允许在组织树中创建节点。
        /// </summary>
        public const string Create = "system:org:create";
        /// <summary>
        /// 编辑组织或部门名称、上级、负责人等信息的权限码。
        /// </summary>
        public const string Update = "system:org:update";
        /// <summary>
        /// 删除组织或部门的权限码；允许移除指定组织节点。
        /// </summary>
        public const string Delete = "system:org:delete";
    }

    // 岗位管理权限组：用于控制岗位字典式维护操作。
    /// <summary>
    /// 岗位管理权限码分组（system:position:*），覆盖岗位列表与维护操作。
    /// </summary>
    public static class Position
    {
        /// <summary>
        /// 查询岗位列表与岗位详情的权限码。
        /// </summary>
        public const string List = "system:position:list";
        /// <summary>
        /// 新增岗位的权限码；允许创建新的职务/岗位定义。
        /// </summary>
        public const string Create = "system:position:create";
        /// <summary>
        /// 编辑岗位信息的权限码；允许修改岗位名称、编码、状态等。
        /// </summary>
        public const string Update = "system:position:update";
        /// <summary>
        /// 删除岗位的权限码；允许移除不再使用的岗位。
        /// </summary>
        public const string Delete = "system:position:delete";
    }

    // 字典管理权限组：用于控制下拉选项与字典项配置维护。
    /// <summary>
    /// 数据字典管理权限码分组（system:dict:*），覆盖字典类型与字典项的查询和维护。
    /// </summary>
    public static class Dict
    {
        /// <summary>
        /// 查询数据字典类型与字典项列表的权限码。
        /// </summary>
        public const string List = "system:dict:list";
        /// <summary>
        /// 新增字典类型或字典项的权限码；用于维护下拉选项与枚举配置。
        /// </summary>
        public const string Create = "system:dict:create";
        /// <summary>
        /// 编辑字典类型或字典项内容、排序与状态的权限码。
        /// </summary>
        public const string Update = "system:dict:update";
        /// <summary>
        /// 删除字典类型或字典项的权限码。
        /// </summary>
        public const string Delete = "system:dict:delete";
    }

    // 参数配置权限组：用于控制系统运行参数的查看与修改。
    /// <summary>
    /// 系统参数配置权限码分组（system:config:*），覆盖参数列表查询与增删改。
    /// </summary>
    public static class Config
    {
        /// <summary>
        /// 查询系统参数配置列表与配置值的权限码。
        /// </summary>
        public const string List = "system:config:list";
        /// <summary>
        /// 新增系统参数配置项的权限码。
        /// </summary>
        public const string Create = "system:config:create";
        /// <summary>
        /// 修改系统参数配置值或配置描述的权限码；变更可能影响运行时业务行为。
        /// </summary>
        public const string Update = "system:config:update";
        /// <summary>
        /// 删除系统参数配置项的权限码。
        /// </summary>
        public const string Delete = "system:config:delete";
    }

    // 文件管理权限组：用于控制文件元数据查询、上传和删除。
    /// <summary>
    /// 文件管理权限码分组（system:file:*），覆盖已上传文件列表、上传与删除。
    /// </summary>
    public static class File
    {
        /// <summary>
        /// 查询已上传文件元数据列表与文件详情的权限码。
        /// </summary>
        public const string List = "system:file:list";
        /// <summary>
        /// 上传文件的权限码；上传内容还需通过大小与扩展名白名单校验。
        /// </summary>
        public const string Upload = "system:file:upload";
        /// <summary>
        /// 删除文件记录及其实际存储对象的权限码。
        /// </summary>
        public const string Delete = "system:file:delete";
    }

    // 日志管理权限组：用于控制审计日志查看、清理与归档导出。
    /// <summary>
    /// 日志管理权限码分组（system:log:*），覆盖登录日志、操作日志查询、清理与归档。
    /// </summary>
    public static class Log
    {
        /// <summary>
        /// 查看用户登录日志的权限码；用于审计登录成功与失败记录。
        /// </summary>
        public const string Login = "system:log:login";
        /// <summary>
        /// 查看用户操作日志的权限码；用于追踪后台增删改等业务操作。
        /// </summary>
        public const string Operation = "system:log:operation";
        /// <summary>
        /// 清空登录日志与操作日志的权限码；属于高风险清理操作。
        /// </summary>
        public const string Clear = "system:log:clear";
        /// <summary>
        /// 归档与导出历史日志的权限码；允许生成日志归档文件并下载。
        /// </summary>
        public const string Archive = "system:log:archive";
    }

    // 邮件管理权限组：用于控制邮件记录查询和发送操作。
    /// <summary>
    /// 邮件管理权限码分组（system:email:*），覆盖邮件发送记录查询与发送邮件。
    /// </summary>
    public static class Email
    {
        /// <summary>
        /// 查看邮件发送记录与邮件服务配置概览的权限码。
        /// </summary>
        public const string List = "system:email:list";
        /// <summary>
        /// 发送邮件或利用邮件模板发送测试/业务邮件的权限码。
        /// </summary>
        public const string Send = "system:email:send";
    }

    // 领域事件监控权限组：用于排查事件持久化与处理器执行情况。
    /// <summary>
    /// 领域事件监控权限码分组（monitor:event:*），用于查看领域事件落库与分发记录。
    /// </summary>
    public static class DomainEvent
    {
        /// <summary>
        /// 查看领域事件落库记录与分发状态的权限码；用于排查事件处理失败与消息轨迹。
        /// </summary>
        public const string List = "monitor:event:list";
    }

    // 邮件模板权限组：用于控制邮件模板的维护操作。
    /// <summary>
    /// 邮件模板管理权限码分组（system:email-template:*），覆盖模板查询与增删改。
    /// </summary>
    public static class EmailTemplate
    {
        /// <summary>
        /// 查询邮件模板列表与模板内容的权限码。
        /// </summary>
        public const string List = "system:email-template:list";
        /// <summary>
        /// 新增邮件模板的权限码；允许定义主题、正文与模板变量。
        /// </summary>
        public const string Create = "system:email-template:create";
        /// <summary>
        /// 编辑邮件模板内容的权限码。
        /// </summary>
        public const string Update = "system:email-template:update";
        /// <summary>
        /// 删除邮件模板的权限码。
        /// </summary>
        public const string Delete = "system:email-template:delete";
    }

    // IP 归属地权限组：用于维护 IP 段与地域归属的映射规则。
    /// <summary>
    /// IP 归属地管理权限码分组（system:ip-location:*），覆盖 IP 段规则查询与增删改。
    /// </summary>
    public static class IpLocation
    {
        /// <summary>
        /// 查询 IP 归属地规则或 IP 段列表的权限码。
        /// </summary>
        public const string List = "system:ip-location:list";
        /// <summary>
        /// 新增 IP 归属地记录的权限码；允许配置 IP 段与归属地对应关系。
        /// </summary>
        public const string Create = "system:ip-location:create";
        /// <summary>
        /// 编辑 IP 归属地规则的权限码；允许修改已有 IP 段或归属信息。
        /// </summary>
        public const string Update = "system:ip-location:update";
        /// <summary>
        /// 删除 IP 归属地规则的权限码。
        /// </summary>
        public const string Delete = "system:ip-location:delete";
    }

    // 备份管理权限组：用于控制数据库备份与恢复等运维操作。
    /// <summary>
    /// 数据库备份管理权限码分组（monitor:backup:*），覆盖备份列表、创建、恢复与删除。
    /// </summary>
    public static class Backup
    {
        /// <summary>
        /// 查看数据库备份记录与备份文件列表的权限码。
        /// </summary>
        public const string List = "monitor:backup:list";
        /// <summary>
        /// 创建数据库备份的权限码；执行前会读取备份输出目录配置。
        /// </summary>
        public const string Create = "monitor:backup:create";
        /// <summary>
        /// 从已有备份文件恢复数据库的权限码；属于高风险运维操作。
        /// </summary>
        public const string Restore = "monitor:backup:restore";
        /// <summary>
        /// 删除数据库备份文件及记录的权限码。
        /// </summary>
        public const string Delete = "monitor:backup:delete";
    }

    // 短信管理权限组：用于控制短信日志查看与短信发送。
    /// <summary>
    /// 短信管理权限码分组（system:sms:*），覆盖短信发送记录查询与发送短信。
    /// </summary>
    public static class Sms
    {
        /// <summary>
        /// 查看短信发送日志与短信服务配置的权限码。
        /// </summary>
        public const string List = "system:sms:list";
        /// <summary>
        /// 通过配置的短信通道发送短信的权限码。
        /// </summary>
        public const string Send = "system:sms:send";
    }

    // 机器人通知权限组：用于控制群机器人测试与通知发送。
    /// <summary>
    /// 机器人通知权限码分组（system:robot:*），覆盖机器人配置查看与发送测试消息。
    /// </summary>
    public static class Robot
    {
        /// <summary>
        /// 查看机器人通知配置状态与相关测试页面的权限码。
        /// </summary>
        public const string List = "system:robot:list";
        /// <summary>
        /// 向钉钉或企业微信机器人发送测试/通知消息的权限码。
        /// </summary>
        public const string Send = "system:robot:send";
    }

    // 审批管理权限组：用于区分流程配置、发起申请与审批处理三类操作。
    /// <summary>
    /// 审批流程与实例权限码分组（approval:*），覆盖流程定义维护、发起申请、列表查询与审批处理。
    /// </summary>
    public static class Approval
    {
        /// <summary>
        /// 查询审批流程定义列表与流程详情的权限码。
        /// </summary>
        public const string FlowList = "approval:flow:list";
        /// <summary>
        /// 新增审批流程定义的权限码；允许配置审批节点与流转规则。
        /// </summary>
        public const string FlowCreate = "approval:flow:create";
        /// <summary>
        /// 编辑审批流程定义的权限码；允许调整节点、条件与状态。
        /// </summary>
        public const string FlowUpdate = "approval:flow:update";
        /// <summary>
        /// 删除审批流程定义的权限码；已发起实例通常仍保留历史记录。
        /// </summary>
        public const string FlowDelete = "approval:flow:delete";
        /// <summary>
        /// 发起审批申请并创建审批实例的权限码。
        /// </summary>
        public const string InstanceCreate = "approval:instance:create";
        /// <summary>
        /// 查看审批实例列表、我的申请与待办任务的权限码。
        /// </summary>
        public const string InstanceList = "approval:instance:list";
        /// <summary>
        /// 处理审批任务的权限码；允许对待办任务执行通过、驳回、转交、加签等审批操作。
        /// </summary>
        public const string Approve = "approval:approve";
        /// <summary>
        /// 查询租户单据流程配置列表与字段目录的权限码。
        /// </summary>
        public const string DocFlowList = "approval:docflow:list";
        /// <summary>
        /// 新增租户单据流程配置的权限码；允许将单据绑定到审批流程。
        /// </summary>
        public const string DocFlowCreate = "approval:docflow:create";
        /// <summary>
        /// 编辑租户单据流程配置的权限码；允许调整流程、启用状态与发起条件。
        /// </summary>
        public const string DocFlowUpdate = "approval:docflow:update";
        /// <summary>
        /// 删除租户单据流程配置的权限码。
        /// </summary>
        public const string DocFlowDelete = "approval:docflow:delete";
        /// <summary>
        /// 访问“发起流程”中心（流程目录、统计与表单绑定发起）的权限码。
        /// </summary>
        public const string StartCenter = "approval:start:center";
        /// <summary>
        /// 访问“我发起的”流程实例独立列表页的权限码。
        /// </summary>
        public const string MineList = "approval:mine:list";
        /// <summary>
        /// 访问“待办任务”独立列表页的权限码。
        /// </summary>
        public const string TodoList = "approval:todo:list";
        /// <summary>
        /// 访问“已办任务”独立列表页的权限码。
        /// </summary>
        public const string DoneList = "approval:done:list";
        /// <summary>
        /// 访问“抄送我的”独立列表页的权限码。
        /// </summary>
        public const string CcList = "approval:cc:list";
    }

    /// <summary>
    /// 文档中心权限码分组（system:doc:*），覆盖文档列表、创建、编辑、删除、权限授予与分享管理。
    /// </summary>
    public static class Document
    {
        /// <summary>查看文档中心列表、详情与统计的权限码。</summary>
        public const string List = "system:doc:list";
        /// <summary>上传并创建文档元数据的权限码。</summary>
        public const string Create = "system:doc:create";
        /// <summary>编辑文档信息、标签、分类与发布状态的权限码。</summary>
        public const string Update = "system:doc:update";
        /// <summary>删除文档进入回收站、恢复与彻底删除的权限码。</summary>
        public const string Delete = "system:doc:delete";
        /// <summary>管理文档访问权限的权限码。</summary>
        public const string Permission = "system:doc:permission";
        /// <summary>创建、取消文档分享链接的权限码。</summary>
        public const string Share = "system:doc:share";
    }

    // 在线表单权限组：用于控制表单设计、填报与数据查看。
    /// <summary>
    /// 在线表单权限码分组（system:form:*），覆盖表单定义维护、数据提交与提交数据查看。
    /// </summary>
    public static class Form
    {
        /// <summary>
        /// 查询在线表单定义列表与表单详情的权限码。
        /// </summary>
        public const string List = "system:form:list";
        /// <summary>
        /// 新增在线表单定义的权限码；允许配置表单字段与布局。
        /// </summary>
        public const string Create = "system:form:create";
        /// <summary>
        /// 编辑在线表单定义与字段配置的权限码。
        /// </summary>
        public const string Update = "system:form:update";
        /// <summary>
        /// 删除在线表单定义的权限码。
        /// </summary>
        public const string Delete = "system:form:delete";
        /// <summary>
        /// 向在线表单提交业务数据的权限码。
        /// </summary>
        public const string Submit = "system:form:submit";
        /// <summary>
        /// 查看在线表单已提交数据的权限码；用于数据查询与导出。
        /// </summary>
        public const string Data = "system:form:data";
    }

    // 数据库视图权限组：用于区分视图查看、定义管理与数据查询。
    /// <summary>
    /// 数据库视图管理权限码分组（system:dbview:*），覆盖视图列表、视图定义管理与查询执行。
    /// </summary>
    public static class DbView
    {
        /// <summary>
        /// 查询数据库视图列表与视图定义的权限码。
        /// </summary>
        public const string List = "system:dbview:list";
        /// <summary>
        /// 创建、修改或删除数据库视图定义的权限码；属于数据结构管理操作。
        /// </summary>
        public const string Manage = "system:dbview:manage";
        /// <summary>
        /// 预览或执行数据库视图查询的权限码；允许按视图定义检索数据。
        /// </summary>
        public const string Execute = "system:dbview:execute";
    }

    // API Key 权限组：用于控制开放接口访问凭据的查看与管理。
    /// <summary>
    /// 开放平台 API Key 权限码分组（system:apikey:*），覆盖密钥列表查看与管理操作。
    /// </summary>
    public static class ApiKey
    {
        /// <summary>
        /// 查看开放平台 API Key 列表与状态的权限码。
        /// </summary>
        public const string List = "system:apikey:list";
        /// <summary>
        /// 创建、禁用、启用或删除 API Key 的权限码；用于开放接口访问凭据管理。
        /// </summary>
        public const string Manage = "system:apikey:manage";
    }

    // 支付管理权限组：用于控制支付订单查看与订单操作。
    /// <summary>
    /// 支付订单管理权限码分组（pay:order:*），覆盖支付订单查询与订单管理操作。
    /// </summary>
    public static class Payment
    {
        /// <summary>
        /// 查询支付订单列表与订单详情的权限码。
        /// </summary>
        public const string List = "pay:order:list";
        /// <summary>
        /// 管理支付订单的权限码；覆盖创建支付订单、确认/关闭订单等操作。
        /// </summary>
        public const string Manage = "pay:order:manage";
    }

    // 打印模板权限组：用于控制打印模板配置与 PDF 渲染。
    /// <summary>
    /// 打印模板权限码分组（system:print:*），覆盖模板维护与渲染打印。
    /// </summary>
    public static class PrintTemplate
    {
        /// <summary>
        /// 查询打印模板列表与模板内容的权限码。
        /// </summary>
        public const string List = "system:print:list";
        /// <summary>
        /// 新增打印模板的权限码；允许配置模板内容与变量。
        /// </summary>
        public const string Create = "system:print:create";
        /// <summary>
        /// 编辑打印模板的权限码。
        /// </summary>
        public const string Update = "system:print:update";
        /// <summary>
        /// 删除打印模板的权限码。
        /// </summary>
        public const string Delete = "system:print:delete";
        /// <summary>
        /// 渲染打印模板并生成 PDF 文档的权限码。
        /// </summary>
        public const string Render = "system:print:render";
    }

    // 数据大屏权限组：用于控制数据可视化大屏的访问。
    /// <summary>
    /// 数据大屏权限码分组（screen:*），控制大屏页面访问。
    /// </summary>
    public static class Screen
    {
        /// <summary>
        /// 查看数据大屏页面的权限码；控制大屏访问入口与数据展示接口。
        /// </summary>
        public const string View = "screen:view";
    }

    // 扩展管理权限组：用于控制租户、插件与外部集成配置。
    /// <summary>
    /// 扩展能力管理权限码分组（system:tenant、plugin、integration:*），覆盖租户、插件与系统集成配置管理。
    /// </summary>
    public static class Extension
    {
        /// <summary>
        /// 查询租户列表与租户详情的权限码；面向平台级多租户管理。
        /// </summary>
        public const string TenantList = "system:tenant:list";
        /// <summary>
        /// 新增、编辑或停用租户的权限码；影响租户资源与账号归属。
        /// </summary>
        public const string TenantManage = "system:tenant:manage";
        /// <summary>
        /// 查看插件列表、插件市场与已加载插件状态的权限码。
        /// </summary>
        public const string PluginList = "system:plugin:list";
        /// <summary>
        /// 安装、升级、启用、停用或卸载插件的权限码；涉及外部代码加载。
        /// </summary>
        public const string PluginUpdate = "system:plugin:update";
        /// <summary>
        /// 查看系统集成配置列表与集成状态的权限码。
        /// </summary>
        public const string IntegrationList = "system:integration:list";
        /// <summary>
        /// 新增、编辑或启停外部系统集成配置的权限码；变更会影响 RabbitMQ、Elasticsearch、文件存储等集成连接。
        /// </summary>
        public const string IntegrationManage = "system:integration:manage";
    }

    // 代码生成权限组：用于控制表结构查看与生成执行。
    /// <summary>
    /// 代码生成器权限码分组（system:codegen:*），覆盖数据表查看与代码生成。
    /// </summary>
    public static class CodeGen
    {
        /// <summary>
        /// 查看代码生成数据表与列信息的权限码。
        /// </summary>
        public const string List = "system:codegen:list";
        /// <summary>
        /// 执行代码生成并生成实体、服务、控制器、前端页面等文件的权限码。
        /// </summary>
        public const string Generate = "system:codegen:generate";
    }

    // 平台工具权限组：用于控制分布式 ID 与远程请求测试工具。
    /// <summary>
    /// 平台工具权限码分组（system:platform:*），覆盖分布式雪花 ID 生成与远程 HTTP 连通性测试。
    /// </summary>
    public static class Platform
    {
        /// <summary>
        /// 调用平台工具批量生成雪花 ID 的权限码；单次生成数量还受接口上限约束。
        /// </summary>
        public const string Id = "system:platform:id";
        /// <summary>
        /// 发起受控远程 HTTP 连通性测试的权限码；请求仍受基地址与主机白名单限制。
        /// </summary>
        public const string RemoteHttp = "system:platform:remote-http";
    }

    // 公告管理权限组：用于控制公告编辑与发布推送。
    /// <summary>
    /// 公告管理权限码分组（system:notice:*），覆盖公告查询、维护与发布。
    /// </summary>
    public static class Notice
    {
        /// <summary>
        /// 查询公告列表与公告详情的权限码。
        /// </summary>
        public const string List = "system:notice:list";
        /// <summary>
        /// 新增公告草稿的权限码；允许填写标题与正文内容。
        /// </summary>
        public const string Create = "system:notice:create";
        /// <summary>
        /// 编辑公告内容的权限码；允许修改已有公告。
        /// </summary>
        public const string Update = "system:notice:update";
        /// <summary>
        /// 删除公告的权限码。
        /// </summary>
        public const string Delete = "system:notice:delete";
        /// <summary>
        /// 发布或下线公告的权限码；发布会触发公告实时推送事件。
        /// </summary>
        public const string Publish = "system:notice:publish";
    }

    // 站内消息权限组：用于控制消息查看与发送。
    /// <summary>
    /// 站内消息权限码分组（system:message:*），覆盖消息列表查看与发送。
    /// </summary>
    public static class Message
    {
        /// <summary>
        /// 查看站内消息列表与消息记录的权限码。
        /// </summary>
        public const string List = "system:message:list";
        /// <summary>
        /// 向指定用户或全员发送站内消息的权限码。
        /// </summary>
        public const string Send = "system:message:send";
    }

    // 在线用户权限组：用于控制会话监控与强制退出。
    /// <summary>
    /// 在线用户监控权限码分组（monitor:online:*），覆盖在线会话查询与强制下线。
    /// </summary>
    public static class Online
    {
        /// <summary>
        /// 查看当前在线用户与会话列表的权限码。
        /// </summary>
        public const string List = "monitor:online:list";
        /// <summary>
        /// 强制指定在线用户会话下线的权限码；会推送强制退出通知。
        /// </summary>
        public const string ForceLogout = "monitor:online:force-logout";
        /// <summary>
        /// 在线用户 IP 黑名单管理权限码：用于拉黑 IP 与取消拉黑。
        /// </summary>
        public const string Blacklist = "monitor:online:blacklist";
    }

    // 定时任务权限组：用于控制调度任务配置与手动触发。
    /// <summary>
    /// 定时任务权限码分组（system:job:*），覆盖任务维护与手动立即执行。
    /// </summary>
    public static class Job
    {
        /// <summary>
        /// 查看定时任务列表与执行记录的权限码。
        /// </summary>
        public const string List = "system:job:list";
        /// <summary>
        /// 新增定时任务的权限码；允许配置执行计划与处理逻辑。
        /// </summary>
        public const string Create = "system:job:create";
        /// <summary>
        /// 编辑定时任务内容、执行计划或启停状态的权限码。
        /// </summary>
        public const string Update = "system:job:update";
        /// <summary>
        /// 删除定时任务的权限码。
        /// </summary>
        public const string Delete = "system:job:delete";
        /// <summary>
        /// 立即手动触发执行一次定时任务的权限码；不影响原有调度计划。
        /// </summary>
        public const string Run = "system:job:run";
        /// <summary>
        /// 使用高风险任务处理器的权限码：配置 HTTP 请求、SQL 执行、多步骤编排等处理器以及提交对应后台任务时必须具备该权限。
        /// </summary>
        public const string Advanced = "system:job:advanced";
    }

    // 敏感词权限组：用于控制敏感词库维护与内容检测。
    /// <summary>
    /// 敏感词管理权限码分组（system:sensitive:*），覆盖敏感词维护与文本检测。
    /// </summary>
    public static class Sensitive
    {
        /// <summary>
        /// 查看敏感词列表与敏感词配置的权限码。
        /// </summary>
        public const string List = "system:sensitive:list";
        /// <summary>
        /// 新增敏感词的权限码。
        /// </summary>
        public const string Create = "system:sensitive:create";
        /// <summary>
        /// 编辑敏感词内容、分类或替换策略的权限码。
        /// </summary>
        public const string Update = "system:sensitive:update";
        /// <summary>
        /// 删除敏感词的权限码。
        /// </summary>
        public const string Delete = "system:sensitive:delete";
        /// <summary>
        /// 对文本执行敏感词检测的权限码；用于内容校验与过滤预览。
        /// </summary>
        public const string Check = "system:sensitive:check";
    }

    // 后台任务权限组：用于控制异步任务队列管理操作。
    /// <summary>
    /// 后台任务队列权限码分组（monitor:task:*），覆盖任务查询、创建、取消与重试。
    /// </summary>
    public static class TaskQueue
    {
        /// <summary>
        /// 查看后台任务队列记录与任务执行状态的权限码。
        /// </summary>
        public const string List = "monitor:task:list";
        /// <summary>
        /// 创建并提交新的后台任务的权限码。
        /// </summary>
        public const string Create = "monitor:task:create";
        /// <summary>
        /// 取消待执行或执行中的后台任务的权限码。
        /// </summary>
        public const string Cancel = "monitor:task:cancel";
        /// <summary>
        /// 重新提交失败后台任务进行重试的权限码。
        /// </summary>
        public const string Retry = "monitor:task:retry";
    }

    // 服务器监控权限组：用于控制主机资源与运行状态查看。
    /// <summary>
    /// 服务器监控权限码分组（monitor:server:*），控制服务器运行状态查看。
    /// </summary>
    public static class Server
    {
        /// <summary>
        /// 查看服务器运行状态与资源监控信息的权限码。
        /// </summary>
        public const string View = "monitor:server:view";
    }

    // 工具箱权限组：用于控制编解码、哈希、国密等工具接口访问。
    /// <summary>
    /// 系统工具箱权限码分组（tools:*），控制开发与安全工具接口的使用。
    /// </summary>
    public static class Tools
    {
        /// <summary>
        /// 使用系统工具箱接口的权限码；覆盖编解码、哈希、国密运算、二维码与 ID 生成等工具。
        /// </summary>
        public const string Use = "tools:use";
    }
}
