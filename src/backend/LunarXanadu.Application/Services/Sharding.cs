// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Sharding.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

/// <summary>领域事件水平分表：按发生月份拆分到 sys_domain_event_yyyyMM，可按 Sharding:Enabled 开关启停。</summary>
public static class DomainEventSharding
{
    /// <summary>
    /// BaseTable 字段：基础表
    /// </summary>
    public const string BaseTable = "sys_domain_event";

    /// <summary>
    /// Is 已启用（DomainEventSharding.IsEnabled）
    /// </summary>
    public static bool IsEnabled(ShardingSettings settings)
        => settings.Enabled;

    /// <summary>
    /// 表用于（DomainEventSharding.TableFor）
    /// </summary>
    public static string TableFor(DateTime occurredAt) => $"{BaseTable}_{occurredAt:yyyyMM}";

    /// <summary>
    /// 确保表（DomainEventSharding.EnsureTableAsync）
    /// </summary>
    public static async Task EnsureTableAsync(ISqlSugarClient db, string table)
    {
        if (!table.StartsWith(BaseTable + "_", StringComparison.Ordinal) || table.Length != BaseTable.Length + 7)
            throw new InvalidOperationException("分表名称不合法");
        var sql = $"""
            CREATE TABLE IF NOT EXISTS {table} (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                create_by VARCHAR(64) NOT NULL DEFAULT 'system',
                create_time DATETIME NOT NULL,
                update_by VARCHAR(64) NULL,
                update_time DATETIME NULL,
                is_deleted INTEGER NOT NULL DEFAULT 0,
                tenant_id INTEGER NOT NULL DEFAULT 1,
                event_name VARCHAR(128) NOT NULL,
                payload VARCHAR(4000) NULL,
                status INTEGER NOT NULL DEFAULT 1,
                error VARCHAR(1000) NULL,
                occurred_at DATETIME NOT NULL
            )
            """;
        await db.Ado.ExecuteCommandAsync(sql);
        await db.Ado.ExecuteCommandAsync($"CREATE INDEX IF NOT EXISTS ix_{table}_tenant_time ON {table} (tenant_id, occurred_at)");
    }

    /// <summary>
    /// 写入（DomainEventSharding.InsertAsync）
    /// </summary>
    public static async Task<long> InsertAsync(ISqlSugarClient db, ShardingSettings settings, SysDomainEvent record)
    {
        if (!IsEnabled(settings))
        {
            record.Id = await db.Insertable(record).ExecuteReturnBigIdentityAsync();
            return record.Id;
        }

        var table = TableFor(record.OccurredAt == default ? DateTime.Now : record.OccurredAt);
        await EnsureTableAsync(db, table);
        var now = record.CreateTime == default ? DateTime.Now : record.CreateTime;
        var tenantId = record.TenantId > 0 && record.TenantId != 1 ? record.TenantId : TenantContext.CurrentTenantId;
        await db.Ado.ExecuteCommandAsync(
            $"INSERT INTO {table} (create_by, create_time, is_deleted, tenant_id, event_name, payload, status, error, occurred_at) " +
            "VALUES (@createBy, @createTime, @isDeleted, @tenantId, @eventName, @payload, @status, @error, @occurredAt)",
            new SugarParameter("@createBy", record.CreateBy),
            new SugarParameter("@createTime", now),
            new SugarParameter("@isDeleted", record.IsDeleted),
            new SugarParameter("@tenantId", tenantId),
            new SugarParameter("@eventName", record.EventName),
            new SugarParameter("@payload", record.Payload),
            new SugarParameter("@status", record.Status),
            new SugarParameter("@error", record.Error),
            new SugarParameter("@occurredAt", record.OccurredAt == default ? now : record.OccurredAt));
        var ids = await db.Ado.SqlQueryAsync<long>("SELECT last_insert_rowid()");
        record.Id = ids.Count > 0 ? ids[0] : 0;
        record.TenantId = tenantId;
        return record.Id;
    }

    /// <summary>
    /// Mark 失败（DomainEventSharding.MarkFailedAsync）
    /// </summary>
    public static async Task MarkFailedAsync(ISqlSugarClient db, ShardingSettings settings, SysDomainEvent record, string error)
    {
        if (!IsEnabled(settings))
        {
            await db.Updateable<SysDomainEvent>()
                .SetColumns(x => new SysDomainEvent { Status = 0, Error = error })
                .Where(x => x.Id == record.Id)
                .ExecuteCommandAsync();
            return;
        }

        var table = TableFor(record.OccurredAt);
        await db.Ado.ExecuteCommandAsync(
            $"UPDATE {table} SET status = 0, error = @error WHERE id = @id",
            new SugarParameter("@error", error),
            new SugarParameter("@id", record.Id));
    }

    /// <summary>
    /// 获取 Existing 表（DomainEventSharding.GetExistingTablesAsync）
    /// </summary>
    public static async Task<List<string>> GetExistingTablesAsync(ISqlSugarClient db)
    {
        var tables = new List<string> { BaseTable };
        try
        {
            var rows = await db.Ado.SqlQueryAsync<ShardTableRow>(
                "SELECT name AS Name FROM sqlite_master WHERE type = 'table' AND name LIKE 'sys_domain_event_%' ORDER BY name");
            tables.AddRange(rows.Select(x => x.Name).Where(IsShardTable));
        }
        catch
        {
            // 非 SQLite 数据库或 sqlite_master 不可用时仅查询基础表。
        }

        return tables;
    }

    /// <summary>
    /// Is Shard 表（DomainEventSharding.IsShardTable）
    /// </summary>
    private static bool IsShardTable(string name)
        => name.StartsWith(BaseTable + "_", StringComparison.Ordinal)
           && name.Length == BaseTable.Length + 7
           && name[(BaseTable.Length + 1)..].All(char.IsDigit);

    /// <summary>
    /// ShardTableRow：类型定义（src/backend/LunarXanadu.Application/Services/Sharding.cs）
    /// </summary>
    private sealed class ShardTableRow
    {
        /// <summary>
        /// Name 属性：名称
        /// </summary>
        public string Name { get; set; } = string.Empty;
    }
}
