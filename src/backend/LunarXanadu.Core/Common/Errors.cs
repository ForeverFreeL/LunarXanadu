namespace LunarXanadu.Core.Common;

public class BusinessException : Exception
{
    public int Code { get; }

    public BusinessException(string message, int code = 400) : base(message)
    {
        Code = code;
    }
}

public class JwtSettings
{
    public string Issuer { get; set; } = "LunarXanadu";
    public string Audience { get; set; } = "LunarXanadu.Client";
    public string SecretKey { get; set; } = string.Empty;
    public int AccessTokenMinutes { get; set; } = 120;
    public int RefreshTokenDays { get; set; } = 7;
}

public static class RoleCodes
{
    public const string SuperAdmin = "super_admin";
}

public static class PermissionCodes
{
    public const string DashboardView = "dashboard:view";

    public static class User
    {
        public const string List = "system:user:list";
        public const string Create = "system:user:create";
        public const string Update = "system:user:update";
        public const string Delete = "system:user:delete";
        public const string ResetPassword = "system:user:reset-password";
        public const string AssignRole = "system:user:assign-role";
        public const string Export = "system:user:export";
        public const string Import = "system:user:import";
    }

    public static class Role
    {
        public const string List = "system:role:list";
        public const string Create = "system:role:create";
        public const string Update = "system:role:update";
        public const string Delete = "system:role:delete";
        public const string AssignMenu = "system:role:assign-menu";
    }

    public static class Menu
    {
        public const string List = "system:menu:list";
        public const string Create = "system:menu:create";
        public const string Update = "system:menu:update";
        public const string Delete = "system:menu:delete";
    }

    public static class Org
    {
        public const string List = "system:org:list";
        public const string Create = "system:org:create";
        public const string Update = "system:org:update";
        public const string Delete = "system:org:delete";
    }

    public static class Position
    {
        public const string List = "system:position:list";
        public const string Create = "system:position:create";
        public const string Update = "system:position:update";
        public const string Delete = "system:position:delete";
    }

    public static class Dict
    {
        public const string List = "system:dict:list";
        public const string Create = "system:dict:create";
        public const string Update = "system:dict:update";
        public const string Delete = "system:dict:delete";
    }

    public static class Config
    {
        public const string List = "system:config:list";
        public const string Create = "system:config:create";
        public const string Update = "system:config:update";
        public const string Delete = "system:config:delete";
    }

    public static class File
    {
        public const string List = "system:file:list";
        public const string Upload = "system:file:upload";
        public const string Delete = "system:file:delete";
    }

    public static class Log
    {
        public const string Login = "system:log:login";
        public const string Operation = "system:log:operation";
        public const string Clear = "system:log:clear";
        public const string Archive = "system:log:archive";
    }

    public static class Email
    {
        public const string List = "system:email:list";
        public const string Send = "system:email:send";
    }

    public static class DomainEvent
    {
        public const string List = "monitor:event:list";
    }

    public static class EmailTemplate
    {
        public const string List = "system:email-template:list";
        public const string Create = "system:email-template:create";
        public const string Update = "system:email-template:update";
        public const string Delete = "system:email-template:delete";
    }

    public static class IpLocation
    {
        public const string List = "system:ip-location:list";
        public const string Create = "system:ip-location:create";
        public const string Update = "system:ip-location:update";
        public const string Delete = "system:ip-location:delete";
    }

    public static class Backup
    {
        public const string List = "monitor:backup:list";
        public const string Create = "monitor:backup:create";
        public const string Restore = "monitor:backup:restore";
        public const string Delete = "monitor:backup:delete";
    }

    public static class Sms
    {
        public const string List = "system:sms:list";
        public const string Send = "system:sms:send";
    }

    public static class Robot
    {
        public const string List = "system:robot:list";
        public const string Send = "system:robot:send";
    }

    public static class Approval
    {
        public const string FlowList = "approval:flow:list";
        public const string FlowCreate = "approval:flow:create";
        public const string FlowUpdate = "approval:flow:update";
        public const string FlowDelete = "approval:flow:delete";
        public const string InstanceCreate = "approval:instance:create";
        public const string InstanceList = "approval:instance:list";
        public const string Approve = "approval:approve";
    }

    public static class Form
    {
        public const string List = "system:form:list";
        public const string Create = "system:form:create";
        public const string Update = "system:form:update";
        public const string Delete = "system:form:delete";
        public const string Submit = "system:form:submit";
        public const string Data = "system:form:data";
    }

    public static class DbView
    {
        public const string List = "system:dbview:list";
        public const string Manage = "system:dbview:manage";
        public const string Execute = "system:dbview:execute";
    }

    public static class ApiKey
    {
        public const string List = "system:apikey:list";
        public const string Manage = "system:apikey:manage";
    }

    public static class Payment
    {
        public const string List = "pay:order:list";
        public const string Manage = "pay:order:manage";
    }

    public static class PrintTemplate
    {
        public const string List = "system:print:list";
        public const string Create = "system:print:create";
        public const string Update = "system:print:update";
        public const string Delete = "system:print:delete";
        public const string Render = "system:print:render";
    }

    public static class Screen
    {
        public const string View = "screen:view";
    }

    public static class Extension
    {
        public const string TenantList = "system:tenant:list";
        public const string TenantManage = "system:tenant:manage";
        public const string PluginList = "system:plugin:list";
        public const string PluginUpdate = "system:plugin:update";
        public const string IntegrationList = "system:integration:list";
        public const string IntegrationManage = "system:integration:manage";
    }

    public static class CodeGen
    {
        public const string List = "system:codegen:list";
        public const string Generate = "system:codegen:generate";
    }

    public static class Platform
    {
        public const string Id = "system:platform:id";
        public const string RemoteHttp = "system:platform:remote-http";
    }

    public static class Notice
    {
        public const string List = "system:notice:list";
        public const string Create = "system:notice:create";
        public const string Update = "system:notice:update";
        public const string Delete = "system:notice:delete";
        public const string Publish = "system:notice:publish";
    }

    public static class Message
    {
        public const string List = "system:message:list";
        public const string Send = "system:message:send";
    }

    public static class Online
    {
        public const string List = "monitor:online:list";
        public const string ForceLogout = "monitor:online:force-logout";
    }

    public static class Job
    {
        public const string List = "system:job:list";
        public const string Create = "system:job:create";
        public const string Update = "system:job:update";
        public const string Delete = "system:job:delete";
        public const string Run = "system:job:run";
    }

    public static class Sensitive
    {
        public const string List = "system:sensitive:list";
        public const string Create = "system:sensitive:create";
        public const string Update = "system:sensitive:update";
        public const string Delete = "system:sensitive:delete";
        public const string Check = "system:sensitive:check";
    }

    public static class TaskQueue
    {
        public const string List = "monitor:task:list";
        public const string Create = "monitor:task:create";
        public const string Cancel = "monitor:task:cancel";
        public const string Retry = "monitor:task:retry";
    }

    public static class Server
    {
        public const string View = "monitor:server:view";
    }

    public static class Tools
    {
        public const string Use = "tools:use";
    }
}
