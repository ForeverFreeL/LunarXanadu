// ------------------------------------------------------------
// 文件说明：动态 API 发现与调用特性（Core 通用层）。
// 主要职责：声明哪些应用服务类可作为动态 API 被发现、哪些公共实例方法允许被反射调用；
//           DynamicApiController 在应用层程序集中扫描这些特性，生成服务目录并按服务名/方法名分派调用。
// ------------------------------------------------------------
using System;

namespace LunarXanadu.Core.Common;

/// <summary>
/// 标记一个服务类可被动态 API 机制发现。
/// 动态 API 控制器会扫描应用层程序集中带本特性的非抽象类，读取 <see cref="Name"/> 作为对外服务名，
/// 并收集其中标注 <see cref="DynamicApiMethodAttribute"/> 的公共实例方法形成目录；
/// 调用时按服务名解析依赖注入容器中的服务实例并反射执行目标方法。被标记类需已在依赖注入中注册。
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public class DynamicApiAttribute : Attribute
{
    /// <summary>
    /// 动态 API 对外服务名，用作目录展示名称与调用路径中的 service 段；调用匹配时忽略大小写，同一扫描范围内应保持唯一。
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// 创建动态 API 服务标记并指定对外服务名。
    /// </summary>
    /// <param name="name">供动态 API 目录展示与路由调用的服务标识名。</param>
    public DynamicApiAttribute(string name) => Name = name;
}

/// <summary>
/// 标记动态 API 服务类中允许被反射调用的公共实例方法。
/// 只有位于带 <see cref="DynamicApiAttribute"/> 的类上且标注本特性的方法才会出现在目录 actions 中，
/// 并可通过调用接口按方法名（忽略大小写）执行；方法的参数应按名称从请求体 JSON 对象绑定，返回值需可 JSON 序列化。
/// 该方法不参与普通 MVC 路由，调用权限沿用动态 API 控制器的登录校验。
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public class DynamicApiMethodAttribute : Attribute
{
    /// <summary>
    /// 调用该方法需要的权限码（例如 dashboard:view），为空表示仅要求登录；控制器按当前用户权限动态检查并过滤目录。
    /// </summary>
    public string? PermissionCode { get; }

    /// <summary>
    /// 初始化动态 API 方法特性，可传入调用所需的权限码；超级管理员自动具备所有权限。
    /// </summary>
    /// <param name="permissionCode">权限码，可为空</param>
    public DynamicApiMethodAttribute(string? permissionCode = null)
    {
        PermissionCode = permissionCode;
    }
}
