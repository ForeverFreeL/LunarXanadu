using LunarXanadu.Core.Common;

namespace LunarXanadu.Application.Services;

/// <summary>动态 API 示例服务：通过反射自动暴露标记方法，不引入第三方动态 API 框架。</summary>
[DynamicApi("demo")]
public class DemoDynamicApiService
{
    [DynamicApiMethod]
    public object Info() => new { name = "LunarXanadu Dynamic API", version = "3.7.0", time = DateTime.Now };

    [DynamicApiMethod]
    public object Echo(string? text) => new { echo = text ?? string.Empty };
}
