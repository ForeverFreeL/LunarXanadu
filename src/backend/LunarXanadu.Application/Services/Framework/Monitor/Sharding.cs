// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/Monitor/Sharding.cs（领域事件按月分表辅助）
// 主要职责：在 Sharding:Enabled 开启时，将领域事件日志按发生月份路由到 sys_domain_event_yyyyMM 分表：
//           校验分表名合法性、按 SQLite 方言自动建表与索引、插入事件并回填自增 Id、
//           标记失败状态，以及枚举基础表与当前 SQLite 库中已存在的分表；关闭时直接使用基础表 ORM 操作。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Framework.Monitor;

/// <summary>
/// 领域事件水平分表辅助类：Sharding:Enabled 开启时按事件发生月份写入 sys_domain_event_yyyyMM，
/// 关闭时沿用 SqlSugar 实体映射直接操作基础表 sys_domain_event。
/// 分表建表与回填自增 Id 使用 SQLite 专属 SQL（AUTOINCREMENT、last_insert_rowid、sqlite_master），
/// 用于当前默认单文件 SQLite 部署。
/// </summary>
public static class DomainEventSharding
{
    /// <summary>领域事件基础表名；未开启分表或初始分表之前的记录均落在该表。</summary>
    public const string BaseTable = "sys_domain_event";

    /// <summary>
    /// 判断是否启用了领域事件分表功能，直接透传 ShardingSettings.Enabled 配置。
    /// </summary>
    public static bool IsEnabled(ShardingSettings settings)
        => settings.Enabled;

    /// <summary>
    /// 按事件发生时间计算分表名：固定为 sys_domain_event_yyyyMM（如 sys_domain_event_202612），
    /// 月份取 occurredAt 的本地时间字段，同月事件共享一张分表。
    /// </summary>
    public static string TableFor(DateTime occurredAt) => $"{BaseTable}_{occurredAt:yyyyMM}";

    /// <summary>
    /// 确保指定月份分表存在：先校验表名必须以 sys_domain_event_ 开头且长度恰为“前缀+6位数字”，
    /// 防止动态 SQL 拼接被注入其他标识符；随后使用 SQLite 方言执行 CREATE TABLE IF NOT EXISTS
    /// 创建与 SysDomainEvent 字段对应的表结构，并建立 (tenant_id, occurred_at) 联合索引支撑租户按时间查询。
    /// 注意：该 DDL 使用 SQLite 专属语法（INTEGER PRIMARY KEY AUTOINCREMENT）。
    /// </summary>
    public static async Task EnsureTableAsync(ISqlSugarClient db, string table)
    {
        // 严格校验分表名格式（前缀 + 6 位 yyyyMM），非法名称直接拒绝执行动态 SQL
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
        // 按租户与发生时间建立联合索引，覆盖租户隔离下的时间范围查询场景
        await db.Ado.ExecuteCommandAsync($"CREATE INDEX IF NOT EXISTS ix_{table}_tenant_time ON {table} (tenant_id, occurred_at)");
    }

    /// <summary>
    /// 插入领域事件并回填自增主键：
    /// 未启用分表时通过 SqlSugar ORM 写入基础表并返回自增 Id；
    /// 启用分表时按 OccurredAt（为空取当前时间）计算并确保月分表存在，使用参数化原生 INSERT 写入记录，
    /// 再通过 SQLite 的 last_insert_rowid() 取回自增 Id 写回 record.Id。
    /// 租户优先取记录自身非默认租户值，否则回退到 TenantContext.CurrentTenantId，并同步回写 record.TenantId。
    /// </summary>
    public static async Task<long> InsertAsync(ISqlSugarClient db, ShardingSettings settings, SysDomainEvent record)
    {
        if (!IsEnabled(settings))
        {
            record.Id = await db.Insertable(record).ExecuteReturnBigIdentityAsync();
            return record.Id;
        }

        // 未设置发生时间时以当前时间兜底，保证事件总能路由到某个有效月分表
        var table = TableFor(record.OccurredAt == default ? DateTime.Now : record.OccurredAt);
        await EnsureTableAsync(db, table);
        var now = record.CreateTime == default ? DateTime.Now : record.CreateTime;
        // 记录已带明确非默认租户时保留，否则回退到请求上下文中的当前租户，确保分表数据租户隔离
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
        // SQLite 专属：在同一连接上查询最后插入的 rowid 作为本次事件 Id
        var ids = await db.Ado.SqlQueryAsync<long>("SELECT last_insert_rowid()");
        record.Id = ids.Count > 0 ? ids[0] : 0;
        record.TenantId = tenantId;
        return record.Id;
    }

    /// <summary>
    /// 将领域事件标记为失败：未启用分表时更新基础表中对应 Id 的 status=0 与 error；
    /// 启用分表时按 record.OccurredAt 计算月分表名，直接执行参数化 UPDATE 更新 status 与 error，
    /// 用于事件分发失败后回写错误信息供排查与重试。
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

        // 分表场景必须与插入时使用相同的月份路由规则，才能定位到记录所在分表
        var table = TableFor(record.OccurredAt);
        await db.Ado.ExecuteCommandAsync(
            $"UPDATE {table} SET status = 0, error = @error WHERE id = @id",
            new SugarParameter("@error", error),
            new SugarParameter("@id", record.Id));
    }

    /// <summary>
    /// 获取需要查询/统计的事件表列表：始终包含基础表 sys_domain_event；
    /// 尝试通过 SQLite 的 sqlite_master 系统表查找名称匹配 sys_domain_event_% 的表，
    /// 并用 IsShardTable 严格过滤为 yyyyMM 格式的真实分表后按名称排序追加。
    /// 若数据库非 SQLite 或系统表不可用则静默降级为仅返回基础表。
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
    /// 判断表名是否为合法的月份分表：前缀必须为 sys_domain_event_，总长度等于基础表名加 7（下划线+6 位数字），
    /// 且后缀 6 位必须全为数字，用于排除 _backup、_temp 等非分表对象并满足动态 SQL 安全性。
    /// </summary>
    private static bool IsShardTable(string name)
        => name.StartsWith(BaseTable + "_", StringComparison.Ordinal)
           && name.Length == BaseTable.Length + 7
           && name[(BaseTable.Length + 1)..].All(char.IsDigit);

    /// <summary>
    /// 承接 sqlite_master 查询结果的内部行对象，仅用于映射表名字段。
    /// </summary>
    private sealed class ShardTableRow
    {
        /// <summary>从 sqlite_master.name 查询出的表名。</summary>
        public string Name { get; set; } = string.Empty;
    }
}
