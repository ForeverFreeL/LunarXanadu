// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Common/Errors.cs（核心领域模型、DTO、通用配置与抽象接口）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
namespace LunarXanadu.Core.Common;

/// <summary>
/// BusinessException：类型定义（src/backend/LunarXanadu.Core/Common/Errors.cs）
/// </summary>
public class BusinessException : Exception
{
    /// <summary>
    /// Code 属性：编码
    /// </summary>
    public int Code { get; }

    /// <summary>
    /// 构造函数：初始化 BusinessException 实例及其依赖
    /// </summary>
    public BusinessException(string message, int code = 400) : base(message)
    {
        Code = code;
    }
}

/// <summary>
/// JwtSettings：配置项/扩展定义（src/backend/LunarXanadu.Core/Common/Errors.cs）
/// </summary>
public class JwtSettings
{
    /// <summary>
    /// Issuer 属性：Issuer
    /// </summary>
    public string Issuer { get; set; } = "LunarXanadu";
    /// <summary>
    /// Audience 属性：Audience
    /// </summary>
    public string Audience { get; set; } = "LunarXanadu.Client";
    /// <summary>
    /// SecretKey 属性：凭证密钥
    /// </summary>
    public string SecretKey { get; set; } = string.Empty;
    /// <summary>
    /// AccessTokenMinutes 属性：Access 令牌 Minutes
    /// </summary>
    public int AccessTokenMinutes { get; set; } = 120;
    /// <summary>
    /// RefreshTokenDays 属性：刷新令牌 Days
    /// </summary>
    public int RefreshTokenDays { get; set; } = 7;
}

/// <summary>
/// RoleCodes：类型定义（src/backend/LunarXanadu.Core/Common/Errors.cs）
/// </summary>
public static class RoleCodes
{
    /// <summary>
    /// SuperAdmin 字段：Super 管理员
    /// </summary>
    public const string SuperAdmin = "super_admin";
}

/// <summary>
/// PermissionCodes：类型定义（src/backend/LunarXanadu.Core/Common/Errors.cs）
/// </summary>
public static class PermissionCodes
{
    /// <summary>
    /// DashboardView 字段：仪表盘视图
    /// </summary>
    public const string DashboardView = "dashboard:view";

    /// <summary>
    /// User：实体/领域模型（src/backend/LunarXanadu.Core/Common/Errors.cs）
    /// </summary>
    public static class User
    {
        /// <summary>
        /// List 字段：列表
        /// </summary>
        public const string List = "system:user:list";
        /// <summary>
        /// Create 字段：创建
        /// </summary>
        public const string Create = "system:user:create";
        /// <summary>
        /// Update 字段：更新
        /// </summary>
        public const string Update = "system:user:update";
        /// <summary>
        /// Delete 字段：删除
        /// </summary>
        public const string Delete = "system:user:delete";
        /// <summary>
        /// ResetPassword 字段：重置密码
        /// </summary>
        public const string ResetPassword = "system:user:reset-password";
        /// <summary>
        /// AssignRole 字段：Assign 角色
        /// </summary>
        public const string AssignRole = "system:user:assign-role";
        /// <summary>
        /// Export 字段：导出
        /// </summary>
        public const string Export = "system:user:export";
        /// <summary>
        /// Import 字段：导入
        /// </summary>
        public const string Import = "system:user:import";
    }

    /// <summary>
    /// Role：实体/领域模型（src/backend/LunarXanadu.Core/Common/Errors.cs）
    /// </summary>
    public static class Role
    {
        /// <summary>
        /// List 字段：列表
        /// </summary>
        public const string List = "system:role:list";
        /// <summary>
        /// Create 字段：创建
        /// </summary>
        public const string Create = "system:role:create";
        /// <summary>
        /// Update 字段：更新
        /// </summary>
        public const string Update = "system:role:update";
        /// <summary>
        /// Delete 字段：删除
        /// </summary>
        public const string Delete = "system:role:delete";
        /// <summary>
        /// AssignMenu 字段：Assign 菜单
        /// </summary>
        public const string AssignMenu = "system:role:assign-menu";
    }

    /// <summary>
    /// Menu：实体/领域模型（src/backend/LunarXanadu.Core/Common/Errors.cs）
    /// </summary>
    public static class Menu
    {
        /// <summary>
        /// List 字段：列表
        /// </summary>
        public const string List = "system:menu:list";
        /// <summary>
        /// Create 字段：创建
        /// </summary>
        public const string Create = "system:menu:create";
        /// <summary>
        /// Update 字段：更新
        /// </summary>
        public const string Update = "system:menu:update";
        /// <summary>
        /// Delete 字段：删除
        /// </summary>
        public const string Delete = "system:menu:delete";
    }

