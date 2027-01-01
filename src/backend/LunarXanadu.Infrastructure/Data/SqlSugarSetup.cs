// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Infrastructure/Data/SqlSugarSetup.cs
// 主要职责：负责 SqlSugar 客户端创建与配置：解析数据库类型和连接字符串、将 SQLite 相对路径解析为内容根目录下的绝对路径、
//           按当前租户解析独立（或默认）数据库连接串，并注册开发环境 SQL 日志、TenantId 自动填充、全局租户查询过滤、
//           PostgreSQL 布尔参数按 BIGINT 0/1 适配等 AOP 设置。
// ------------------------------------------------------------
using System.Data.Common;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Infrastructure.Data;

/// <summary>
/// SqlSugar 配置与创建工具：从 DI 读取 Database:DbType、ConnectionStrings:Default 等配置创建 ISqlSugarClient。
/// 支持 SQLite 路径规范化、按 TenantContext 当前租户切换到 sys_tenant 中登记的独立库连接串（SQLite 路径受租户库根目录约束），
/// 并在客户端上启用多租户数据自动填充与查询过滤、开发环境 SQL 调试日志。
/// </summary>
public static class SqlSugarSetup
{
    /// <summary>
    /// PostgreSQL 下匹配 SQL 中独立的布尔字面量 true/false（排除单引号字符串与双引号标识符内部），
    /// 用于将 SqlSugar 生成的布尔比较条件（如 NOT("is_deleted"=true)）转换为 bigint 兼容的 1/0。
    /// </summary>
    private static readonly Regex PgBooleanLiteralRegex = new(
        @"(?<![A-Za-z0-9_""'])\b(?<value>true|false)\b(?![A-Za-z0-9_""'])",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// 从 DI 容器解析 IConfiguration、IWebHostEnvironment、ILoggerFactory 并创建 SqlSugarClient。
    /// 数据库类型取自 Database:DbType（默认 Sqlite，不支持的值抛出 InvalidOperationException）；
    /// 连接字符串取自 ConnectionStrings:Default（缺失或空白抛出 InvalidOperationException）。
    /// SQLite 连接串会先把相对 Data Source 解析到内容根目录并创建目录；随后结合 TenantContext.CurrentTenantId
    /// 决定使用默认库还是租户独立库，最后按环境（是否开发环境决定 SQL 日志）创建客户端。
    /// </summary>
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

        // 解析当前租户的独立数据库配置：支持 SQLite 文件、MySQL/PostgreSQL/SQLServer 独立连接（按租户类型动态切换）。
        var resolved = TenantDatabaseConfigHelper.ResolveTenantConnection(
            configuration,
            baseConnectionString,
            dbType,
            environment.ContentRootPath,
            configuration["TenantDatabase:RootPath"],
            TenantContext.CurrentTenantId);
        // 传入当前登录用户上下文，供 AOP 在写入业务实体时自动填充创建人账号、创建人用户 ID 与机构快照。
        var currentUser = serviceProvider.GetService<ICurrentUser>();
        return CreateClient(resolved.ConnectionString, resolved.DbType, environment.IsDevelopment(), logger, currentUser);
    }

    /// <summary>
    /// 解析指定数据库类型配置：读取 Database:DbType（默认 Sqlite），配置为无法识别的类型时抛出 InvalidOperationException。
    /// 供按租户创建独立客户端的目录服务与请求级客户端创建共用同一解析口径。
    /// </summary>
    /// <param name="configuration">应用配置，读取 Database:DbType。</param>
    /// <returns>解析后的 SqlSugar 数据库类型。</returns>
    public static DbType ResolveDbType(IConfiguration configuration)
    {
        var dbTypeText = configuration["Database:DbType"] ?? "Sqlite";
        if (!Enum.TryParse<DbType>(dbTypeText, ignoreCase: true, out var dbType))
        {
            throw new InvalidOperationException($"不支持的数据库类型：{dbTypeText}");
        }
        return dbType;
    }

