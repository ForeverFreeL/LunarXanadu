// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Middleware/DeleteModeMiddleware.cs
// 主要职责：读取请求头 X-Menu-Soft-Delete 并写入 DeleteModeContext，控制业务删除接口采用逻辑删除或物理删除，
//           在 finally 中重置上下文，防止跨请求污染。
// ------------------------------------------------------------
using LunarXanadu.Core.Common;

namespace LunarXanadu.Api.Middleware;

/// <summary>
/// 菜单软删除模式中间件：请求携带 X-Menu-Soft-Delete=false 时启用物理删除模式，
/// 携带 true 或未携带时保持逻辑删除模式；只对当前请求生效并在请求结束后清理。
/// </summary>
public class DeleteModeMiddleware
{
    /// <summary>
    /// 请求管道中的下一个中间件委托。
    /// </summary>
    private readonly RequestDelegate _next;

    /// <summary>
    /// 初始化删除模式中间件并保存后续委托。
    /// </summary>
    /// <param name="next">下一个请求处理委托。</param>
    public DeleteModeMiddleware(RequestDelegate next) => _next = next;

    /// <summary>
    /// 解析 X-Menu-Soft-Delete 请求头（仅 false 视为物理删除），设置 DeleteModeContext 后执行下游管道并重置上下文。
    /// </summary>
    /// <param name="context">当前 HTTP 请求上下文。</param>
    public async Task InvokeAsync(HttpContext context)
    {
        var raw = context.Request.Headers["X-Menu-Soft-Delete"].FirstOrDefault();
        var useSoftDelete = !string.Equals(raw, "false", StringComparison.OrdinalIgnoreCase);
        DeleteModeContext.Set(useSoftDelete);
        try
        {
            await _next(context);
        }
        finally
        {
            DeleteModeContext.Reset();
        }
    }
}
