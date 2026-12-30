// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Infrastructure/Data/DatabaseMigrationRunner.cs（基础设施：数据库、缓存、迁移、安全实现）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using SqlSugar;

namespace LunarXanadu.Infrastructure.Data;

/// <summary>
/// 显式数据库迁移执行器：按版本顺序执行内嵌 SQL 脚本，并写入 sys_migration_history。
/// </summary>
public static class DatabaseMigrationRunner
{
    private static readonly Regex VersionRegex = new("^V(?<number>\\d+)_.+\\.sql$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Assembly MigrationAssembly = typeof(DatabaseMigrationRunner).Assembly;

    /// <summary>
    /// 运行（DatabaseMigrationRunner.RunAsync）
    /// </summary>
    public static async Task<int> RunAsync(ISqlSugarClient db, ILogger logger, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(logger);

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
        var appliedMap = applied.ToDictionary(x => x.Version, x => x.Checksum, StringComparer.OrdinalIgnoreCase);

        var scripts = LoadScripts();
        var executed = 0;
        foreach (var script in scripts)
        {
            if (appliedMap.TryGetValue(script.Version, out var appliedChecksum))
            {
                if (!string.Equals(appliedChecksum, script.Checksum, StringComparison.OrdinalIgnoreCase))
                {
                    logger.LogWarning(
                        "数据库迁移脚本 {Version} 已应用，但文件校验和与历史记录不一致，已跳过执行。",
                        script.Version);
                }

                continue;
            }

            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            await db.Ado.BeginTranAsync();
            try
            {
                foreach (var statement in SplitStatements(script.Sql))
                {
                    await db.Ado.ExecuteCommandAsync(statement);
                }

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
                await db.Ado.RollbackTranAsync();
                throw;
            }
        }

        return executed;
    }

    /// <summary>
    /// 加载 Scripts（DatabaseMigrationRunner.LoadScripts）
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

            var version = $"V{match.Groups["number"].Value.PadLeft(3, '0')}";
            scripts.Add(new MigrationScript(version, name, sqlFileName, sql, ComputeChecksum(sql)));
        }

        return scripts
            .OrderBy(x => int.Parse(x.Version[1..]))
            .ToList();
    }

    /// <summary>
    /// 处理 ComputeChecksum 相关业务逻辑（DatabaseMigrationRunner.ComputeChecksum）
    /// </summary>
    private static string ComputeChecksum(string sql)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(sql.Replace("\r\n", "\n")));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    /// <summary>
    /// 处理 SplitStatements 相关业务逻辑（DatabaseMigrationRunner.SplitStatements）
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
                inLineComment = true;
                i++;
                continue;
            }

            if (current == '\'')
            {
                builder.Append(current);
                if (inSingleQuote && next == '\'')
                {
                    builder.Append(next);
                    i++;
                    continue;
                }

                inSingleQuote = !inSingleQuote;
                continue;
            }

            if (current == ';' && !inSingleQuote)
            {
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
    /// MigrationHistoryRow：类型定义（src/backend/LunarXanadu.Infrastructure/Data/DatabaseMigrationRunner.cs）
    /// </summary>
    private sealed class MigrationHistoryRow
    {
        /// <summary>
        /// Version 属性：版本
        /// </summary>
        public string Version { get; set; } = string.Empty;
        /// <summary>
        /// Checksum 属性：Checksum
        /// </summary>
        public string Checksum { get; set; } = string.Empty;
    }

    /// <summary>
    /// MigrationScript：记录类型（src/backend/LunarXanadu.Infrastructure/Data/DatabaseMigrationRunner.cs）
    /// </summary>
    private sealed record MigrationScript(string Version, string Name, string FileName, string Sql, string Checksum);
}
