using System.Data.Common;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SqlSugar;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Infrastructure.Data;

public static class SqlSugarSetup
{
    public static ISqlSugarClient Create(IServiceProvider serviceProvider)
    {
        var configuration = serviceProvider.GetRequiredService<IConfiguration>();
        var environment = serviceProvider.GetRequiredService<IWebHostEnvironment>();

        var dbTypeText = configuration["Database:DbType"] ?? "Sqlite";
        if (!Enum.TryParse<DbType>(dbTypeText, ignoreCase: true, out var dbType))
        {
            throw new InvalidOperationException($"不支持的数据库类型：{dbTypeText}");
        }

        var connectionString = configuration.GetConnectionString("Default");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("缺少连接字符串 ConnectionStrings:Default");
        }

        if (dbType == DbType.Sqlite)
        {
            connectionString = ResolveSqlitePath(connectionString, environment.ContentRootPath);
        }

        var db = new SqlSugarScope(new ConnectionConfig
        {
            ConnectionString = connectionString,
            DbType = dbType,
            IsAutoCloseConnection = true,
            InitKeyType = InitKeyType.Attribute,
            ConfigureExternalServices = new ConfigureExternalServices
            {
                EntityService = (_, column) =>
                {
                    // SQLite 的 AUTOINCREMENT 只允许用于 INTEGER PRIMARY KEY，CodeFirst 默认给 long 生成 bigint。
                    if (dbType == DbType.Sqlite && column.IsPrimarykey && column.IsIdentity)
                    {
                        column.DataType = "INTEGER";
                    }
                }
            },
            MoreSettings = new ConnMoreSettings
            {
                IsAutoRemoveDataCache = true
            }
        });

        var logger = serviceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("SqlSugar");
        db.Aop.OnLogExecuting = (sql, _) =>
        {
            if (environment.IsDevelopment())
            {
                logger.LogDebug("SQL: {Sql}", sql);
            }
        };
        db.Aop.DataExecuting = (_, entityInfo) =>
        {
            if (entityInfo.PropertyName == "TenantId")
            {
                entityInfo.SetValue(TenantContext.CurrentTenantId);
            }
        };
        db.QueryFilter.AddTableFilter<LunarXanadu.Core.Entities.ITenantEntity>(
            x => x.TenantId == TenantContext.CurrentTenantId);

        return db;
    }

    private static string ResolveSqlitePath(string connectionString, string contentRootPath)
    {
        var builder = new DbConnectionStringBuilder { ConnectionString = connectionString };
        if (!builder.TryGetValue("Data Source", out var value) || value is not string dataSource || string.IsNullOrWhiteSpace(dataSource))
        {
            return connectionString;
        }

        if (string.Equals(dataSource, ":memory:", StringComparison.OrdinalIgnoreCase) || Path.IsPathRooted(dataSource))
        {
            return connectionString;
        }

        var fullPath = Path.GetFullPath(Path.Combine(contentRootPath, dataSource));
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        builder["Data Source"] = fullPath;
        return builder.ConnectionString;
    }
}
