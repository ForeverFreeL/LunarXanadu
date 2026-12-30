// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/DynamicApiServices.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using LunarXanadu.Core.Common;

namespace LunarXanadu.Application.Services;

/// <summary>动态 API 示例服务：通过反射自动暴露标记方法，不引入第三方动态 API 框架。</summary>
[DynamicApi("demo")]
public class DemoDynamicApiService
{
    /// <summary>
    /// 信息（DemoDynamicApiService.Info）
    /// </summary>
    [DynamicApiMethod]
    public object Info() => new { name = "LunarXanadu Dynamic API", version = "3.7.0", time = DateTime.Now };

    /// <summary>
    /// 回显（DemoDynamicApiService.Echo）
    /// </summary>
    [DynamicApiMethod]
    public object Echo(string? text) => new { echo = text ?? string.Empty };
}
