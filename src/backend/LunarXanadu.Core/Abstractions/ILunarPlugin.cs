// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Abstractions/ILunarPlugin.cs（核心领域模型、DTO、通用配置与抽象接口）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
namespace LunarXanadu.Core.Abstractions;

/// <summary>外部插件包契约：插件 DLL 中的类实现本接口并提供无参构造函数。</summary>
public interface ILunarPlugin
{
    /// <summary>
    /// 执行（ILunarPlugin.Execute）
    /// </summary>
    string Execute(string action, string? payload);
}
