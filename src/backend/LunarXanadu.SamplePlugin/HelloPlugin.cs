// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.SamplePlugin/HelloPlugin.cs
// 主要职责：外部插件包示例工程，实现 ILunarPlugin 接口并按动作名分发 echo 与 info 两个示例动作，
//           用于验证宿主通过 AssemblyLoadContext 动态加载外部插件程序集及插件动作调用链是否正常。
// ------------------------------------------------------------
using LunarXanadu.Core.Abstractions;

namespace LunarXanadu.SamplePlugin;

/// <summary>
/// 示例插件：实现 ILunarPlugin 接口，按 action 名称分发 echo（回显 payload）与 info（返回插件版本及加载方式说明）两个动作。
/// 该类会被打包为独立程序集并由宿主使用 AssemblyLoadContext 动态加载，用作外部插件包开发的最小实现参考。
/// </summary>
public class HelloPlugin : ILunarPlugin
{
    /// <summary>
    /// 执行插件动作。action 先去除首尾空白并转为小写后匹配：echo 返回带 payload 的示例回显文本，
    /// info 返回插件版本与 AssemblyLoadContext 加载方式描述；未知动作或 null 动作抛出 InvalidOperationException。
    /// payload 可为 null，仅 echo 动作会将其拼接到返回字符串中。
    /// </summary>
    public string Execute(string action, string? payload)
    {
        // 动作名统一 Trim 并转小写，调用方无需关心大小写与首尾空白差异。
        return action?.Trim().ToLowerInvariant() switch
        {
            "echo" => $"sample-plugin echo: {payload}",
            "info" => "LunarXanadu Sample Plugin 1.0.0 (real external assembly loaded via AssemblyLoadContext)",
            // 未知动作显式抛出异常，宿主据此向调用方返回插件执行失败，而不是静默忽略。
            _ => throw new InvalidOperationException($"unknown action: {action}")
        };
    }
}