    /// <summary>
    /// 构造默认主库连接串：读取 ConnectionStrings:Default，缺失或空白时抛出 InvalidOperationException；
    /// SQLite 下将相对 Data Source 解析到内容根目录并确保目录存在。
    /// </summary>
    /// <param name="configuration">应用配置，读取 ConnectionStrings:Default。</param>
    /// <param name="dbType">已解析的数据库类型，用于判断是否需要规范化 SQLite 路径。</param>
    /// <param name="environment">Web 托管环境，提供内容根目录。</param>
    /// <returns>可直接用于创建 SqlSugar 客户端的默认主库连接串。</returns>
    public static string ResolveMainConnectionString(IConfiguration configuration, DbType dbType, IWebHostEnvironment environment)
    {
        var baseConnectionString = configuration.GetConnectionString("Default");
        if (string.IsNullOrWhiteSpace(baseConnectionString))
        {
            throw new InvalidOperationException("缺少连接字符串 ConnectionStrings:Default");
        }
        return dbType == DbType.Sqlite ? ResolveSqlitePath(baseConnectionString, environment.ContentRootPath) : baseConnectionString;
    }

    /// <summary>
    /// 按指定租户创建独立的 SqlSugar 客户端：使用同一套数据库类型与主库连接配置解析规则，
    /// 根据租户的 DbPath 判断是否切换到独立库连接串，并挂载相同的 AOP（自动填充 TenantId、全局租户查询过滤）。
    /// 调用方负责在合适的 TenantContext 作用域内使用并释放客户端；本方法自身不修改全局 TenantContext。
    /// </summary>
    /// <param name="configuration">应用配置，读取数据库类型、默认连接串与租户库根目录。</param>
    /// <param name="environment">Web 托管环境，提供内容根目录与开发环境判定。</param>
    /// <param name="loggerFactory">日志工厂，用于创建 SqlSugar SQL 日志记录器。</param>
    /// <param name="tenantId">目标租户主键；小于等于 1 时直接使用默认主库。</param>
    /// <returns>绑定到目标租户数据库连接的 SqlSugar 客户端。</returns>
    public static SqlSugarClient CreateClientForTenant(
        IConfiguration configuration,
        IWebHostEnvironment environment,
        ILoggerFactory loggerFactory,
        long tenantId)
    {
        var dbType = ResolveDbType(configuration);
        var baseConnectionString = ResolveMainConnectionString(configuration, dbType, environment);
        var resolved = TenantDatabaseConfigHelper.ResolveTenantConnection(
            configuration,
            baseConnectionString,
            dbType,
            environment.ContentRootPath,
            configuration["TenantDatabase:RootPath"],
            tenantId);
        var logger = loggerFactory.CreateLogger("SqlSugar");
        return CreateClient(resolved.ConnectionString, resolved.DbType, environment.IsDevelopment(), logger);
    }

