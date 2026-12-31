// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/DependencyInjection/ServiceCollectionExtensions.cs
// 主要职责：集中维护约定式依赖注入注册扩展，使用开源库 Scrutor 扫描应用层程序集，
//           按命名约定与 [AutoService] 标注自动注册业务服务、任务处理器与事件处理器，减少 Program.cs 中逐行注入。
// 设计参考：GitHub khellang/Scrutor README 与示例（MIT，约 4.3k stars），采用其 FromAssemblyOf +
//           AddClasses + AsSelfWithInterfaces + WithLifetime 约定注册模式；特殊工厂注册仍保留显式声明。
// ------------------------------------------------------------
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Scrutor;
using LunarXanadu.Application.Services.Framework.Auth;
using LunarXanadu.Core.Abstractions;

namespace LunarXanadu.Api.DependencyInjection;

/// <summary>
/// 应用层服务注册扩展：组合根只保留基础设施、配置对象与框架特性的显式注册，
/// 应用层业务服务通过命名约定自动扫描，新增服务不再需要修改 Program.cs。
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// 约定自动注册的服务类名后缀：Service 业务服务、Handler 事件/任务处理器、Resolver 解析器、
    /// Registry 注册表、Publisher 事件发布器、Catalog 目录类；只有位于应用层 Services 命名空间下的类才会被扫描。
    /// </summary>
    private static readonly string[] ConventionalServiceSuffixes = ["Service", "Handler", "Resolver", "Registry", "Publisher", "Catalog"];

    /// <summary>
    /// 批量注册配置对象为单例：保持与逐个 AddSingleton(settings) 相同的按运行时类型注册语义，
    /// 避免 Program.cs 中为每个配置项重复编写 AddSingleton 调用。
    /// </summary>
    /// <param name="services">依赖注入服务集合。</param>
    /// <param name="settings">已绑定并完成校验的配置对象实例列表。</param>
    /// <returns>原服务集合，支持链式调用。</returns>
    public static IServiceCollection AddLunarXanaduSettings(this IServiceCollection services, params object[] settings)
    {
        foreach (var setting in settings)
        {
            if (setting is null)
            {
                continue;
            }

            services.AddSingleton(setting.GetType(), setting);
        }

        return services;
    }

    /// <summary>
    /// 按约定扫描并注册应用层服务：扫描 LunarXanadu.Application 程序集中位于 Services 命名空间、
    /// 类名以 Service/Handler/Resolver/Registry/Publisher/Catalog 约定后缀结尾的公共非抽象类，同时注册为自身类型和其实现的全部接口，生命周期默认 Scoped，
    /// 标注 [AutoService(AutoServiceLifetime.Singleton/Transient)] 的类按标注生命周期覆盖。
    /// 例如 ITaskHandler 实现类会按 IEnumerable&lt;ITaskHandler&gt; 被任务注册表发现，
    /// IEventHandler&lt;T&gt; 实现类会按对应事件接口被内存事件总线发现。
    /// 说明：文件存储提供者实现因根据运行配置动态切换双实现，仍保留显式 Scoped 映射。
    /// </summary>
    /// <param name="services">依赖注入服务集合。</param>
    /// <returns>原服务集合，支持链式调用。</returns>
    public static IServiceCollection AddLunarXanaduApplicationServices(this IServiceCollection services)
    {
        services.Scan(scan => scan
            .FromAssemblyOf<AuthService>()
            .AddClasses(classes => classes.Where(IsConventionalApplicationService))
            .AsSelfWithInterfaces()
            .WithLifetime(ResolveAutoServiceLifetime));

        // 文件存储提供者根据 FileStorage:Provider 在 Local/MinIO 间动态切换，双实现由统一代理注入，保留显式映射。
        services.AddScoped<IFileStorageProvider, DynamicFileStorageProvider>();
        return services;
    }

    /// <summary>
    /// 判断类型是否符合应用层约定服务扫描条件：位于 LunarXanadu.Application.Services 命名空间（含子命名空间）、
    /// 公共非抽象非泛型定义类，且类名以 Service/Handler/Resolver/Registry/Publisher/Catalog 结尾。
    /// </summary>
    private static bool IsConventionalApplicationService(Type type)
    {
        if (!type.IsClass || type.IsAbstract || type.IsGenericTypeDefinition)
        {
            return false;
        }

        if (type.Namespace is null
            || !type.Namespace.StartsWith("LunarXanadu.Application.Services", StringComparison.Ordinal))
        {
            return false;
        }

        return ConventionalServiceSuffixes.Any(suffix => type.Name.EndsWith(suffix, StringComparison.Ordinal));
    }

    /// <summary>
    /// 解析自动注册服务的生命周期：类上存在 [AutoService] 时按标注映射为 Singleton/Transient/Scoped，
    /// 未标注时默认 Scoped，与请求级数据库客户端及当前用户上下文生命周期一致。
    /// </summary>
    private static ServiceLifetime ResolveAutoServiceLifetime(Type type)
    {
        var attribute = type.GetCustomAttribute<AutoServiceAttribute>();
        return attribute?.Lifetime switch
        {
            AutoServiceLifetime.Singleton => ServiceLifetime.Singleton,
            AutoServiceLifetime.Transient => ServiceLifetime.Transient,
            _ => ServiceLifetime.Scoped
        };
    }
}
