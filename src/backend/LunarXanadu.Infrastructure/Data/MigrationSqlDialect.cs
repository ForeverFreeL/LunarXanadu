// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Infrastructure/Data/MigrationSqlDialect.cs
// 主要职责：将内嵌的 SQLite 方言迁移脚本按目标数据库类型（PostgreSQL / MySQL / SQL Server）做静态方言适配，
//           覆盖自增主键、数据类型、ADD COLUMN、条件建表/建索引/删索引、LIMIT 1 子查询、IFNULL 空值函数
//           （PostgreSQL 改写为 COALESCE、SQL Server 改写为 ISNULL）、MySQL CAST(... AS VARCHAR(n)) 改写为 CAST(... AS CHAR)
//           与 DELETE 子查询自引用目标表的派生表改写，以及 SQL Server 显式插入自增主键 id 时自动包裹
//           SET IDENTITY_INSERT <表> ON/OFF（V026 写入默认租户 id=1 需要）；
//           同时提供创建迁移历史表的数据库方言版本与可忽略的索引冲突异常识别，供 DatabaseMigrationRunner 调用。
//           注意：本适配层只保证迁移脚本静态可翻译，真实跨数据库部署仍需在目标数据库执行完整回归验证。
// ------------------------------------------------------------
using System.Text.RegularExpressions;
using SqlSugar;

namespace LunarXanadu.Infrastructure.Data;