    /// <summary>
    /// 按给定连接串与数据库类型创建 SqlSugarClient。配置自动关闭连接与实体特性主键映射；
    /// SQLite 下将自增主键列类型修正为 INTEGER 以兼容 AUTOINCREMENT 语法要求（默认会生成 bigint）；
    /// 同时挂载 AOP：开发环境输出执行 SQL 的 Debug 日志、写入实体时自动填充 TenantId 字段，
    /// 并为实现 ITenantEntity 的实体添加 TenantId 等于当前租户的全局查询过滤。
    /// </summary>
    public static SqlSugarClient CreateClient(string connectionString, DbType dbType, bool isDevelopment, ILogger logger, ICurrentUser? currentUser = null)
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
                    // SQLite 的 AUTOINCREMENT 只允许用于 INTEGER PRIMARY KEY，而 CodeFirst 默认把 long 生成为 bigint；
                    // 这里在 SQLite 下把自增主键列类型统一修正为 INTEGER，保证建表语句与自增行为正确。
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
            // 仅在开发环境输出执行的 SQL，避免生产环境日志量膨胀以及敏感参数/数据泄漏。
            if (isDevelopment)
            {
                logger.LogDebug("SQL: {Sql}", sql);
            }
        };
        // PostgreSQL 布尔参数适配：所有实体布尔属性对应的迁移列统一按 BIGINT（0/1）存储，与 SQLite/MySQL 保持一致，
        // 但 SqlSugar 默认把 C# bool 按 PostgreSQL boolean 参数传入，赋值给 BIGINT 列会报类型不匹配（42804）；
        // 这里在 SQL 执行前把布尔参数转换为 1/0 的 Int64，并把批量插入内联的 'True'/'False' 字符字面量替换为 1/0，
        // 覆盖单条/批量插入、更新与条件查询中的全部布尔值。
        if (dbType == DbType.PostgreSQL)
        {
            db.Aop.OnExecutingChangeSql = (sql, pars) =>
            {
                if (pars is not null)
                {
                    foreach (var parameter in pars)
                    {
                        if (parameter.Value is bool boolean)
                        {
                            parameter.Value = boolean ? 1L : 0L;
                            parameter.DbType = System.Data.DbType.Int64;
                        }
                    }
                }

                // SqlSugar 对批量 Insertable(List) 会把 C# bool 实体属性直接内联为 'True' / 'False' 字符串字面量，
                // 而项目所有实体布尔列按 BIGINT(0/1) 存储；这里统一替换为 1/0 以避免 PostgreSQL 22P02 数值语法错误。
                if (sql is not null && (sql.Contains("'True'") || sql.Contains("'False'")))
                {
                    sql = sql.Replace("'True'", "1").Replace("'False'", "0");
                }

                // SqlSugar 的 LINQ 否定布尔条件会生成 NOT ( "is_deleted"=true ) 等未加引号的布尔字面量，
                // PostgreSQL 不允许 bigint 与 boolean 直接比较（42883），这里将独立的 true/false 转为 1/0。
                if (sql is not null && (sql.Contains("true", StringComparison.OrdinalIgnoreCase) || sql.Contains("false", StringComparison.OrdinalIgnoreCase)))
                {
                    sql = PgBooleanLiteralRegex.Replace(
                        sql,
                        match => string.Equals(match.Groups["value"].Value, "true", StringComparison.OrdinalIgnoreCase) ? "1" : "0");
                }

                return new System.Collections.Generic.KeyValuePair<string, SugarParameter[]>(sql ?? string.Empty, pars ?? System.Array.Empty<SugarParameter>());
            };
        }
        db.Aop.DataExecuting = (_, entityInfo) =>
        {
            // 插入/更新实体时自动把当前请求租户写入 TenantId 字段，防止调用方漏填导致跨租户数据污染。
            if (entityInfo.PropertyName == "TenantId")
            {
                entityInfo.SetValue(TenantContext.CurrentTenantId);
                return;
            }

            // 无登录上下文（启动种子、后台服务或匿名回调）时只填充租户，不覆盖业务代码显式传入的审计字段。
            if (currentUser is null)
            {
                return;
            }

            var isInsert = entityInfo.OperationType == DataFilterType.InsertByObject;
            var isUpdate = entityInfo.OperationType == DataFilterType.UpdateByObject;
            var account = currentUser.Account;
            var hasAccount = !string.IsNullOrWhiteSpace(account);
            switch (entityInfo.PropertyName)
            {
                case "CreateBy" when isInsert && hasAccount:
                    entityInfo.SetValue(account);
                    break;
                case "CreateTime" when isInsert:
                    // 未显式赋值时补齐当前时间，避免默认值 DateTime.MinValue 写入数据库。
                    if (entityInfo.EntityValue is not DateTime createTime || createTime == default)
                    {
                        entityInfo.SetValue(DateTime.Now);
                    }
                    break;
                case "UpdateBy" when isUpdate && hasAccount:
                    entityInfo.SetValue(account);
                    break;
                case "UpdateTime" when isUpdate:
                    entityInfo.SetValue(DateTime.Now);
                    break;
                case "CreatorId" when isInsert:
                    // 创建人用户与机构快照由登录上下文强制写入，防止客户端伪造数据归属。
                    entityInfo.SetValue(currentUser.UserId ?? 0L);
                    break;
                case "CreatorOrgId" when isInsert:
                    entityInfo.SetValue(currentUser.OrgId ?? 0L);
                    break;
            }
        };
        // 查询实现 ITenantEntity 的表时自动追加 TenantId 等于当前租户的全局条件，实现租户间数据隔离。
        db.QueryFilter.AddTableFilter<ITenantEntity>(x => x.TenantId == TenantContext.CurrentTenantId);
        return db;
    }

    /// <summary>
    /// 根据指定租户编号解析当前请求应使用的连接字符串。
    /// 租户 ID 小于等于 1（未设置租户或平台默认租户）时直接返回默认连接串；
    /// 否则使用默认库查询 sys_tenant 中未删除、已启用（Status=1）且 DbPath 非空的记录：
    /// 非 SQLite 库将 DbPath 视为该租户的完整连接字符串直接返回；
    /// SQLite 库将 DbPath 解析为受 TenantDatabase:RootPath（缺省为内容根目录）约束的文件路径，
    /// 校验路径未越出租户库根目录且数据库文件已存在后，替换默认连接串中的 Data Source。
    /// 租户不存在、已停用或未配置 DbPath 时回退默认连接串；
    /// 路径逃逸根目录或租户独立库文件不存在时抛出 InvalidOperationException。
    /// </summary>
    /// <param name="baseConnectionString">已将 SQLite 相对路径解析为绝对路径的默认连接串。</param>
    /// <param name="dbType">数据库类型，决定 DbPath 是文件路径还是完整连接串。</param>
    /// <param name="environment">Web 托管环境，提供默认租户库根目录。</param>
    /// <param name="tenantRootPath">配置的租户独立库根目录，为空时回退内容根目录。</param>
    /// <param name="tenantId">需要解析连接串的租户主键。</param>
    private static string ResolveTenantConnectionString(string baseConnectionString, DbType dbType, IWebHostEnvironment environment, string? tenantRootPath, long tenantId)
    {
        // 租户 0 表示未设置租户上下文，租户 1 视为平台默认租户，二者均使用默认连接串。
        if (tenantId <= 1)
        {
            return baseConnectionString;
        }

        // 通过默认库读取租户元数据，以定位该租户是否配置了独立数据库。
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
        // 租户不存在、已停用或未配置独立库时回退默认库，保持系统租户与单库部署场景兼容。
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
        // 对规范化后的完整路径做前缀校验，阻断通过 .. 或绝对路径逃逸出租户库根目录。
        if (!fullPath.StartsWith(contentRoot, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("租户独立数据库路径超出允许范围");
        }

        // 租户独立库应由初始化流程预先创建，缺失时拒绝静默回退到默认库，避免数据被写入错误数据库。
        if (!File.Exists(fullPath))
        {
            throw new InvalidOperationException("租户独立数据库文件不存在，请重新初始化租户独立数据库");
        }

        var builder = new DbConnectionStringBuilder { ConnectionString = baseConnectionString };
        // 仅替换 Data Source，保留基础连接串中的其他 SQLite 参数（如 Mode、Cache 等）。
        builder["Data Source"] = fullPath;
        return builder.ConnectionString;
    }

    /// <summary>
    /// 将 SQLite 连接字符串中的相对 Data Source 解析为相对于 contentRootPath 的绝对路径，
    /// 并自动创建数据库文件所在目录，最后回写解析后的连接字符串。
    /// Data Source 缺失、为 :memory:（内存库）或已是绝对路径时原样返回连接字符串。
    /// </summary>
    private static string ResolveSqlitePath(string connectionString, string contentRootPath)
    {
        var builder = new DbConnectionStringBuilder { ConnectionString = connectionString };
        if (!builder.TryGetValue("Data Source", out var value) || value is not string dataSource || string.IsNullOrWhiteSpace(dataSource))
        {
            return connectionString;
        }

        // 内存库与已绝对路径无需改写，直接沿用原连接串。
        if (string.Equals(dataSource, ":memory:", StringComparison.OrdinalIgnoreCase) || Path.IsPathRooted(dataSource))
        {
            return connectionString;
        }

        var fullPath = Path.GetFullPath(Path.Combine(contentRootPath, dataSource));
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            // 首次启动时数据库所在目录可能尚未创建，提前建目录避免 SQLite 打开连接失败。
            Directory.CreateDirectory(directory);
        }

        builder["Data Source"] = fullPath;
        return builder.ConnectionString;
    }
}
