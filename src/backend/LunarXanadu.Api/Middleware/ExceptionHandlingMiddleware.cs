// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Middleware/ExceptionHandlingMiddleware.cs
// 主要职责：作为全局异常边界捕获下游管道异常，按业务异常、未认证异常和未处理异常分类记录日志，并输出携带 TraceId、安全响应头的统一 JSON 错误响应。
// ------------------------------------------------------------
using System.Text.Json;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Api.Middleware;

/// <summary>
/// 全局异常处理中间件，在 Program 的请求管道中紧随 TraceIdMiddleware 之后、SecurityHeadersMiddleware 之前注册。
/// 通过 try/catch 包裹下游全部中间件、控制器动作与过滤器：响应尚未开始时，业务异常按其业务码映射为 4xx/5xx 并记录 Warning，UnauthorizedAccessException 映射为 401，其余异常记录 Error 完整堆栈并返回通用 500 文案；随后清空并重建响应状态、内容类型与安全头，写出带 TraceId 与毫秒时间戳的 ApiResult JSON。若响应已经写出则直接重新抛出，绝不在半截响应上追加错误 JSON。
/// </summary>
public class ExceptionHandlingMiddleware
{
    /// <summary>
    /// 错误响应 JSON 序列化配置，采用 ASP.NET Core Web 默认规则（camelCase 命名、宽松转义），与控制器统一响应格式保持一致。
    /// </summary>
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    /// <summary>
    /// 请求管道中的下一个中间件委托，异常捕获范围覆盖该委托及其后续所有处理逻辑。
    /// </summary>
    private readonly RequestDelegate _next;
    /// <summary>
    /// 当前中间件的结构化日志记录器，用于按异常类型输出不同级别的日志并附带 TraceId、请求路径与方法。
    /// </summary>
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;

    /// <summary>
    /// 初始化全局异常处理中间件，保存后续管道委托与日志记录器。
    /// next 与 logger 均由依赖注入提供；构造阶段不执行任何异常处理逻辑。
    /// </summary>
    public ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    /// <summary>
    /// 执行下游请求并在捕获异常时生成统一错误响应。
    /// 正常执行时直接透传 _next 的结果且不修改响应；捕获异常后若 Response.HasStarted 为 true 则原样重新抛出；否则按异常类型确定状态码、提示文案和日志级别，清空响应后设置状态码、JSON 内容类型并重新应用安全响应头，再把当前 TraceId 与 UTC 毫秒时间戳写入 ApiResult 后序列化输出。处理完成后不再抛出原异常；若写出错误响应本身失败，则该异常继续向外传播。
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
                // 响应头和响应体已经部分写出，无法再改写为错误 JSON，只能重新抛出交由服务器终止连接。
                throw;
            }

            var statusCode = 500;
            var message = "服务器内部错误";

            if (ex is BusinessException businessException)
            {
                // 业务异常属于预期内的流程失败，使用 Warning 记录；业务码位于 400 至 599 时直接采用，否则归一为 400。
                statusCode = businessException.Code is >= 400 and <= 599 ? businessException.Code : 400;
                message = businessException.Message;
                _logger.LogWarning(ex, "业务异常 TraceId={TraceId} Path={Path} Message={Message}",
                    context.TraceIdentifier, context.Request.Path, businessException.Message);
            }
            else if (ex is UnauthorizedAccessException)
            {
                // 未认证异常统一映射为 401，并使用固定文案避免暴露令牌校验细节。
                statusCode = StatusCodes.Status401Unauthorized;
                message = "未登录或登录已过期";
                _logger.LogWarning(ex, "未认证访问 TraceId={TraceId} Path={Path}",
                    context.TraceIdentifier, context.Request.Path);
            }
            else
            {
                // 未预期异常保留完整堆栈记录 Error 日志用于排障，但对客户端只返回通用 500 文案，避免泄露内部实现。
                _logger.LogError(ex, "未处理异常 TraceId={TraceId} Path={Path} Method={Method}",
                    context.TraceIdentifier, context.Request.Path, context.Request.Method);
            }

            // 清除下游可能已经写入的状态码、响应头和部分响应体，保证错误响应干净且格式统一。
            context.Response.Clear();
            context.Response.StatusCode = statusCode;
            context.Response.ContentType = "application/json; charset=utf-8";
            // Response.Clear 会清掉安全头，这里显式补回，确保异常响应与正常响应具备相同的安全基线。
            SecurityHeadersMiddleware.ApplyHeaders(context.Response);

            var result = ApiResult<object?>.Fail(statusCode, message);
            // 错误响应体同样携带 TraceId 与时间戳，便于客户端报障时与服务端日志、操作日志关联。
            result.TraceId = context.TraceIdentifier;
            result.Timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            await context.Response.WriteAsJsonAsync(result, JsonOptions);
        }
    }
}
