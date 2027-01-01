// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Infrastructure/Data/DatabaseMigrationRunner.cs
// 主要职责：实现显式版本化数据库迁移：从程序集中加载内嵌的 V<版本>_<描述>.sql 脚本，按版本号数值升序依次执行，
//           为每个脚本计算 SHA-256 校验和并在 sys_migration_history 中记录执行历史；
//           每个脚本的 SQL 语句与历史记录写入在同一事务中提交，失败整体回滚，并通过校验和比对发现已应用脚本被改动的情况。
// ------------------------------------------------------------
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using SqlSugar;

namespace LunarXanadu.Infrastructure.Data;

/// <summary>
/// 显式数据库迁移执行器：以嵌入资源方式读取命名符合 V&lt;数字&gt;_&lt;描述&gt;.sql 的迁移脚本，
/// 依据 sys_migration_history 中已应用的版本做幂等判断，未应用的脚本在独立事务内执行并登记历史。
/// 支持对已应用脚本做校验和一致性检查（不一致仅告警、不重复执行），并支持拆分多语句 SQL 脚本。
/// </summary>
public static class DatabaseMigrationRunner
{
    // 匹配迁移脚本命名约定 V<数字>_<描述>.sql，用于提取版本号并过滤非迁移 SQL 文件。
    private static readonly Regex VersionRegex = new("^V(?<number>\\d+)_.+\\.sql$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    // 迁移脚本来源程序集：SQL 文件以 EmbeddedResource 形式打包在 Infrastructure 程序集中。
    private static readonly Assembly MigrationAssembly = typeof(DatabaseMigrationRunner).Assembly;

    /// <summary>
    /// 执行所有尚未应用的迁移脚本。会先在目标库中幂等创建 sys_migration_history 表（version 主键、name、checksum、applied_at、duration_ms），
    /// 再读取已应用版本及其校验和；随后按版本号升序逐个处理内嵌脚本：
    /// 已应用且校验和一致则跳过；已应用但校验和不一致则记录警告日志后跳过（不重跑、不中断）；
    /// 未应用则在事务中拆分执行脚本语句并写入历史记录，全部成功后提交并返回本次新应用的脚本数量；任一语句失败则回滚当前脚本事务并重新抛出异常。
    /// db 或 logger 为 null 时抛出 ArgumentNullException。
    /// </summary>
    public static async Task<int> RunAsync(ISqlSugarClient db, ILogger logger, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(logger);

        // 迁移历史表记录每个版本的应用时间、耗时与脚本校验和，是幂等判断与篡改检测的依据；
        // 建表语句按当前数据库方言生成，避免非 SQLite 部署在初始化阶段失败。
        await db.Ado.ExecuteCommandAsync(MigrationSqlDialect.CreateHistoryTableSql(db.CurrentConnectionConfig.DbType));

        var applied = await db.Ado.SqlQueryAsync<MigrationHistoryRow>(
            "SELECT version AS Version, checksum AS Checksum FROM sys_migration_history");
        // 使用 OrdinalIgnoreCase 兼容不同数据库对版本号/校验和返回大小写不一致的情况。
        var appliedMap = applied.ToDictionary(x => x.Version, x => x.Checksum, StringComparer.OrdinalIgnoreCase);

        var scripts = LoadScripts();
        // 预先扫描全部脚本建立索引名到表名的映射，供 MySQL/SQL Server 重写 DROP INDEX IF EXISTS 使用。
        var indexTableMap = MigrationSqlDialect.BuildIndexTableMap(scripts.Select(x => x.Sql));
        var executed = 0;
        foreach (var script in scripts)
        {
            if (appliedMap.TryGetValue(script.Version, out var appliedChecksum))
            {
                if (!string.Equals(appliedChecksum, script.Checksum, StringComparison.OrdinalIgnoreCase))
                {
                    // 历史合并冲突曾导致 V025/V026/V027 版本记录与脚本内容错位（旧账号/机构脚本占用版本号），
                    // 这里对已知的旧版本错位执行幂等修复并刷新迁移历史校验和，避免已应用版本被跳过导致缺列启动失败。
                    if (await TryRepairLegacyConflictAsync(db, script, logger))
                    {
                        executed++;
                        continue;
                    }

                    // 已应用脚本内容被修改时只告警不重跑：迁移脚本上线后应视为不可变，重跑可能破坏存量数据；
                    // 该告警提示研发核对历史脚本是否被误改，并推动通过新增版本迁移而不是修改旧脚本。
                    logger.LogWarning(
                        "数据库迁移脚本 {Version} 已应用，但文件校验和与历史记录不一致，已跳过执行。",
                        script.Version);
                }

                continue;
            }

            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            // 每个脚本使用独立事务：迁移语句与历史表写入要么全部成功，要么整体回滚，避免出现“结构改了一半但没有历史记录”的半迁移状态。
            await db.Ado.BeginTranAsync();
            try
            {
                foreach (var statement in SplitStatements(script.Sql))
                {
                    // 非 SQLite 数据库先经方言适配层转换，再交给 Ado 执行；
                    // 索引条件 DDL 在 MySQL/SQL Server 上经改写后重复执行可能抛出索引冲突，按幂等语义忽略。
                    var translated = MigrationSqlDialect.TranslateStatement(
                        statement,
                        db.CurrentConnectionConfig.DbType,
                        indexTableMap);
                    try
                    {
                        await db.Ado.ExecuteCommandAsync(translated.Sql);
                    }
                    catch (Exception ex) when (translated.IgnoreIndexConflict && MigrationSqlDialect.IsIgnorableIndexError(ex))
                    {
                        logger.LogDebug(ex, "迁移脚本 {Version} 的索引操作已存在或无需删除，按幂等跳过", script.Version);
                    }
                }

                // 历史记录与迁移语句在同一事务内提交，保证幂等依据与库结构始终一致。
                await db.Ado.ExecuteCommandAsync(
                    "INSERT INTO sys_migration_history (version, name, checksum, applied_at, duration_ms) VALUES (@Version, @Name, @Checksum, @AppliedAt, @DurationMs)",
                    new
                    {
                        script.Version,
                        script.Name,
                        script.Checksum,
                        AppliedAt = DateTime.Now,
                        DurationMs = stopwatch.ElapsedMilliseconds
                    });
                await db.Ado.CommitTranAsync();
                executed++;
                logger.LogInformation("已应用数据库迁移 {Version} ({Name})，耗时 {ElapsedMs}ms",
                    script.Version, script.Name, stopwatch.ElapsedMilliseconds);
            }
            catch
            {
                // 任意语句失败都回滚当前版本并把原始异常继续抛出，阻止应用带着不一致的库结构启动。
                await db.Ado.RollbackTranAsync();
                throw;
            }
        }

        return executed;
    }

    /// <summary>
    /// 静态检查全部内嵌迁移脚本对 SQLite、PostgreSQL、MySQL、SQL Server 四种数据库方言的适配结果：
    /// 逐脚本逐语句调用 MigrationSqlDialect 转换，并校验转换后不再残留目标方言不支持的 SQLite 专属语法。
    /// 供命令行参数 --check-migration-dialects 与全量回归脚本调用，不连接实际数据库；返回 0 表示全部通过，1 表示存在不兼容语句。
    /// </summary>
    /// <param name="output">报告输出目标，未传时写入 Console.Out，便于测试捕获。</param>
    /// <returns>进程退出码：0 全部通过，1 存在无法适配的语句。</returns>
    public static int CheckDialectCompatibility(TextWriter? output = null)
    {
        var writer = output ?? Console.Out;
        var scripts = LoadScripts();
        var indexTableMap = MigrationSqlDialect.BuildIndexTableMap(scripts.Select(x => x.Sql));
        var dialects = new[] { DbType.Sqlite, DbType.PostgreSQL, DbType.MySql, DbType.SqlServer };
        var totalIssues = 0;
        foreach (var dialect in dialects)
        {
            var forbiddenPatterns = GetForbiddenPatterns(dialect);
            var dialectIssues = 0;
            foreach (var script in scripts)
            {
                foreach (var statement in SplitStatements(script.Sql))
                {
                    var translated = MigrationSqlDialect.TranslateStatement(statement, dialect, indexTableMap);
                    foreach (var pattern in forbiddenPatterns)
                    {
                        if (pattern.IsMatch(translated.Sql))
                        {
                            dialectIssues++;
                            totalIssues++;
                            var preview = translated.Sql.Length > 160 ? translated.Sql[..160] : translated.Sql;
                            writer.WriteLine($"[migration-dialect] {dialect} {script.Version} 残留不兼容语法 {pattern}: {preview.Replace('\n', ' ')}");
                        }
                    }
                }
            }

            writer.WriteLine($"[migration-dialect] {dialect}: 已检查 {scripts.Count} 个脚本，问题 {dialectIssues} 个");
        }

        if (totalIssues == 0)
        {
            writer.WriteLine("[migration-dialect] OK: 迁移脚本已兼容 Sqlite/Postgresql/MySql/SqlServer 静态方言检查");
            return 0;
        }

        writer.WriteLine($"[migration-dialect] FAILED: 共发现 {totalIssues} 处不兼容语句");
        return 1;
    }

    /// <summary>
    /// 返回目标数据库方言在转换后不允许残留的语法模式集合：
    /// 所有非 SQLite 方言禁止 AUTOINCREMENT；SQL Server 额外禁止 LIMIT 1、ADD COLUMN、IF [NOT] EXISTS 条件 DDL 与旧类型名；
    /// MySQL 禁止索引级 IF NOT EXISTS；PostgreSQL 禁止 DATETIME。SQLite 为源方言，仅做自增语法自检。
    /// </summary>
    private static List<Regex> GetForbiddenPatterns(DbType dialect)
    {
        var patterns = new List<Regex>();
        if (dialect == DbType.Sqlite)
        {
            return patterns;
        }

        patterns.Add(new Regex(@"\bAUTOINCREMENT\b", RegexOptions.IgnoreCase));
        if (dialect == DbType.PostgreSQL)
        {
            patterns.Add(new Regex(@"\bDATETIME\b", RegexOptions.IgnoreCase));
            // PostgreSQL 无 IFNULL 函数，翻译后不得残留
            patterns.Add(new Regex(@"\bIFNULL\s*\(", RegexOptions.IgnoreCase));
        }
        else if (dialect == DbType.MySql)
        {
            patterns.Add(new Regex(@"CREATE\s+(?:UNIQUE\s+)?INDEX\s+IF\s+NOT\s+EXISTS", RegexOptions.IgnoreCase));
            patterns.Add(new Regex(@"DROP\s+INDEX\s+IF\s+EXISTS", RegexOptions.IgnoreCase));
            // MySQL 的 CAST 不支持 VARCHAR(n) 目标类型，适配层需改写为 CHAR
            patterns.Add(new Regex(@"\bAS\s+VARCHAR\s*\(", RegexOptions.IgnoreCase));
        }
        else if (dialect == DbType.SqlServer)
        {
            patterns.Add(new Regex(@"\bLIMIT\s+1\b", RegexOptions.IgnoreCase));
            patterns.Add(new Regex(@"\bADD\s+COLUMN\b", RegexOptions.IgnoreCase));
            patterns.Add(new Regex(@"CREATE\s+TABLE\s+IF\s+NOT\s+EXISTS", RegexOptions.IgnoreCase));
            patterns.Add(new Regex(@"CREATE\s+(?:UNIQUE\s+)?INDEX\s+IF\s+NOT\s+EXISTS", RegexOptions.IgnoreCase));
            patterns.Add(new Regex(@"DROP\s+INDEX\s+IF\s+EXISTS", RegexOptions.IgnoreCase));
            patterns.Add(new Regex(@"\bDATETIME\b", RegexOptions.IgnoreCase));
            patterns.Add(new Regex(@"\bTEXT\b", RegexOptions.IgnoreCase));
            patterns.Add(new Regex(@"\bVARCHAR\s*\(", RegexOptions.IgnoreCase));
            // SQL Server 无 IFNULL 函数，翻译后不得残留
            patterns.Add(new Regex(@"\bIFNULL\s*\(", RegexOptions.IgnoreCase));
        }

        return patterns;
    }

    /// <summary>
    /// 尝试修复历史合并冲突造成的迁移版本错位状态：当 V025/V026/V027 在当前程序集中为菜单打印/账号租户/机构租户脚本，
    /// 但本地 sys_migration_history 中同版本号的校验和来自旧版冲突脚本时，按当前脚本补齐缺失结构或幂等重建索引，
    /// 并把迁移历史更新为当前脚本的名称与校验和，使后续启动校验恢复一致。仅 SQLite 本地冲突库会命中，其他数据库或无冲突时返回 false。
    /// </summary>
    /// <param name="db">已连接的 SqlSugar 客户端，用于检查表列、执行修复 SQL 与更新迁移历史。</param>
    /// <param name="script">当前读取到的内嵌迁移脚本元数据。</param>
    /// <param name="logger">日志记录器，用于记录自动修复告警信息。</param>
    /// <returns>完成修复并已刷新历史记录时返回 true；不属于已知历史冲突时返回 false 由调用方按原逻辑告警跳过。</returns>
    private static async Task<bool> TryRepairLegacyConflictAsync(ISqlSugarClient db, MigrationScript script, ILogger logger)
    {
        if (db.CurrentConnectionConfig.DbType != DbType.Sqlite) return false;

        var repaired = false;
        if (script.Version == "V025" && script.Name.Contains("菜单数据源绑定与打印模板结构化设计", StringComparison.Ordinal))
        {
            // 旧冲突库 V025 实际执行的是账号规则，当前 V025 菜单数据源/打印设计列缺失时按列补齐。
            if (!await TableHasColumnAsync(db, "sys_menu", "data_source_type"))
            {
                await db.Ado.ExecuteCommandAsync("ALTER TABLE sys_menu ADD COLUMN data_source_type VARCHAR(16) NULL");
            }
            if (!await TableHasColumnAsync(db, "sys_menu", "data_source_name"))
            {
                await db.Ado.ExecuteCommandAsync("ALTER TABLE sys_menu ADD COLUMN data_source_name VARCHAR(128) NULL");
            }
            if (!await TableHasColumnAsync(db, "sys_print_template", "menu_id"))
            {
                await db.Ado.ExecuteCommandAsync("ALTER TABLE sys_print_template ADD COLUMN menu_id INTEGER NULL");
            }
            if (!await TableHasColumnAsync(db, "sys_print_template", "layout_config"))
            {
                await db.Ado.ExecuteCommandAsync("ALTER TABLE sys_print_template ADD COLUMN layout_config TEXT NULL");
            }
            repaired = true;
        }
        else if (script.Version == "V026" && script.Name.Contains("租户账号规则", StringComparison.Ordinal))
        {
            // 旧冲突库 V026 实际执行的是机构编码规则，当前 V026 账号规则重新幂等执行可确保联合索引与默认租户到位。
            foreach (var statement in SplitStatements(script.Sql))
            {
                await db.Ado.ExecuteCommandAsync(statement);
            }
            repaired = true;
        }
        else if (script.Version == "V027" && script.Name.Contains("机构编码按租户唯一", StringComparison.Ordinal))
        {
            // 旧冲突库可能把机构编码脚本记录在 V026，当前 V027 幂等执行并刷新版本记录。
            foreach (var statement in SplitStatements(script.Sql))
            {
                await db.Ado.ExecuteCommandAsync(statement);
            }
            repaired = true;
        }

        if (!repaired) return false;

        await db.Ado.ExecuteCommandAsync(
            "UPDATE sys_migration_history SET name = @Name, checksum = @Checksum WHERE version = @Version",
            new { script.Name, script.Checksum, script.Version });
        logger.LogWarning("检测到历史迁移版本冲突，已自动修复 {Version} ({Name}) 并刷新迁移历史。", script.Version, script.Name);
        return true;
    }

    /// <summary>
    /// 检查 SQLite 指定数据表是否已存在指定列：通过 PRAGMA table_info 读取列清单，列名忽略大小写比较；
    /// 查询异常时返回 false 以让调用方尝试 ALTER TABLE 补齐，并向日志输出告警便于排查。
    /// </summary>
    private static async Task<bool> TableHasColumnAsync(ISqlSugarClient db, string tableName, string columnName)
    {
        try
        {
            var table = await db.Ado.GetDataTableAsync($"PRAGMA table_info({tableName})");
            foreach (System.Data.DataRow row in table.Rows)
            {
                if (string.Equals(Convert.ToString(row["name"]), columnName, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// 从当前程序集加载全部内嵌 SQL 迁移脚本并构造脚本描述列表。
    /// 仅处理资源名以 .sql 结尾且文件名匹配 V&lt;数字&gt;_&lt;描述&gt;.sql 的嵌入资源：按 UTF-8 读取内容，
    /// 取首个以 -- 开头的注释行作为展示名称（无注释则回退为文件名），版本号统一规范化为 V 加至少三位补零数字，
    /// 计算归一化后的 SHA-256 校验和，最后按版本号数值升序返回。
    /// 嵌入资源无法读取时抛出 InvalidOperationException。
    /// </summary>
    private static List<MigrationScript> LoadScripts()
    {
        var resourceNames = MigrationAssembly.GetManifestResourceNames()
            .Where(name => name.EndsWith(".sql", StringComparison.OrdinalIgnoreCase))
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var scripts = new List<MigrationScript>();
        foreach (var resourceName in resourceNames)
        {
            var resourceParts = resourceName.Split('.');
            // 清单资源名形如 Namespace.Folder.V1_xxx.sql，这里取最后两段还原文件名用于版本号匹配和展示。
            var sqlFileName = resourceParts.Length >= 2
                ? $"{resourceParts[^2]}.{resourceParts[^1]}"
                : resourceName;
            var match = VersionRegex.Match(sqlFileName);
            if (!match.Success)
            {
                continue;
            }

            using var stream = MigrationAssembly.GetManifestResourceStream(resourceName)
                ?? throw new InvalidOperationException($"无法读取迁移脚本资源：{resourceName}");
            using var reader = new StreamReader(stream, Encoding.UTF8);
            var sql = reader.ReadToEnd();
            var lines = sql.Replace("\r\n", "\n").Split('\n');
            var name = lines.FirstOrDefault(line => line.StartsWith("--", StringComparison.Ordinal))?.TrimStart('-', ' ').Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                name = sqlFileName;
            }

            // 版本号统一补零为 V001/V010，使版本字符串具备稳定可读的格式并作为历史表主键。
            var version = $"V{match.Groups["number"].Value.PadLeft(3, '0')}";
            scripts.Add(new MigrationScript(version, name, sqlFileName, sql, ComputeChecksum(sql)));
        }

        // 按数值排序而非字符串排序，避免 V10 被排在 V2 之前导致执行顺序错误。
        return scripts
            .OrderBy(x => int.Parse(x.Version[1..]))
            .ToList();
    }

    /// <summary>
    /// 计算迁移脚本 SQL 的校验和：先将 CRLF 统一为 LF 以消除不同操作系统检出差异，
    /// 再按 UTF-8 编码计算 SHA-256 并输出小写十六进制字符串，用于比对已应用脚本内容是否被修改。
    /// </summary>
    private static string ComputeChecksum(string sql)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(sql.Replace("\r\n", "\n")));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    /// <summary>
    /// 将迁移脚本按分号拆分为单条 SQL 语句，供 Ado 逐条执行。
    /// 拆分过程跟踪单引号字符串字面量（支持 '' 转义）与 -- 行注释：字符串内和注释内的分号不会触发拆分，
    /// 行注释内容会被丢弃；返回去除首尾空白后的非空语句，并包含末尾无分号的最后一条语句。
    /// 注意：该拆分器不支持块注释与存储过程/触发器体内含分号的复杂语法，迁移脚本应保持简单直白的 DDL/DML 语句。
    /// </summary>
    private static IEnumerable<string> SplitStatements(string sql)
    {
        var builder = new StringBuilder();
        var inSingleQuote = false;
        var inLineComment = false;

        for (var i = 0; i < sql.Length; i++)
        {
            var current = sql[i];
            var next = i + 1 < sql.Length ? sql[i + 1] : '\0';

            if (inLineComment)
            {
                if (current == '\n')
                {
                    inLineComment = false;
                }

                continue;
            }

            if (!inSingleQuote && current == '-' && next == '-')
            {
                // 遇到 -- 行注释：跳过注释标记并忽略直到行尾的所有字符。
                inLineComment = true;
                i++;
                continue;
            }

            if (current == '\'')
            {
                builder.Append(current);
                if (inSingleQuote && next == '\'')
                {
                    // SQL 中使用两个连续单引号表示字符串内的字面单引号，不能将其误判为字符串结束。
                    builder.Append(next);
                    i++;
                    continue;
                }

                inSingleQuote = !inSingleQuote;
                continue;
            }

            if (current == ';' && !inSingleQuote)
            {
                // 仅在字符串字面量之外的分号才作为语句分隔符。
                var statement = builder.ToString().Trim();
                if (statement.Length > 0)
                {
                    yield return statement;
                }

                builder.Clear();
                continue;
            }

            builder.Append(current);
        }

        var tail = builder.ToString().Trim();
        if (tail.Length > 0)
        {
            yield return tail;
        }
    }

    /// <summary>
    /// 查询 sys_migration_history 时使用的轻量投影类型，仅承载已应用迁移的版本号与校验和，
    /// 避免读取完整历史表字段；属性由 SqlSugar 按列别名 Version/Checksum 映射。
    /// </summary>
    private sealed class MigrationHistoryRow
    {
        /// <summary>
        /// 规范化的迁移版本号（如 V001），对应历史表 version 主键。
        /// </summary>
        public string Version { get; set; } = string.Empty;
        /// <summary>
        /// 该版本脚本应用时记录的 SHA-256 校验和，用于与当前内嵌脚本比对是否被修改。
        /// </summary>
        public string Checksum { get; set; } = string.Empty;
    }

    /// <summary>
    /// 迁移脚本的内存表示：Version 为规范化的 Vxxx 版本号，Name 为脚本首行注释描述（缺省为文件名），
    /// FileName 为原始脚本文件名，Sql 为完整脚本内容，Checksum 为归一化换行后的 SHA-256 校验和。
    /// </summary>
    private sealed record MigrationScript(string Version, string Name, string FileName, string Sql, string Checksum);
}