    /// <summary>
    /// Org：实体/领域模型（src/backend/LunarXanadu.Core/Common/Errors.cs）
    /// </summary>
    public static class Org
    {
        /// <summary>
        /// List 字段：列表
        /// </summary>
        public const string List = "system:org:list";
        /// <summary>
        /// Create 字段：创建
        /// </summary>
        public const string Create = "system:org:create";
        /// <summary>
        /// Update 字段：更新
        /// </summary>
        public const string Update = "system:org:update";
        /// <summary>
        /// Delete 字段：删除
        /// </summary>
        public const string Delete = "system:org:delete";
    }

    /// <summary>
    /// Position：类型定义（src/backend/LunarXanadu.Core/Common/Errors.cs）
    /// </summary>
    public static class Position
    {
        /// <summary>
        /// List 字段：列表
        /// </summary>
        public const string List = "system:position:list";
        /// <summary>
        /// Create 字段：创建
        /// </summary>
        public const string Create = "system:position:create";
        /// <summary>
        /// Update 字段：更新
        /// </summary>
        public const string Update = "system:position:update";
        /// <summary>
        /// Delete 字段：删除
        /// </summary>
        public const string Delete = "system:position:delete";
    }

    /// <summary>
    /// Dict：类型定义（src/backend/LunarXanadu.Core/Common/Errors.cs）
    /// </summary>
    public static class Dict
    {
        /// <summary>
        /// List 字段：列表
        /// </summary>
        public const string List = "system:dict:list";
        /// <summary>
        /// Create 字段：创建
        /// </summary>
        public const string Create = "system:dict:create";
        /// <summary>
        /// Update 字段：更新
        /// </summary>
        public const string Update = "system:dict:update";
        /// <summary>
        /// Delete 字段：删除
        /// </summary>
        public const string Delete = "system:dict:delete";
    }

    /// <summary>
    /// Config：实体/领域模型（src/backend/LunarXanadu.Core/Common/Errors.cs）
    /// </summary>
    public static class Config
    {
        /// <summary>
        /// List 字段：列表
        /// </summary>
        public const string List = "system:config:list";
        /// <summary>
        /// Create 字段：创建
        /// </summary>
        public const string Create = "system:config:create";
        /// <summary>
        /// Update 字段：更新
        /// </summary>
        public const string Update = "system:config:update";
        /// <summary>
        /// Delete 字段：删除
        /// </summary>
        public const string Delete = "system:config:delete";
    }

    /// <summary>
    /// File：类型定义（src/backend/LunarXanadu.Core/Common/Errors.cs）
    /// </summary>
    public static class File
    {
        /// <summary>
        /// List 字段：列表
        /// </summary>
        public const string List = "system:file:list";
        /// <summary>
        /// Upload 字段：上传
        /// </summary>
        public const string Upload = "system:file:upload";
        /// <summary>
        /// Delete 字段：删除
        /// </summary>
        public const string Delete = "system:file:delete";
    }

    /// <summary>
    /// Log：实体/领域模型（src/backend/LunarXanadu.Core/Common/Errors.cs）
    /// </summary>
    public static class Log
    {
        /// <summary>
        /// Login 字段：登录
        /// </summary>
        public const string Login = "system:log:login";
        /// <summary>
        /// Operation 字段：操作
        /// </summary>
        public const string Operation = "system:log:operation";
        /// <summary>
        /// Clear 字段：清空
        /// </summary>
        public const string Clear = "system:log:clear";
        /// <summary>
        /// Archive 字段：Archive
        /// </summary>
        public const string Archive = "system:log:archive";
    }

    /// <summary>
    /// Email：类型定义（src/backend/LunarXanadu.Core/Common/Errors.cs）
    /// </summary>
    public static class Email
    {
        /// <summary>
        /// List 字段：列表
        /// </summary>
        public const string List = "system:email:list";
        /// <summary>
        /// Send 字段：发送
        /// </summary>
        public const string Send = "system:email:send";
    }

    /// <summary>
    /// DomainEvent：领域/集成事件定义（src/backend/LunarXanadu.Core/Common/Errors.cs）
    /// </summary>
    public static class DomainEvent
    {
        /// <summary>
        /// List 字段：列表
        /// </summary>
        public const string List = "monitor:event:list";
    }

