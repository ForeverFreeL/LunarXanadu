// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Middleware/ExceptionHandlingMiddleware.cs（Web API 控制器、中间件、过滤器与后台服务）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.Text.Json;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Api.Middleware;

/// <summary>
/// ExceptionHandlingMiddleware：应用服务/处理器（src/backend/LunarXanadu.Api/Middleware/ExceptionHandlingMiddleware.cs）
/// </summary>
public class ExceptionHandlingMiddleware
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;

    /// <summary>
    /// 构造函数：初始化 ExceptionHandlingMiddleware 实例及其依赖
    /// </summary>
    public ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    /// <summary>
    /// 调用（ExceptionHandlingMiddleware.InvokeAsync）
    /// </summary>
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
