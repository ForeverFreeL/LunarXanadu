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

        // 迁移历史表记录每个版本的应用时间、耗时与脚本校验和，是幂等判断与篡改检测的依据。
        await db.Ado.ExecuteCommandAsync(
            """
            CREATE TABLE IF NOT EXISTS sys_migration_history (
                version VARCHAR(32) PRIMARY KEY,
                name VARCHAR(256) NOT NULL,
                checksum VARCHAR(64) NOT NULL,
                applied_at DATETIME NOT NULL,
                duration_ms INTEGER NOT NULL
            )
            """);

        var applied = await db.Ado.SqlQueryAsync<MigrationHistoryRow>(
            "SELECT version AS Version, checksum AS Checksum FROM sys_migration_history");
        // 使用 OrdinalIgnoreCase 兼容不同数据库对版本号/校验和返回大小写不一致的情况。
        var appliedMap = applied.ToDictionary(x => x.Version, x => x.Checksum, StringComparer.OrdinalIgnoreCase);

        var scripts = LoadScripts();
        var executed = 0;
        foreach (var script in scripts)
        {
            if (appliedMap.TryGetValue(script.Version, out var appliedChecksum))
            {
                if (!string.Equals(appliedChecksum, script.Checksum, StringComparison.OrdinalIgnoreCase))
                {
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
                    await db.Ado.ExecuteCommandAsync(statement);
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
