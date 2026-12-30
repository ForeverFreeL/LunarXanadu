// ------------------------------------------------------------
// 文件说明：外部插件包契约（Core 抽象层）。
// 主要职责：定义外部插件 DLL 必须实现的入口接口；PluginRuntimeService 负责加载插件包、
//           在独立可回收程序集上下文中实例化入口类型，并把业务动作与负载转交给插件执行。
// ------------------------------------------------------------
namespace LunarXanadu.Core.Abstractions;

/// <summary>
/// 外部插件包契约。
/// 插件包中的入口类必须实现本接口，并提供公共无参构造函数；运行时由 <c>PluginRuntimeService</c>
/// 通过独立的可回收 <c>AssemblyLoadContext</c> 加载后反射创建实例，再按动作名调用 <see cref="Execute"/>。
/// 插件应自行处理动作分发，且不应依赖宿主未公开的内部类型。
/// </summary>
public interface ILunarPlugin
{
    /// <summary>
    /// 执行插件暴露的一个业务动作。
    /// 插件根据 <paramref name="action"/> 选择内部处理分支，读取可选负载 <paramref name="payload"/> 并返回文本结果；
    /// 运行时会在后台线程调用本方法，返回的字符串会作为调用结果写回插件执行响应。
    /// </summary>
    /// <param name="action">插件自定义的动作标识，例如测试动作或具体业务命令。</param>
    /// <param name="payload">调用方传入的可选负载文本，通常为 JSON 字符串，也可能为 null。</param>
    /// <returns>插件执行结果文本；由调用方按插件约定解析或直接展示。</returns>
    string Execute(string action, string? payload);
}
