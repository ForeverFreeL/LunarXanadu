using System.Data.Common;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Infrastructure.Data;

public static class SqlSugarSetup
{
    public static ISqlSugarClient Create(IServiceProvider serviceProvider)
    {
        var configuration = serviceProvider.GetRequiredService<IConfiguration>();
        var environment = serviceProvider.GetRequiredService<IWebHostEnvironment>();
        var logger = serviceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("SqlSugar");

        var dbTypeText = configuration["Database:DbType"] ?? "Sqlite";
        if (!Enum.TryParse<DbType>(dbTypeText, ignoreCase: true, out var dbType))
        {
            throw new InvalidOperationException($"不支持的数据库类型：{dbTypeText}");
        }

        var baseConnectionString = configuration.GetConnectionString("Default");
        if (string.IsNullOrWhiteSpace(baseConnectionString))
        {
            throw new InvalidOperationException("缺少连接字符串 ConnectionStrings:Default");
        }

        if (dbType == DbType.Sqlite)
        {
            baseConnectionString = ResolveSqlitePath(baseConnectionString, environment.ContentRootPath);
        }

        var connectionString = ResolveTenantConnectionString(baseConnectionString, dbType, environment, configuration["TenantDatabase:RootPath"]);
        return CreateClient(connectionString, dbType, environment.IsDevelopment(), logger);
    }

    public static SqlSugarClient CreateClient(string connectionString, DbType dbType, bool isDevelopment, ILogger logger)
    {
        var db = new SqlSugarClient(new ConnectionConfig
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

        db.Aop.OnLogExecuting = (sql, _) =>
        {
            if (isDevelopment)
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
        db.QueryFilter.AddTableFilter<ITenantEntity>(x => x.TenantId == TenantContext.CurrentTenantId);
        return db;
    }

    private static string ResolveTenantConnectionString(string baseConnectionString, DbType dbType, IWebHostEnvironment environment, string? tenantRootPath)
    {
        var tenantId = TenantContext.CurrentTenantId;
        if (tenantId <= 1)
        {
            return baseConnectionString;
        }

        using var control = new SqlSugarClient(new ConnectionConfig
        {
            ConnectionString = baseConnectionString,
            DbType = dbType,
            IsAutoCloseConnection = true,
            InitKeyType = InitKeyType.Attribute
        });
        var tenant = control.Queryable<SysTenant>()
            .Where(x => x.Id == tenantId && !x.IsDeleted)
            .Select(x => new { x.DbPath, x.Status })
            .First();
        if (tenant is null || tenant.Status != 1 || string.IsNullOrWhiteSpace(tenant.DbPath))
        {
            return baseConnectionString;
        }

        if (dbType != DbType.Sqlite)
        {
            // 非 SQLite 数据库：db_path 字段存放该租户的完整连接字符串。
            return tenant.DbPath;
        }

        var contentRoot = string.IsNullOrWhiteSpace(tenantRootPath)
            ? Path.GetFullPath(environment.ContentRootPath)
            : Path.GetFullPath(tenantRootPath);
        var fullPath = Path.IsPathRooted(tenant.DbPath)
            ? Path.GetFullPath(tenant.DbPath)
            : Path.GetFullPath(Path.Combine(contentRoot, tenant.DbPath));
        if (!fullPath.StartsWith(contentRoot, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("租户独立数据库路径超出允许范围");
        }

        if (!File.Exists(fullPath))
        {
            throw new InvalidOperationException("租户独立数据库文件不存在，请重新初始化租户独立数据库");
        }

        var builder = new DbConnectionStringBuilder { ConnectionString = baseConnectionString };
        builder["Data Source"] = fullPath;
        return builder.ConnectionString;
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
