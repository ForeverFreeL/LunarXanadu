// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Modules/Tools/DynamicApiServices.cs（动态 API 示例服务）
// 主要职责：定义演示用动态 API 服务 DemoDynamicApiService，通过 [DynamicApi("demo")] 与 [DynamicApiMethod]
//           标注服务名与可暴露方法，由 DynamicApiController 反射扫描后经 DI 解析并动态调用。
// ------------------------------------------------------------
using LunarXanadu.Core.Common;

namespace LunarXanadu.Application.Services.Modules.Tools;

/// <summary>
/// 动态 API 示例服务：类上标注 [DynamicApi("demo")] 以对外暴露服务名 "demo"，
/// 其中的 [DynamicApiMethod] 公共实例方法会被 API 层反射发现并允许按“服务名/方法名”动态调用，
/// 不依赖第三方动态 API 框架；该类在 DI 中注册为 Scoped，供动态调用时解析执行。
/// </summary>
[DynamicApi("demo")]
public class DemoDynamicApiService
{
    /// <summary>
    /// 返回动态 API 演示服务的运行时信息（名称、版本号与服务器当前时间），
    /// 无需入参，常用于验证动态 API 目录发现与反射调用链路是否连通。
    /// </summary>
    [DynamicApiMethod]
    public object Info() => new { name = "LunarXanadu Dynamic API", version = "3.7.0", time = DateTime.Now };

    /// <summary>
    /// 回显调用方传入的文本：text 为 null 时回退为空字符串，返回 { echo: 文本 } 匿名对象，
    /// 用于验证动态 API 的参数绑定与返回值序列化。
    /// </summary>
    [DynamicApiMethod]
    public object Echo(string? text) => new { echo = text ?? string.Empty };
}
