namespace LunarXanadu.Core.Abstractions;

/// <summary>外部插件包契约：插件 DLL 中的类实现本接口并提供无参构造函数。</summary>
public interface ILunarPlugin
{
    string Execute(string action, string? payload);
}
