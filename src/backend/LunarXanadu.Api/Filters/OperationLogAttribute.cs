using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using LunarXanadu.Api.Common;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Api.Filters;

[AttributeUsage(AttributeTargets.Method)]
public class OperationLogAttribute : Attribute, IAsyncActionFilter
{
    public string Module { get; }
    public string Action { get; }

    public OperationLogAttribute(string module, string action)
    {
        Module = module;
        Action = action;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var stopwatch = Stopwatch.StartNew();
        ActionExecutedContext? executedContext = null;
        Exception? exception = null;

        try
        {
            executedContext = await next();
        }
        catch (Exception ex)
        {
            exception = ex;
            throw;
        }
        finally
        {
            stopwatch.Stop();
            await WriteLogAsync(context, executedContext, exception, stopwatch.ElapsedMilliseconds);
        }
    }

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
                statusCode = businessException.Code is >= 400 and <= 599 ? businessException.Code : 400;
            }
            else if (exception is not null)
            {
                statusCode = 500;
            }
            else if (executedContext?.Result is ObjectResult { StatusCode: not null } objectResult)
            {
                statusCode = objectResult.StatusCode.Value;
            }

            var success = exception is null && statusCode is >= 200 and < 400;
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
            var logger = context.HttpContext.RequestServices.GetService<ILogger<OperationLogAttribute>>();
            logger?.LogWarning(logException, "写入操作日志失败，Module={Module} Action={Action}", Module, Action);
        }
    }
}
