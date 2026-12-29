using System.Text.Json;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Api.Middleware;

public class ExceptionHandlingMiddleware
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;

    public ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            if (context.Response.HasStarted)
            {
                throw;
            }

            var statusCode = 500;
            var message = "服务器内部错误";

            if (ex is BusinessException businessException)
            {
                statusCode = businessException.Code is >= 400 and <= 599 ? businessException.Code : 400;
                message = businessException.Message;
                _logger.LogWarning(ex, "业务异常 TraceId={TraceId} Path={Path} Message={Message}",
                    context.TraceIdentifier, context.Request.Path, businessException.Message);
            }
            else if (ex is UnauthorizedAccessException)
            {
                statusCode = StatusCodes.Status401Unauthorized;
                message = "未登录或登录已过期";
                _logger.LogWarning(ex, "未认证访问 TraceId={TraceId} Path={Path}",
                    context.TraceIdentifier, context.Request.Path);
            }
            else
            {
                _logger.LogError(ex, "未处理异常 TraceId={TraceId} Path={Path} Method={Method}",
                    context.TraceIdentifier, context.Request.Path, context.Request.Method);
            }

            context.Response.Clear();
            context.Response.StatusCode = statusCode;
            context.Response.ContentType = "application/json; charset=utf-8";
            SecurityHeadersMiddleware.ApplyHeaders(context.Response);

            var result = ApiResult<object?>.Fail(statusCode, message);
            result.TraceId = context.TraceIdentifier;
            result.Timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            await context.Response.WriteAsJsonAsync(result, JsonOptions);
        }
    }
}