    /// <summary>
    /// EmailTemplate：类型定义（src/backend/LunarXanadu.Core/Common/Errors.cs）
    /// </summary>
    public static class EmailTemplate
    {
        /// <summary>
        /// List 字段：列表
        /// </summary>
        public const string List = "system:email-template:list";
        /// <summary>
        /// Create 字段：创建
        /// </summary>
        public const string Create = "system:email-template:create";
        /// <summary>
        /// Update 字段：更新
        /// </summary>
        public const string Update = "system:email-template:update";
        /// <summary>
        /// Delete 字段：删除
        /// </summary>
        public const string Delete = "system:email-template:delete";
    }

    /// <summary>
    /// IpLocation：类型定义（src/backend/LunarXanadu.Core/Common/Errors.cs）
    /// </summary>
    public static class IpLocation
    {
        /// <summary>
        /// List 字段：列表
        /// </summary>
        public const string List = "system:ip-location:list";
        /// <summary>
        /// Create 字段：创建
        /// </summary>
        public const string Create = "system:ip-location:create";
        /// <summary>
        /// Update 字段：更新
        /// </summary>
        public const string Update = "system:ip-location:update";
        /// <summary>
        /// Delete 字段：删除
        /// </summary>
        public const string Delete = "system:ip-location:delete";
    }

    /// <summary>
    /// Backup：类型定义（src/backend/LunarXanadu.Core/Common/Errors.cs）
    /// </summary>
    public static class Backup
    {
        /// <summary>
        /// List 字段：列表
        /// </summary>
        public const string List = "monitor:backup:list";
        /// <summary>
        /// Create 字段：创建
        /// </summary>
        public const string Create = "monitor:backup:create";
        /// <summary>
        /// Restore 字段：Restore
        /// </summary>
        public const string Restore = "monitor:backup:restore";
        /// <summary>
        /// Delete 字段：删除
        /// </summary>
        public const string Delete = "monitor:backup:delete";
    }

    /// <summary>
    /// Sms：类型定义（src/backend/LunarXanadu.Core/Common/Errors.cs）
    /// </summary>
    public static class Sms
    {
        /// <summary>
        /// List 字段：列表
        /// </summary>
        public const string List = "system:sms:list";
        /// <summary>
        /// Send 字段：发送
        /// </summary>
        public const string Send = "system:sms:send";
    }

    /// <summary>
    /// Robot：类型定义（src/backend/LunarXanadu.Core/Common/Errors.cs）
    /// </summary>
    public static class Robot
    {
        /// <summary>
        /// List 字段：列表
        /// </summary>
        public const string List = "system:robot:list";
        /// <summary>
        /// Send 字段：发送
        /// </summary>
        public const string Send = "system:robot:send";
    }

    /// <summary>
    /// Approval：类型定义（src/backend/LunarXanadu.Core/Common/Errors.cs）
    /// </summary>
    public static class Approval
    {
        /// <summary>
        /// FlowList 字段：流程列表
        /// </summary>
        public const string FlowList = "approval:flow:list";
        /// <summary>
        /// FlowCreate 字段：流程创建
        /// </summary>
        public const string FlowCreate = "approval:flow:create";
        /// <summary>
        /// FlowUpdate 字段：流程更新
        /// </summary>
        public const string FlowUpdate = "approval:flow:update";
        /// <summary>
        /// FlowDelete 字段：流程删除
        /// </summary>
        public const string FlowDelete = "approval:flow:delete";
        /// <summary>
        /// InstanceCreate 字段：实例创建
        /// </summary>
        public const string InstanceCreate = "approval:instance:create";
        /// <summary>
        /// InstanceList 字段：实例列表
        /// </summary>
        public const string InstanceList = "approval:instance:list";
        /// <summary>
        /// Approve 字段：Approve
        /// </summary>
        public const string Approve = "approval:approve";
    }

    /// <summary>
    /// Form：类型定义（src/backend/LunarXanadu.Core/Common/Errors.cs）
    /// </summary>
    public static class Form
    {
        /// <summary>
        /// List 字段：列表
        /// </summary>
        public const string List = "system:form:list";
        /// <summary>
        /// Create 字段：创建
        /// </summary>
        public const string Create = "system:form:create";
        /// <summary>
        /// Update 字段：更新
        /// </summary>
        public const string Update = "system:form:update";
        /// <summary>
        /// Delete 字段：删除
        /// </summary>
        public const string Delete = "system:form:delete";
        /// <summary>
        /// Submit 字段：Submit
        /// </summary>
        public const string Submit = "system:form:submit";
        /// <summary>
        /// Data 字段：数据
        /// </summary>
        public const string Data = "system:form:data";
    }

