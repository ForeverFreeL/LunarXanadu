// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.SamplePlugin/HelloPlugin.cs（外部插件包示例工程）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using LunarXanadu.Core.Abstractions;

namespace LunarXanadu.SamplePlugin;

/// <summary>
/// HelloPlugin：类型定义（src/backend/LunarXanadu.SamplePlugin/HelloPlugin.cs）
/// </summary>
public class HelloPlugin : ILunarPlugin
{
    /// <summary>
    /// 执行（HelloPlugin.Execute）
    /// </summary>
    public string Execute(string action, string? payload)
    {
        return action?.Trim().ToLowerInvariant() switch
        {
            "echo" => $"sample-plugin echo: {payload}",
            "info" => "LunarXanadu Sample Plugin 1.0.0 (real external assembly loaded via AssemblyLoadContext)",
            _ => throw new InvalidOperationException($"unknown action: {action}")
        };
    }
}
