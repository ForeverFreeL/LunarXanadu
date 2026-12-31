// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Dtos/RuntimeConfigDtos.cs
// 主要职责：运行配置中心前后端交互 DTO：配置节、字段元数据、表单值（敏感字段脱敏）以及保存请求。
// ------------------------------------------------------------
namespace LunarXanadu.Core.Dtos;

/// <summary>运行配置字段元数据与当前值：敏感字段不返回真实值，只返回是否已配置。</summary>
public class RuntimeConfigFieldDto
{
    public string Key { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    /// <summary>字段控件类型：string、textarea、int、bool、select、secret。</summary>
    public string Type { get; set; } = "string";
    public string Value { get; set; } = string.Empty;
    public bool Configured { get; set; }
    public string? Placeholder { get; set; }
    public string? Help { get; set; }
    public List<string>? Options { get; set; }
    public bool RestartRequired { get; set; }
}

/// <summary>运行配置节：包含标题、说明与字段列表，前端动态渲染表单。</summary>
public class RuntimeConfigSectionDto
{
    public string Key { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public List<RuntimeConfigFieldDto> Fields { get; set; } = [];
}

/// <summary>保存运行配置节请求：values 仅提交需要更新的字段，敏感字段留空表示保持原值不变。</summary>
public class SaveRuntimeConfigRequest
{
    public Dictionary<string, string?> Values { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
