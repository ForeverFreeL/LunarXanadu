using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using MyAdmin.Core.Common;

namespace MyAdmin.Api.Filters;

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