    /// <summary>
    /// DbView：类型定义（src/backend/LunarXanadu.Core/Common/Errors.cs）
    /// </summary>
    public static class DbView
    {
        /// <summary>
        /// List 字段：列表
        /// </summary>
        public const string List = "system:dbview:list";
        /// <summary>
        /// Manage 字段：Manage
        /// </summary>
        public const string Manage = "system:dbview:manage";
        /// <summary>
        /// Execute 字段：执行
        /// </summary>
        public const string Execute = "system:dbview:execute";
    }

    /// <summary>
    /// ApiKey：类型定义（src/backend/LunarXanadu.Core/Common/Errors.cs）
    /// </summary>
    public static class ApiKey
    {
        /// <summary>
        /// List 字段：列表
        /// </summary>
        public const string List = "system:apikey:list";
        /// <summary>
        /// Manage 字段：Manage
        /// </summary>
        public const string Manage = "system:apikey:manage";
    }

    /// <summary>
    /// Payment：类型定义（src/backend/LunarXanadu.Core/Common/Errors.cs）
    /// </summary>
    public static class Payment
    {
        /// <summary>
        /// List 字段：列表
        /// </summary>
        public const string List = "pay:order:list";
        /// <summary>
        /// Manage 字段：Manage
        /// </summary>
        public const string Manage = "pay:order:manage";
    }

    /// <summary>
    /// PrintTemplate：类型定义（src/backend/LunarXanadu.Core/Common/Errors.cs）
    /// </summary>
    public static class PrintTemplate
    {
        /// <summary>
        /// List 字段：列表
        /// </summary>
        public const string List = "system:print:list";
        /// <summary>
        /// Create 字段：创建
        /// </summary>
        public const string Create = "system:print:create";
        /// <summary>
        /// Update 字段：更新
        /// </summary>
        public const string Update = "system:print:update";
        /// <summary>
        /// Delete 字段：删除
        /// </summary>
        public const string Delete = "system:print:delete";
        /// <summary>
        /// Render 字段：渲染
        /// </summary>
        public const string Render = "system:print:render";
    }

    /// <summary>
    /// Screen：类型定义（src/backend/LunarXanadu.Core/Common/Errors.cs）
    /// </summary>
    public static class Screen
    {
        /// <summary>
        /// View 字段：视图
        /// </summary>
        public const string View = "screen:view";
    }

    /// <summary>
    /// Extension：类型定义（src/backend/LunarXanadu.Core/Common/Errors.cs）
    /// </summary>
    public static class Extension
    {
        /// <summary>
        /// TenantList 字段：租户列表
        /// </summary>
        public const string TenantList = "system:tenant:list";
        /// <summary>
        /// TenantManage 字段：租户 Manage
        /// </summary>
        public const string TenantManage = "system:tenant:manage";
        /// <summary>
        /// PluginList 字段：插件列表
        /// </summary>
        public const string PluginList = "system:plugin:list";
        /// <summary>
        /// PluginUpdate 字段：插件更新
        /// </summary>
        public const string PluginUpdate = "system:plugin:update";
        /// <summary>
        /// IntegrationList 字段：集成列表
        /// </summary>
        public const string IntegrationList = "system:integration:list";
        /// <summary>
        /// IntegrationManage 字段：集成 Manage
        /// </summary>
        public const string IntegrationManage = "system:integration:manage";
    }

    /// <summary>
    /// CodeGen：类型定义（src/backend/LunarXanadu.Core/Common/Errors.cs）
    /// </summary>
    public static class CodeGen
    {
        /// <summary>
        /// List 字段：列表
        /// </summary>
        public const string List = "system:codegen:list";
        /// <summary>
        /// Generate 字段：生成
        /// </summary>
        public const string Generate = "system:codegen:generate";
    }

    /// <summary>
    /// Platform：类型定义（src/backend/LunarXanadu.Core/Common/Errors.cs）
    /// </summary>
    public static class Platform
    {
        /// <summary>
        /// Id 字段：编号
        /// </summary>
        public const string Id = "system:platform:id";
        /// <summary>
        /// RemoteHttp 字段：RemoteHttp
        /// </summary>
        public const string RemoteHttp = "system:platform:remote-http";
    }

