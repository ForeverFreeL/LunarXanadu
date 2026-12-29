using SqlSugar;

namespace LunarXanadu.Application.Common;

public static class DbExtensions
{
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