/// <summary>
/// 迁移脚本方言适配器：SQLite 为原生脚本无需转换；PostgreSQL、MySQL、SQL Server 通过受控的正则转换
/// 把 SQLite 风格 DDL/DML 改写为目标方言，并在遇到索引重复创建/删除不存在索引时标记为可忽略冲突。
/// 所有转换仅针对迁移脚本中已出现的固定语法模式，避免通用 SQL 解析器带来的不确定性与过度依赖。
/// </summary>
public static class MigrationSqlDialect
{
    /// <summary>匹配 CREATE [UNIQUE] INDEX IF NOT EXISTS name ON table 剩余部分。</summary>
    private static readonly Regex CreateIndexIfNotExistsRegex = new(
        @"^CREATE\s+(?<unique>UNIQUE\s+)?INDEX\s+IF\s+NOT\s+EXISTS\s+(?<name>[A-Za-z0-9_]+)\s+ON\s+(?<table>[A-Za-z0-9_]+)\s*(?<rest>.*)$",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

    /// <summary>匹配 DROP INDEX IF EXISTS name。</summary>
    private static readonly Regex DropIndexIfExistsRegex = new(
        @"^DROP\s+INDEX\s+IF\s+EXISTS\s+(?<name>[A-Za-z0-9_]+)\s*$",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

    /// <summary>匹配 CREATE TABLE IF NOT EXISTS table (body)。</summary>
    private static readonly Regex CreateTableIfNotExistsRegex = new(
        @"^CREATE\s+TABLE\s+IF\s+NOT\s+EXISTS\s+(?<table>[A-Za-z0-9_]+)\s*(?<body>\(.*\))$",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

    /// <summary>匹配 SQLite 自增主键定义 INTEGER PRIMARY KEY AUTOINCREMENT。</summary>
    private static readonly Regex AutoIncrementPrimaryKeyRegex = new(
        @"\bINTEGER\s+PRIMARY\s+KEY\s+AUTOINCREMENT\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>匹配 SQL Server 不支持 LIMIT 1 的子查询形式 (SELECT ... LIMIT 1)。</summary>
    private static readonly Regex LimitOneSubqueryRegex = new(
        @"\(\s*SELECT\s+(?<body>.+?)\s+LIMIT\s+1\s*\)",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

    /// <summary>
    /// 匹配 MySQL 不支持 CAST(... AS VARCHAR(n)) 的表达式（如 V038 的 CAST(f.id AS VARCHAR(64))）；
    /// MySQL 的 CAST 目标类型只能是 CHAR 等有限类型，需去掉长度并改用 CHAR。
    /// </summary>
    private static readonly Regex MySqlCastVarcharRegex = new(
        @"\bCAST\s*\(\s*(?<expr>[^()]+?)\s+AS\s+VARCHAR\s*\(\s*\d+\s*\)\s*\)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// 匹配显式向自增主键 id 列插入数据的 INSERT 语句（如 V026 写入平台默认租户 id=1）；
    /// SQL Server 对 IDENTITY 列必须先在当前会话开启 IDENTITY_INSERT，插入后关闭。
    /// </summary>
    private static readonly Regex SqlServerIdentityInsertRegex = new(
        @"^INSERT\s+INTO\s+(?<table>[A-Za-z0-9_]+)\s*\(\s*id\s*,",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

    /// <summary>从 CREATE [UNIQUE] INDEX 语句中提取索引名与所属表，供 DROP INDEX IF EXISTS 改写使用。</summary>
    private static readonly Regex IndexDefinitionRegex = new(
        @"CREATE\s+(?:UNIQUE\s+)?INDEX\s+(?:IF\s+NOT\s+EXISTS\s+)?(?<name>[A-Za-z0-9_]+)\s+ON\s+(?<table>[A-Za-z0-9_]+)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// 构造创建迁移历史表 sys_migration_history 的数据库方言 SQL：
    /// SQLite 使用原 DDL，PostgreSQL 使用 TIMESTAMP，MySQL 使用 DATETIME，
    /// SQL Server 使用 NVARCHAR/DATETIME2 并通过 OBJECT_ID 判断表是否已存在。
    /// </summary>
    /// <param name="dbType">目标数据库类型。</param>
    /// <returns>可直接交给 Ado.ExecuteCommandAsync 执行的建表语句。</returns>
    public static string CreateHistoryTableSql(DbType dbType) => dbType switch
    {
        DbType.PostgreSQL =>
            """
            CREATE TABLE IF NOT EXISTS sys_migration_history (
                version VARCHAR(32) PRIMARY KEY,
                name VARCHAR(256) NOT NULL,
                checksum VARCHAR(64) NOT NULL,
                applied_at TIMESTAMP NOT NULL,
                duration_ms BIGINT NOT NULL
            )
            """,
        DbType.MySql =>
            """
            CREATE TABLE IF NOT EXISTS sys_migration_history (
                version VARCHAR(32) PRIMARY KEY,
                name VARCHAR(256) NOT NULL,
                checksum VARCHAR(64) NOT NULL,
                applied_at DATETIME NOT NULL,
                duration_ms BIGINT NOT NULL
            )
            """,
        DbType.SqlServer =>
            """
            IF OBJECT_ID(N'sys_migration_history', N'U') IS NULL
            CREATE TABLE sys_migration_history (
                version NVARCHAR(32) PRIMARY KEY,
                name NVARCHAR(256) NOT NULL,
                checksum NVARCHAR(64) NOT NULL,
                applied_at DATETIME2 NOT NULL,
                duration_ms BIGINT NOT NULL
            )
            """,
        _ =>
            """
            CREATE TABLE IF NOT EXISTS sys_migration_history (
                version VARCHAR(32) PRIMARY KEY,
                name VARCHAR(256) NOT NULL,
                checksum VARCHAR(64) NOT NULL,
                applied_at DATETIME NOT NULL,
                duration_ms INTEGER NOT NULL
            )
            """
    };

    /// <summary>
    /// 扫描全部迁移脚本，建立“索引名 → 所属表名”映射，用于把 SQLite 风格 DROP INDEX IF EXISTS
    /// 改写为 MySQL/SQL Server 需要的带表名索引删除语句。
    /// </summary>
    /// <param name="scripts">全部内嵌迁移脚本 SQL 文本集合。</param>
    /// <returns>索引名到表名的查找字典（忽略大小写）。</returns>
    public static IReadOnlyDictionary<string, string> BuildIndexTableMap(IEnumerable<string> scripts)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var script in scripts)
        {
            foreach (Match match in IndexDefinitionRegex.Matches(script))
            {
                var name = match.Groups["name"].Value;
                var table = match.Groups["table"].Value;
                if (!string.IsNullOrEmpty(name) && !string.IsNullOrEmpty(table))
                {
                    map[name] = table;
                }
            }
        }

        return map;
    }

    /// <summary>
    /// 将单条 SQLite 方言迁移语句转换到目标数据库方言。SQLite 原样返回；
    /// PostgreSQL 仅替换自增主键、DATETIME 与 INTEGER 类型；
    /// MySQL 处理自增主键、INTEGER 类型、去掉索引 IF NOT EXISTS、补充 DROP INDEX 表名，并把 DELETE 子查询中自引用目标表的 FROM 改写为派生表（绕过错误 1093）；
    /// SQL Server 额外重写条件建表/建索引/删索引、去掉 ADD COLUMN 中的 COLUMN、替换 TEXT/VARCHAR/DATETIME、
    /// 将 LIMIT 1 子查询改写为 TOP 1、将 IFNULL 改写为 ISNULL，并为显式插入自增主键 id 的 INSERT 语句包裹 IDENTITY_INSERT 开关。
    /// </summary>
    /// <param name="statement">已按分号拆分并去除注释的单条迁移语句。</param>
    /// <param name="dbType">目标数据库类型。</param>
    /// <param name="indexTableMap">由 BuildIndexTableMap 生成的索引名到表名映射。</param>
    /// <returns>转换后的 SQL 及是否可忽略索引冲突（仅 MySQL/SQL Server 索引操作会标记）。</returns>
    public static TranslatedStatement TranslateStatement(
        string statement,
        DbType dbType,
        IReadOnlyDictionary<string, string> indexTableMap)
    {
        if (dbType == DbType.Sqlite)
        {
            return new TranslatedStatement(statement, false);
        }

        var sql = statement.Trim();
        var ignoreIndexConflict = false;

        // 1) 索引相关 DDL 需在通用类型替换前识别，避免后续正则破坏结构。
        var createIndex = CreateIndexIfNotExistsRegex.Match(sql);
        if (createIndex.Success)
        {
            var unique = createIndex.Groups["unique"].Value.Trim();
            var uniquePrefix = string.IsNullOrEmpty(unique) ? string.Empty : "UNIQUE ";
            var name = createIndex.Groups["name"].Value;
            var table = createIndex.Groups["table"].Value;
            var rest = createIndex.Groups["rest"].Value;
            if (dbType == DbType.SqlServer)
            {
                sql = $"IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'{name}' AND object_id = OBJECT_ID(N'{table}')) CREATE {uniquePrefix}INDEX {name} ON {table} {rest}";
                ignoreIndexConflict = true;
            }
            else if (dbType == DbType.MySql)
            {
                // MySQL 不支持 CREATE INDEX IF NOT EXISTS，由执行器忽略重复索引异常保持幂等。
                sql = $"CREATE {uniquePrefix}INDEX {name} ON {table} {rest}";
                ignoreIndexConflict = true;
            }
        }
        else
        {
            var dropIndex = DropIndexIfExistsRegex.Match(sql);
            if (dropIndex.Success)
            {
                var name = dropIndex.Groups["name"].Value;
                if (indexTableMap.TryGetValue(name, out var table))
                {
                    if (dbType == DbType.SqlServer)
                    {
                        sql = $"IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'{name}' AND object_id = OBJECT_ID(N'{table}')) DROP INDEX {name} ON {table}";
                        ignoreIndexConflict = true;
                    }
                    else if (dbType == DbType.MySql)
                    {
                        // MySQL 删除索引必须带表名；不存在时由执行器忽略“索引不存在”异常。
                        sql = $"DROP INDEX {name} ON {table}";
                        ignoreIndexConflict = true;
                    }
                }
            }
            else if (dbType == DbType.SqlServer)
            {
                var createTable = CreateTableIfNotExistsRegex.Match(sql);
                if (createTable.Success)
                {
                    var table = createTable.Groups["table"].Value;
                    var body = createTable.Groups["body"].Value;
                    sql = $"IF OBJECT_ID(N'{table}', N'U') IS NULL CREATE TABLE {table} {body}";
                }
            }
        }

        // 2) SQLite 自增主键转换为各数据库原生自增语法（必须在 INTEGER 类型替换前执行）。
        sql = AutoIncrementPrimaryKeyRegex.Replace(sql, dbType switch
        {
            DbType.PostgreSQL => "BIGSERIAL PRIMARY KEY",
            DbType.MySql => "BIGINT AUTO_INCREMENT PRIMARY KEY",
            DbType.SqlServer => "BIGINT IDENTITY(1,1) PRIMARY KEY",
            _ => "INTEGER PRIMARY KEY AUTOINCREMENT"
        });

        // 3) 各数据库类型差异：SQLite 的 INTEGER 为 64 位，统一映射为 BIGINT 避免主键/外键溢出；
        //    SQL Server 替换 TEXT/VARCHAR/DATETIME 并去掉 ADD COLUMN 的 COLUMN 关键字。
        switch (dbType)
        {
            case DbType.PostgreSQL:
                sql = Regex.Replace(sql, @"\bDATETIME\b", "TIMESTAMP", RegexOptions.IgnoreCase);
                sql = Regex.Replace(sql, @"\bINTEGER\b", "BIGINT", RegexOptions.IgnoreCase);
                // PostgreSQL 不提供 MySQL/SQLite 的 IFNULL 函数，统一改写为 SQL 标准 COALESCE
                sql = Regex.Replace(sql, @"\bIFNULL\s*\(", "COALESCE(", RegexOptions.IgnoreCase);
                break;
            case DbType.MySql:
                sql = Regex.Replace(sql, @"\bINTEGER\b", "BIGINT", RegexOptions.IgnoreCase);
                // MySQL 的 CAST 不支持 VARCHAR(n) 类型，统一改写为 CAST(... AS CHAR)
                sql = MySqlCastVarcharRegex.Replace(sql, m => $"CAST({m.Groups["expr"].Value.Trim()} AS CHAR)");
                // MySQL 不允许 DELETE 的 IN/EXISTS 子查询直接引用目标表（错误 1093），把子查询中的目标表改写为派生表绕过限制
                sql = RewriteMySqlDeleteSelfReference(sql);
                break;
            case DbType.SqlServer:
                sql = Regex.Replace(sql, @"\bADD\s+COLUMN\b", "ADD", RegexOptions.IgnoreCase);
                sql = Regex.Replace(sql, @"\bDATETIME\b", "DATETIME2", RegexOptions.IgnoreCase);
                sql = Regex.Replace(sql, @"\bTEXT\b", "NVARCHAR(MAX)", RegexOptions.IgnoreCase);
                sql = Regex.Replace(sql, @"\bVARCHAR\s*\(", "NVARCHAR(", RegexOptions.IgnoreCase);
                sql = Regex.Replace(sql, @"\bINTEGER\b", "BIGINT", RegexOptions.IgnoreCase);
                // SQL Server 不提供 IFNULL 函数，需改写为等价的 ISNULL（V021 清理重复在线会话脚本使用）
                sql = Regex.Replace(sql, @"\bIFNULL\s*\(", "ISNULL(", RegexOptions.IgnoreCase);
                // SQL Server 标量子查询不支持 LIMIT 1，转换为 SELECT TOP 1。
                sql = LimitOneSubqueryRegex.Replace(sql, match => $"(SELECT TOP 1 {match.Groups["body"].Value})");
                // SQL Server 的 IDENTITY 自增列默认禁止显式插值，显式插入 id 时按表名开启/关闭 IDENTITY_INSERT。
                var identityInsert = SqlServerIdentityInsertRegex.Match(sql);
                if (identityInsert.Success)
                {
                    var identityTable = identityInsert.Groups["table"].Value;
                    sql = $"SET IDENTITY_INSERT {identityTable} ON; {sql}; SET IDENTITY_INSERT {identityTable} OFF";
                }
                break;
        }

        return new TranslatedStatement(sql, ignoreIndexConflict);
    }

    /// <summary>
    /// 重写 MySQL 的 DELETE 自引用子查询：当语句形如 DELETE FROM t WHERE ... IN (SELECT ... FROM t ...) 时，
    /// MySQL 会报“You can't specify target table 't' for update in FROM clause”（错误 1093）；
    /// 这里把子查询中的 FROM t 包裹为 FROM (SELECT * FROM t) AS _lx_src_t 派生表，使 MySQL 物化临时结果后再删除。
    /// 仅改写顶层的 IN 子查询中首次出现的自引用 FROM，不修改顶层 DELETE FROM 本身。
    /// </summary>
    /// <param name="sql">已完成自增主键与 INTEGER 类型转换的 MySQL 迁移语句。</param>
    /// <returns>可安全执行的 DELETE 语句（非自引用 DELETE 原样返回）。</returns>
    private static string RewriteMySqlDeleteSelfReference(string sql)
    {
        var deleteMatch = Regex.Match(
            sql,
            @"^DELETE\s+FROM\s+(?<table>[A-Za-z0-9_]+)\b",
            RegexOptions.IgnoreCase | RegexOptions.Singleline);
        if (!deleteMatch.Success)
        {
            return sql;
        }

        var table = deleteMatch.Groups["table"].Value;
        var restStart = deleteMatch.Length;
        var rest = sql[restStart..];
        if (!Regex.IsMatch(rest, @"\bIN\s*\(\s*SELECT\b", RegexOptions.IgnoreCase | RegexOptions.Singleline))
        {
            return sql;
        }

        var fromPattern = new Regex($@"\bFROM\s+{Regex.Escape(table)}\b", RegexOptions.IgnoreCase);
        if (!fromPattern.IsMatch(rest))
        {
            return sql;
        }

        var rewrittenRest = fromPattern.Replace(rest, $"FROM (SELECT * FROM {table}) AS _lx_src_{table}", 1);
        return sql[..restStart] + rewrittenRest;
    }

    /// <summary>
    /// 判断执行迁移索引相关语句时的异常是否属于可忽略的幂等冲突：MySQL 重复索引名（1061）、
    /// 删除不存在索引（1091）或 SQL Server 已存在同名索引/对象，避免因 IF NOT EXISTS 改写后重复启动失败。
    /// </summary>
    /// <param name="exception">执行语句捕获到的异常。</param>
    /// <returns>属于可忽略索引冲突时返回 true。</returns>
    public static bool IsIgnorableIndexError(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            var message = current.Message;
            if (message.Contains("Duplicate key name", StringComparison.OrdinalIgnoreCase)
                || message.Contains("Can't DROP", StringComparison.OrdinalIgnoreCase)
                || message.Contains("check that column/key exists", StringComparison.OrdinalIgnoreCase)
                || message.Contains("There is already an object named", StringComparison.OrdinalIgnoreCase)
                || message.Contains("already exists", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>单条迁移语句的方言转换结果：Sql 为待执行语句，IgnoreIndexConflict 表示索引冲突异常可忽略。</summary>
    /// <param name="Sql">转换后的 SQL 语句。</param>
    /// <param name="IgnoreIndexConflict">是否允许忽略重复创建/缺失删除索引导致的异常。</param>
    public sealed record TranslatedStatement(string Sql, bool IgnoreIndexConflict);
}
