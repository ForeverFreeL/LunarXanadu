// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Abstractions/AutoServiceAttribute.cs
// 主要职责：定义约定式依赖注入的标注与生命周期枚举，供应用层服务或基础设施类型声明
//           非默认（单例/瞬时）生命周期，配合程序集扫描自动完成 DI 注册，避免逐行手工 AddScoped/AddSingleton。
// ------------------------------------------------------------
namespace LunarXanadu.Core.Abstractions;

/// <summary>
/// 自动注册生命周期枚举：未标注的服务默认按 Scoped 注册（与请求级 SqlSugar 客户端和当前用户上下文一致），
/// 需要跨请求共享状态的缓存/目录/监控类服务通过标注 Singleton 覆盖，短生命周期编排器可标注 Transient。
/// </summary>
public enum AutoServiceLifetime
{
    /// <summary>作用域生命周期：每个请求创建一个实例，应用层业务服务默认使用该生命周期。</summary>
    Scoped = 0,
    /// <summary>单例生命周期：整个进程共享一个实例，用于无状态工具、运行时目录、队列及缓存注册表。</summary>
    Singleton = 1,
    /// <summary>瞬时生命周期：每次解析创建新实例，仅用于无状态且需要独立实例的轻量服务。</summary>
    Transient = 2
}

/// <summary>
/// 自动服务注册标注：程序启动扫描 LunarXanadu.Application.Services 命名空间下的约定服务类时，
/// 读取该标注决定注册生命周期；未标注时默认 Scoped。添加新服务只需按命名约定命名并放入 Services 命名空间，
/// 特殊生命周期在类上添加本标注即可，无需修改 Program.cs 的注册清单。
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class AutoServiceAttribute : Attribute
{
    /// <summary>
    /// 创建自动服务注册标注并指定服务生命周期，默认 Scoped。
    /// </summary>
    /// <param name="lifetime">服务生命周期，默认 Scoped。</param>
    public AutoServiceAttribute(AutoServiceLifetime lifetime = AutoServiceLifetime.Scoped)
    {
        Lifetime = lifetime;
    }

    /// <summary>
    /// 标注声明的服务生命周期，供约定扫描器映射为 Microsoft.Extensions.DependencyInjection.ServiceLifetime。
    /// </summary>
    public AutoServiceLifetime Lifetime { get; }
}
