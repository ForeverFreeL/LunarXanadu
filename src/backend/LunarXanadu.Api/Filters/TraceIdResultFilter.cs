// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Filters/TraceIdResultFilter.cs（Web API 控制器、中间件、过滤器与后台服务）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Api.Filters;

/// <summary>
/// TraceIdResultFilter：类型定义（src/backend/LunarXanadu.Api/Filters/TraceIdResultFilter.cs）
/// </summary>
public class TraceIdResultFilter : IAsyncResultFilter
{
    /// <summary>
    /// 事件结果 Execution（TraceIdResultFilter.OnResultExecutionAsync）
    /// </summary>
    public async Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
    {
        if (context.Result is ObjectResult { Value: IApiResult result })
        {
            result.TraceId = context.HttpContext.TraceIdentifier;
            result.Timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        }

        await next();
    }
}
