// ------------------------------------------------------------
// 文件说明：多租户上下文访问器（Core 通用层）。
// 主要职责：使用 AsyncLocal 在当前异步调用链中保存与传递租户 ID；请求中间件在进入时设置租户、
//           在 finally 中清理，数据访问层与业务服务据此自动附加租户过滤条件，未设置时回退默认租户 1。
// ------------------------------------------------------------
namespace LunarXanadu.Core.Common;

/// <summary>
/// 基于 <see cref="AsyncLocal{T}"/> 的多租户上下文。
/// 每个异步执行流持有独立的当前租户 ID：中间件或后台任务通过 <see cref="Set"/> 写入，
/// 业务服务与 SqlSugar 过滤器通过 <see cref="CurrentTenantId"/> 读取，使用结束后调用 <see cref="Reset"/> 清除。
/// 未设置或传入非正数时统一回退默认租户 1；请求结束必须在 finally 中重置，防止异步上下文或线程复用导致租户串号。
/// </summary>
public static class TenantContext
{
    /// <summary>
    /// 保存当前异步调用链租户 ID 的 <see cref="AsyncLocal{T}"/> 槽位；值随异步执行上下文向下游流动但请求之间彼此隔离，
    /// 避免使用线程静态字段时线程复用到不同请求导致串租户，值为 null 表示未设置。
    /// </summary>
    private static readonly AsyncLocal<long?> Current = new();

    /// <summary>
    /// 当前异步上下文生效的租户 ID。
    /// 当上下文未设置或保存了非正数时回退为默认租户 1，保证数据过滤条件、分表路由与审计写入始终有有效租户值。
    /// </summary>
    public static long CurrentTenantId => Current.Value is > 0 ? Current.Value.Value : 1;

    /// <summary>
    /// 设置当前异步调用链的租户 ID。
    /// 传入小于等于 0 的非法值时按默认租户 1 写入，避免产生空过滤或跨租户数据访问；不会影响其他独立的异步执行流。
    /// </summary>
    /// <param name="tenantId">当前请求或任务所属租户的主键 ID。</param>
    public static void Set(long tenantId) => Current.Value = tenantId > 0 ? tenantId : 1;

    /// <summary>
    /// 清除当前异步调用链的租户上下文（置回未设置状态），使后续读取重新回退默认租户 1。
    /// 通常由租户中间件在请求处理完成后的 finally 块调用，确保异常路径也能释放上下文。
    /// </summary>
    public static void Reset() => Current.Value = null;

    /// <summary>
    /// 创建临时租户上下文作用域：进入时把当前异步调用链切换到指定租户，释放时恢复进入前的租户。
    /// 供超级管理员跨租户创建/维护账号等需要临时切换租户过滤与写入归属的场景使用，必须配合 using 保证异常时也能恢复。
    /// </summary>
    /// <param name="tenantId">临时生效的目标租户主键。</param>
    /// <returns>释放时恢复原租户上下文的可释放对象。</returns>
    public static IDisposable BeginScope(long tenantId) => new Scope(tenantId);

    /// <summary>
    /// 临时租户作用域实现：只保存进入前的租户值，Dispose 时写回，不持有数据库或其他资源。
    /// </summary>
    private sealed class Scope : IDisposable
    {
        /// <summary>进入作用域之前的租户主键，用于释放时恢复原上下文。</summary>
        private readonly long _previous;

        /// <summary>进入作用域时保存原租户并切换到目标租户。</summary>
        public Scope(long tenantId)
        {
            _previous = CurrentTenantId;
            Set(tenantId);
        }

        /// <summary>恢复到进入作用域前的租户上下文；重复释放会把上下文写回进入前的值。</summary>
        public void Dispose() => Set(_previous);
    }
}
