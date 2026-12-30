// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Filters/TraceIdResultFilter.cs
// 主要职责：在 MVC 结果执行阶段为统一 API 响应补充链路追踪号与服务器时间戳，使响应体与请求日志、响应头使用同一 TraceId。
// ------------------------------------------------------------
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Api.Filters;

/// <summary>
/// 全局结果过滤器，在 Program 中通过 MVC 过滤器集合注册。
/// 位于控制器动作返回结果之后、响应体正式写出之前：仅当结果为 ObjectResult 且其 Value 实现 IApiResult 时，把 HttpContext.TraceIdentifier（由 TraceIdMiddleware 生成或透传）写入响应对象，并以当前 UTC Unix 毫秒时间戳覆盖 Timestamp；文件流、纯文本等其他结果类型保持原样，随后继续执行结果管道。本过滤器不改变状态码、不短路请求，也不捕获异常。
/// </summary>
public class TraceIdResultFilter : IAsyncResultFilter
{
    /// <summary>
    /// 为即将写出的 API 包装结果补充 TraceId 与时间戳，然后继续执行结果管道。
    /// 参数 context 提供当前 ResultExecutingContext，其中 Result 与 HttpContext 用于识别并修改响应对象；参数 next 用于调用后续结果过滤器并最终写出响应。仅原地修改匹配的 IApiResult 对象，不替换 Result，也不处理非 API 结果。
    /// </summary>
    public async Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
    {
        // 只处理标准 ObjectResult 包装的 IApiResult，文件下载或其它 IActionResult 不强行改写。
        if (context.Result is ObjectResult { Value: IApiResult result })
        {
            // 与 X-Trace-Id 响应头、日志作用域及异常响应共用同一个追踪标识，便于串联整条请求链路。
            result.TraceId = context.HttpContext.TraceIdentifier;
            // 统一以响应执行时刻的 Unix 毫秒时间戳覆盖，便于前端与服务端日志对齐时间。
            result.Timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        }

        // 继续执行结果管道，由后续环节完成响应序列化与写出。
        await next();
    }
}