    /// <summary>
    /// Notice：类型定义（src/backend/LunarXanadu.Core/Common/Errors.cs）
    /// </summary>
    public static class Notice
    {
        /// <summary>
        /// List 字段：列表
        /// </summary>
        public const string List = "system:notice:list";
        /// <summary>
        /// Create 字段：创建
        /// </summary>
        public const string Create = "system:notice:create";
        /// <summary>
        /// Update 字段：更新
        /// </summary>
        public const string Update = "system:notice:update";
        /// <summary>
        /// Delete 字段：删除
        /// </summary>
        public const string Delete = "system:notice:delete";
        /// <summary>
        /// Publish 字段：发布
        /// </summary>
        public const string Publish = "system:notice:publish";
    }

    /// <summary>
    /// Message：类型定义（src/backend/LunarXanadu.Core/Common/Errors.cs）
    /// </summary>
    public static class Message
    {
        /// <summary>
        /// List 字段：列表
        /// </summary>
        public const string List = "system:message:list";
        /// <summary>
        /// Send 字段：发送
        /// </summary>
        public const string Send = "system:message:send";
    }

    /// <summary>
    /// Online：类型定义（src/backend/LunarXanadu.Core/Common/Errors.cs）
    /// </summary>
    public static class Online
    {
        /// <summary>
        /// List 字段：列表
        /// </summary>
        public const string List = "monitor:online:list";
        /// <summary>
        /// ForceLogout 字段：Force 退出登录
        /// </summary>
        public const string ForceLogout = "monitor:online:force-logout";
    }

    /// <summary>
    /// Job：类型定义（src/backend/LunarXanadu.Core/Common/Errors.cs）
    /// </summary>
    public static class Job
    {
        /// <summary>
        /// List 字段：列表
        /// </summary>
        public const string List = "system:job:list";
        /// <summary>
        /// Create 字段：创建
        /// </summary>
        public const string Create = "system:job:create";
        /// <summary>
        /// Update 字段：更新
        /// </summary>
        public const string Update = "system:job:update";
        /// <summary>
        /// Delete 字段：删除
        /// </summary>
        public const string Delete = "system:job:delete";
        /// <summary>
        /// Run 字段：运行
        /// </summary>
        public const string Run = "system:job:run";
    }

    /// <summary>
    /// Sensitive：类型定义（src/backend/LunarXanadu.Core/Common/Errors.cs）
    /// </summary>
    public static class Sensitive
    {
        /// <summary>
        /// List 字段：列表
        /// </summary>
        public const string List = "system:sensitive:list";
        /// <summary>
        /// Create 字段：创建
        /// </summary>
        public const string Create = "system:sensitive:create";
        /// <summary>
        /// Update 字段：更新
        /// </summary>
        public const string Update = "system:sensitive:update";
        /// <summary>
        /// Delete 字段：删除
        /// </summary>
        public const string Delete = "system:sensitive:delete";
        /// <summary>
        /// Check 字段：检查
        /// </summary>
        public const string Check = "system:sensitive:check";
    }

    /// <summary>
    /// TaskQueue：类型定义（src/backend/LunarXanadu.Core/Common/Errors.cs）
    /// </summary>
    public static class TaskQueue
    {
        /// <summary>
        /// List 字段：列表
        /// </summary>
        public const string List = "monitor:task:list";
        /// <summary>
        /// Create 字段：创建
        /// </summary>
        public const string Create = "monitor:task:create";
        /// <summary>
        /// Cancel 字段：取消
        /// </summary>
        public const string Cancel = "monitor:task:cancel";
        /// <summary>
        /// Retry 字段：重试
        /// </summary>
        public const string Retry = "monitor:task:retry";
    }

    /// <summary>
    /// Server：类型定义（src/backend/LunarXanadu.Core/Common/Errors.cs）
    /// </summary>
    public static class Server
    {
        /// <summary>
        /// View 字段：视图
        /// </summary>
        public const string View = "monitor:server:view";
    }

    /// <summary>
    /// Tools：类型定义（src/backend/LunarXanadu.Core/Common/Errors.cs）
    /// </summary>
    public static class Tools
    {
        /// <summary>
        /// Use 字段：使用
        /// </summary>
        public const string Use = "tools:use";
    }
}
