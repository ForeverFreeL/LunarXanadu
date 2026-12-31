// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Common/DeleteModeContext.cs
// 主要职责：保存当前请求的删除模式开关（AsyncLocal），供各业务删除服务判断采用逻辑删除还是物理删除；
//           由 API 层中间件从请求头 X-Menu-Soft-Delete 解析写入，未传递请求头时默认 true（保持历史逻辑删除行为）。
// ------------------------------------------------------------

namespace LunarXanadu.Core.Common;

/// <summary>
/// 删除模式上下文：按异步调用链保存当前菜单是否启用软删除。
/// 页面菜单的“软删除”开关打开时发送 true（业务删除只标记 IsDeleted），关闭时发送 false（物理删除记录）；
/// 直接调用接口且未携带请求头时默认 true，保持既有接口行为兼容。
/// </summary>
public static class DeleteModeContext
{
    /// <summary>
    /// 当前异步请求链路的删除模式值：true=逻辑删除；false=物理删除；null=未显式设置时按默认逻辑删除处理。
    /// </summary>
    private static readonly AsyncLocal<bool?> CurrentMode = new();

    /// <summary>
    /// 当前请求是否采用逻辑删除：显式设置为 false 时返回 false 执行物理删除，其余情况返回 true。
    /// </summary>
    public static bool UseSoftDelete => CurrentMode.Value ?? true;

    /// <summary>
    /// 设置当前异步上下文的删除模式，由请求中间件在进入业务管道前调用。
    /// </summary>
    /// <param name="useSoftDelete">true 表示逻辑删除，false 表示物理删除。</param>
    public static void Set(bool useSoftDelete) => CurrentMode.Value = useSoftDelete;

    /// <summary>
    /// 清空当前异步上下文的删除模式，避免请求结束后值泄漏到后续请求。
    /// </summary>
    public static void Reset() => CurrentMode.Value = null;
}
