// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Common/DbExtensions.cs（数据库访问扩展）
// 主要职责：为 SqlSugar 的 ISqlSugarClient 提供显式事务封装扩展方法 ExecuteInTransactionAsync，
// 供菜单、字典、角色、用户等应用服务把多步写库操作放在同一数据库事务中，保证原子性。
// ------------------------------------------------------------
using SqlSugar;

namespace LunarXanadu.Application.Common;

/// <summary>
/// SqlSugar 数据库客户端的事务扩展方法集合。当前提供 <see cref="ExecuteInTransactionAsync"/>，
/// 把调用方传入的一组异步数据库操作包裹在同一个显式事务中：全部成功则提交，任一操作抛出异常则回滚并原样抛出。
/// 该扩展不创建新连接、不吞掉异常，也不处理嵌套事务；事务边界完全由调用方控制。
/// </summary>
public static class DbExtensions
{
    /// <summary>
    /// 在显式数据库事务中执行异步业务动作 <paramref name="action"/>：先开启事务，再等待动作完成并提交；
    /// 若动作抛出任何异常（包括业务异常和数据库异常），立即回滚事务并保留原始异常堆栈向上抛出，交由上层统一处理。
    /// </summary>
    /// <param name="db">当前请求作用域内的 SqlSugar 数据库客户端，其 <c>Ado</c> 通道负责开启、提交和回滚事务。</param>
    /// <param name="action">需要保证原子性的异步写库逻辑，内部通常复用同一个 <paramref name="db"/> 实例执行多条 SQL。</param>
    /// <returns>表示事务执行流程的异步任务；成功提交后完成，失败时以原始异常结束。</returns>
    /// <exception cref="Exception">动作执行失败或事务控制语句失败时抛出；动作异常会在回滚后通过 <c>throw</c> 原样传播。</exception>
    public static async Task ExecuteInTransactionAsync(this ISqlSugarClient db, Func<Task> action)
    {
        await db.Ado.BeginTranAsync();
        try
        {
            await action();
            await db.Ado.CommitTranAsync();
        }
        catch
        {
            // 任何异常都必须回滚，避免未提交事务占用连接并污染后续请求；使用 throw 而非包装异常以保留堆栈。
            await db.Ado.RollbackTranAsync();
            throw;
        }
    }
}
