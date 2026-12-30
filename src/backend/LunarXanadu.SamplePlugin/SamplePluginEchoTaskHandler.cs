// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.SamplePlugin/SamplePluginEchoTaskHandler.cs
// 主要职责：示例插件任务处理器，实现 ITaskHandler 与 ITaskHandlerSchemaProvider，验证宿主加载插件时
//           自动扫描并登记 plugin-{插件编码}-echo 任务处理器，供定时任务与后台任务配置使用。
// ------------------------------------------------------------
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.SamplePlugin;

/// <summary>
/// 示例插件任务处理器：接收文本参数并返回带插件标识的回显文本，同时声明参数字段供管理端动态渲染；
/// 宿主 PluginRuntimeService 在加载插件程序集时通过反射自动登记为 plugin-{插件编码}-echo。
/// </summary>
public class SamplePluginEchoTaskHandler : ITaskHandler, ITaskHandlerSchemaProvider
{
    /// <summary>参数字段定义：仅一个 message 字符串字段，供动态表单渲染。</summary>
    private static readonly IReadOnlyList<TaskHandlerFieldDto> SchemaFields = new List<TaskHandlerFieldDto>
    {
        new() { Key = "message", Label = "回显文本", Type = "string", Placeholder = "hello" }
    };

    /// <summary>插件任务名称：echo，宿主登记时会拼接 plugin-{插件编码}- 前缀。</summary>
    public string Name => "echo";
    /// <summary>任务说明：展示在任务处理器下拉列表与任务列表的任务类型列。</summary>
    public string Description => "示例插件任务：回显传入参数";
    /// <summary>处理器分类：扩展。</summary>
    public string Category => "扩展";
    /// <summary>风险等级：中，插件由管理员安装且不直接访问宿主敏感能力。</summary>
    public string RiskLevel => "medium";
    /// <summary>参数示例 JSON。</summary>
    public string PayloadExample => "{\"message\":\"hello\"}";
    /// <summary>动态表单字段定义。</summary>
    public IReadOnlyList<TaskHandlerFieldDto> Fields => SchemaFields;

    /// <summary>
    /// 执行示例任务：读取 JSON 参数中的 message 字段（兼容直接传入普通文本），返回
    /// “sample plugin task echo: {参数文本}”；参数为空时返回空文本回显，便于冒烟验证插件任务链路。
    /// </summary>
    public Task<string?> ExecuteAsync(string? payload, CancellationToken cancellationToken = default)
    {
        var message = payload?.Trim() ?? string.Empty;
        if (!string.IsNullOrEmpty(message) && message.StartsWith('{'))
        {
            try
            {
                using var document = System.Text.Json.JsonDocument.Parse(message);
                if (document.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object &&
                    document.RootElement.TryGetProperty("message", out var element) &&
                    element.ValueKind == System.Text.Json.JsonValueKind.String)
                {
                    message = element.GetString() ?? string.Empty;
                }
            }
            catch (System.Text.Json.JsonException)
            {
                // 非法 JSON 时按原始文本回显，保持示例处理器的宽松兼容行为。
            }
        }

        return Task.FromResult<string?>($"sample plugin task echo: {message}");
    }
}
