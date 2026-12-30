using LunarXanadu.Core.Abstractions;

namespace LunarXanadu.SamplePlugin;

public class HelloPlugin : ILunarPlugin
{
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
