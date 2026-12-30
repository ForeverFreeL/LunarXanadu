// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Filters/OperationLogAttribute.cs
// 主要职责：以 MVC 动作过滤器形式记录标注接口的操作审计日志，采集操作人、模块动作、请求路径、耗时、结果状态、IP、TraceId 与异常摘要。
// ------------------------------------------------------------
using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using LunarXanadu.Api.Common;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Api.Filters;

/// <summary>
/// 写操作审计特性，仅可标注在控制器动作方法上。
/// 作为异步动作过滤器包裹目标动作的执行：进入时启动计时，动作完成后或抛出异常时在 finally 中通过 LogService 写入 SysOperationLog；动作异常会被原样重新抛出，交由全局异常处理中间件生成统一响应，而日志写入自身失败只记录警告，不影响业务结果。
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public class OperationLogAttribute : Attribute, IAsyncActionFilter
{
    /// <summary>
    /// 审计日志中的业务模块名称，例如“用户管理”“开放平台”，由调用方在标注特性时传入，用于日志检索与分类统计。
    /// </summary>
    public string Module { get; }
    /// <summary>
    /// 审计日志中的具体业务动作名称，例如“新增用户”“重置 API Key 密钥”，与 Module 一起描述本次写操作语义。
    /// </summary>
    public string Action { get; }

    /// <summary>
    /// 初始化操作日志特性，保存用于落库分类的模块名与动作名。
    /// 两个参数均直接赋值给 Module 和 Action，构造阶段不做格式校验，调用方应传入稳定、可检索的业务名称。
    /// </summary>
    public OperationLogAttribute(string module, string action)
    {
        Module = module;
        Action = action;
    }

    /// <summary>
    /// 包裹目标动作的执行并记录审计日志。
    /// 执行前启动秒表，调用 next 进入后续过滤器与控制器动作；若动作或其后续管道抛出异常，先暂存异常再原样抛出，保证全局异常处理仍能捕获；无论成功还是异常都在 finally 中停止计时并调用 WriteLogAsync 落库。本方法不返回自定义结果，不改变动作返回值，也不吞掉异常。
    /// </summary>
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        // 计时范围覆盖控制器动作及后续动作过滤器，反映本次业务处理的完整耗时。
        var stopwatch = Stopwatch.StartNew();
        ActionExecutedContext? executedContext = null;
        Exception? exception = null;

        try
        {
            executedContext = await next();
        }
        catch (Exception ex)
        {
            // 仅暂存异常用于日志分类，随后必须原样抛出，由全局异常处理中间件生成统一错误响应。
            exception = ex;
            throw;
        }
        finally
        {
            // 无论成功还是异常都必须落审计日志，此时秒表已停止，记录的是实际执行耗时。
            stopwatch.Stop();
            await WriteLogAsync(context, executedContext, exception, stopwatch.ElapsedMilliseconds);
        }
    }

    /// <summary>
    /// 组装并持久化一条操作日志，内部吞掉日志写入异常以隔离审计故障。
    /// 根据异常类型、异常中的业务码或动作返回的 ObjectResult.StatusCode 推导最终状态码，只有无异常且状态码为 2xx/3xx 才记为成功；请求摘要只记录参数键名而不记录参数值，避免密码、密钥等敏感入参进入日志表。写入失败时仅通过 ILogger 记录警告，不向业务调用链抛出。
    /// </summary>
    private async Task WriteLogAsync(
        ActionExecutingContext context,
        ActionExecutedContext? executedContext,
        Exception? exception,
        long durationMs)
    {
        try
        {
            var http = context.HttpContext;
            var currentUser = http.RequestServices.GetRequiredService<ICurrentUser>();
            var logService = http.RequestServices.GetRequiredService<LogService>();

            var statusCode = 200;
            if (exception is BusinessException businessException)
            {
                // 业务异常码位于 400 至 599 时直接作为状态码，否则统一归为 400，避免把非法业务码写入审计记录。
                statusCode = businessException.Code is >= 400 and <= 599 ? businessException.Code : 400;
            }
            else if (exception is not null)
            {
                // 非业务异常统一按 500 记录，具体堆栈由全局异常日志保存。
                statusCode = 500;
            }
            else if (executedContext?.Result is ObjectResult { StatusCode: not null } objectResult)
            {
                // 动作通过 ObjectResult 显式指定状态码时以该状态码为准，例如返回 400 或 403 的业务失败结果。
                statusCode = objectResult.StatusCode.Value;
            }

            // 只有全程无异常且最终状态码落在 2xx/3xx 区间才认定为成功操作。
            var success = exception is null && statusCode is >= 200 and < 400;
            // 请求摘要只保留参数键名而不序列化参数值，防止密码、密钥、令牌等敏感数据落库。
            var requestSummary = context.ActionArguments.Count == 0
                ? null
                : $"参数键：{string.Join(", ", context.ActionArguments.Keys)}";

            await logService.WriteOperationAsync(new SysOperationLog
            {
                UserId = currentUser.UserId,
                Account = currentUser.Account,
                Module = Module,
                Action = Action,
                HttpMethod = http.Request.Method,
                Path = http.Request.Path.Value,
                RequestSummary = requestSummary,
                Success = success,
                StatusCode = statusCode,
                DurationMs = durationMs,
                Ip = http.GetClientIp(),
                ErrorMessage = exception?.Message,
                TraceId = http.TraceIdentifier,
                CreateTime = DateTime.Now
            });
        }
        catch (Exception logException)
        {
            // 审计日志属于旁路能力，写入失败只记录警告，不能覆盖或改变已经发生的业务响应与异常。
            var logger = context.HttpContext.RequestServices.GetService<ILogger<OperationLogAttribute>>();
            logger?.LogWarning(logException, "写入操作日志失败，Module={Module} Action={Action}", Module, Action);
        }
    }
}
