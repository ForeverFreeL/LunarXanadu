// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Common/DbExtensions.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using SqlSugar;

namespace LunarXanadu.Application.Common;

/// <summary>
/// DbExtensions：配置项/扩展定义（src/backend/LunarXanadu.Application/Common/DbExtensions.cs）
/// </summary>
public static class DbExtensions
{
    /// <summary>
    /// 执行内 Transaction（DbExtensions.ExecuteInTransactionAsync）
    /// </summary>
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
            await db.Ado.RollbackTranAsync();
            throw;
        }
    }
}
