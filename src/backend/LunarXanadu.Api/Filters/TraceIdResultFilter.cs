using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Api.Filters;

public class TraceIdResultFilter : IAsyncResultFilter
{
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
