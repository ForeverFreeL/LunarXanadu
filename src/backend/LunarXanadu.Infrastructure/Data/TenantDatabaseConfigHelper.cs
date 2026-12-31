// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Infrastructure/Data/TenantDatabaseConfigHelper.cs
// 主要职责：租户独立数据库配置相关的通用基础设施：
//   1. TenantSecretProtector：基于配置主密钥对数据库连接串等敏感信息进行 AES-GCM 加密/解密；
//   2. TenantDatabaseConfigHelper：解析 MySQL/PostgreSQL/SQLServer/SQLite 类型、构造连接串、
//      解析租户独立数据库连接（含 SQLite 相对路径边界校验）供 SqlSugarSetup 与租户目录统一复用。
// ------------------------------------------------------------
using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Infrastructure.Data;

/// <summary>
/// 租户配置敏感信息保护器：使用配置中的加密主密钥派生 AES-256 密钥，
/// 对租户数据库连接串进行 AES-GCM 认证加密，密文格式为 enc:v1:Base64(随机数+认证标签+密文)。
/// 主密钥优先取 Security:ConfigEncryptionKey，未配置时回退 Jwt:SecretKey。
/// </summary>
public static class TenantSecretProtector
{
    private const string Prefix = "enc:v1:";

    /// <summary>
    /// 从配置读取主密钥并派生 32 字节 AES 密钥。
    /// </summary>
    private static byte[] DeriveKey(IConfiguration configuration)
    {
        var rawKey = configuration["Security:ConfigEncryptionKey"];
        if (string.IsNullOrWhiteSpace(rawKey))
        {
            rawKey = configuration["Jwt:SecretKey"];
        }
        if (string.IsNullOrWhiteSpace(rawKey))
        {
            throw new InvalidOperationException("缺少配置加密主密钥（Security:ConfigEncryptionKey 或 Jwt:SecretKey）");
        }
        return SHA256.HashData(Encoding.UTF8.GetBytes(rawKey));
    }

    /// <summary>
    /// 加密明文敏感字符串，返回带 enc:v1: 前缀的密文。
    /// </summary>
    /// <param name="configuration">应用配置，用于派生加密密钥。</param>
    /// <param name="plainText">待加密明文。</param>
    /// <returns>可安全存入数据库的密文。</returns>
    public static string Protect(IConfiguration configuration, string plainText)
    {
        if (string.IsNullOrEmpty(plainText)) return plainText;
        var key = DeriveKey(configuration);
        var nonce = RandomNumberGenerator.GetBytes(12);
        var plainBytes = Encoding.UTF8.GetBytes(plainText);
        var cipherBytes = new byte[plainBytes.Length];
        var tag = new byte[16];
        using var aes = new AesGcm(key, 16);
        aes.Encrypt(nonce, plainBytes, cipherBytes, tag);
        var payload = new byte[nonce.Length + tag.Length + cipherBytes.Length];
        Buffer.BlockCopy(nonce, 0, payload, 0, nonce.Length);
        Buffer.BlockCopy(tag, 0, payload, nonce.Length, tag.Length);
        Buffer.BlockCopy(cipherBytes, 0, payload, nonce.Length + tag.Length, cipherBytes.Length);
        return Prefix + Convert.ToBase64String(payload);
    }

    /// <summary>
    /// 解密 TenantSecretProtector.Protect 生成的密文；缺少前缀或认证失败时抛出异常。
    /// </summary>
    /// <param name="configuration">应用配置，用于派生加密密钥。</param>
    /// <param name="protectedText">带 enc:v1: 前缀的密文。</param>
    /// <returns>原始明文字符串。</returns>
    public static string Unprotect(IConfiguration configuration, string protectedText)
    {
        if (!protectedText.StartsWith(Prefix, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("租户数据库连接配置格式无效");
        }
        var payload = Convert.FromBase64String(protectedText[Prefix.Length..]);
        if (payload.Length < 12 + 16)
        {
            throw new InvalidOperationException("租户数据库连接配置密文损坏");
        }
        var nonce = payload[..12];
        var tag = payload[12..28];
        var cipherBytes = payload[28..];
        var plainBytes = new byte[cipherBytes.Length];
        using var aes = new AesGcm(DeriveKey(configuration), 16);
        aes.Decrypt(nonce, cipherBytes, tag, plainBytes);
        return Encoding.UTF8.GetString(plainBytes);
    }
}

/// <summary>
/// 租户数据库连接解析结果：包含最终连接串与对应 SqlSugar 数据库类型。
/// </summary>
public sealed record TenantDatabaseConnection(string ConnectionString, DbType DbType, string DatabaseType, bool IndependentDatabase);

/// <summary>
/// 租户数据库配置辅助类：支持常见数据库 SQLite/MySQL/PostgreSQL/SQLServer 的类型解析、连接串构造与租户连接解析。
/// </summary>
public static class TenantDatabaseConfigHelper
{
    /// <summary>
    /// 规范化数据库类型文本：接受 Sqlite、MySql/MySQL、PostgreSQL/Postgres/Pgsql、SqlServer/MSSQL（忽略大小写），
    /// 其他数据库类型（Oracle、达梦等小众数据库）明确拒绝。
    /// </summary>
    /// <param name="databaseType">前端提交的数据库类型文本。</param>
    /// <returns>规范化后的类型名称。</returns>
    public static string Canonicalize(string? databaseType)
    {
        var text = (databaseType ?? string.Empty).Trim();
        return text.ToLowerInvariant() switch
        {
            "sqlite" => "Sqlite",
            "mysql" => "MySql",
            "postgresql" or "postgres" or "pgsql" => "PostgreSQL",
            "sqlserver" or "mssql" => "SqlServer",
            _ => throw new BusinessException("仅支持 Sqlite、MySql、PostgreSQL、SqlServer 数据库类型")
        };
    }

    /// <summary>
    /// 将规范化类型名称解析为 SqlSugar DbType 枚举。
    /// </summary>
    /// <param name="databaseType">数据库类型文本。</param>
    /// <returns>SqlSugar 数据库类型。</returns>
    public static DbType ParseDbType(string? databaseType)
        => Canonicalize(databaseType) switch
        {
            "Sqlite" => DbType.Sqlite,
            "MySql" => DbType.MySql,
            "PostgreSQL" => DbType.PostgreSQL,
            _ => DbType.SqlServer
        };

    /// <summary>
    /// 按前端结构化参数构造非 SQLite 数据库连接字符串：校验主机、库名、账号、密码与端口范围，
    /// 使用 DbConnectionStringBuilder 安全组装避免连接串注入。
    /// </summary>
    /// <param name="request">数据库配置请求。</param>
    /// <param name="databaseType">已规范化数据库类型。</param>
    /// <returns>可直接用于 SqlSugarClient 的连接字符串。</returns>
    public static string BuildConnectionString(SaveTenantDatabaseRequest request, string databaseType)
    {
        var host = request.Host?.Trim();
        var database = request.DatabaseName?.Trim();
        var username = request.Username?.Trim();
        var password = request.Password ?? string.Empty;
        if (string.IsNullOrWhiteSpace(host)) throw new BusinessException("数据库主机不能为空");
        if (string.IsNullOrWhiteSpace(database)) throw new BusinessException("数据库名称不能为空");
        if (string.IsNullOrWhiteSpace(username)) throw new BusinessException("数据库用户名不能为空");
        if (string.IsNullOrEmpty(password)) throw new BusinessException("数据库密码不能为空");

        var defaultPort = databaseType switch { "MySql" => 3306, "PostgreSQL" => 5432, _ => 1433 };
        var port = request.Port ?? defaultPort;
        if (port < 1 || port > 65535) throw new BusinessException("数据库端口必须在 1-65535 之间");

        var builder = new DbConnectionStringBuilder();
        if (databaseType == "MySql")
        {
            builder["Server"] = host;
            builder["Port"] = port;
            builder["Database"] = database;
            builder["Uid"] = username;
            builder["Pwd"] = password;
            builder["CharSet"] = "utf8mb4";
        }
        else if (databaseType == "PostgreSQL")
        {
            builder["Host"] = host;
            builder["Port"] = port;
            builder["Database"] = database;
            builder["Username"] = username;
            builder["Password"] = password;
            if (!string.IsNullOrWhiteSpace(request.Schema)) builder["Search Path"] = request.Schema.Trim();
        }
        else
        {
            builder["Server"] = port == 1433 ? host : $"{host},{port}";
            builder["Database"] = database;
            builder["User ID"] = username;
            builder["Password"] = password;
            builder["TrustServerCertificate"] = "true";
            builder["Encrypt"] = "false";
        }
        return builder.ConnectionString;
    }

    /// <summary>
    /// 解析指定租户的数据库连接与类型：租户 0/1 使用主库连接；其他租户查询主库 sys_tenant 的独立数据库配置：
    /// 非 SQLite 独立库解密 db_connection 并按 db_type 返回；SQLite 独立库按 tenantRootPath 解析 db_path 并校验文件存在与路径边界；
    /// 未配置或租户停用时回退主库连接。主库连接本身通过默认类型与默认连接串传入。
    /// </summary>
    /// <param name="configuration">应用配置，用于解密租户连接串与读取租户库根目录。</param>
    /// <param name="baseConnectionString">主库已规范化的连接字符串。</param>
    /// <param name="defaultDbType">主库 SqlSugar 数据库类型。</param>
    /// <param name="contentRootPath">应用内容根目录，用于解析缺省租户库根目录。</param>
    /// <param name="tenantRootPath">配置的租户独立库根目录，可空。</param>
    /// <param name="tenantId">目标租户主键。</param>
    /// <returns>解析后的连接字符串与数据库类型。</returns>
    public static TenantDatabaseConnection ResolveTenantConnection(
        IConfiguration configuration,
        string baseConnectionString,
        DbType defaultDbType,
        string contentRootPath,
        string? tenantRootPath,
        long tenantId)
    {
        var defaultName = defaultDbType switch
        {
            DbType.Sqlite => "Sqlite",
            DbType.MySql => "MySql",
            DbType.PostgreSQL => "PostgreSQL",
            _ => "SqlServer"
        };
        if (tenantId <= 1)
        {
            return new TenantDatabaseConnection(baseConnectionString, defaultDbType, defaultName, false);
        }

        using var control = new SqlSugarClient(new ConnectionConfig
        {
            ConnectionString = baseConnectionString,
            DbType = defaultDbType,
            IsAutoCloseConnection = true,
            InitKeyType = InitKeyType.Attribute
        });
        var tenant = control.Queryable<SysTenant>()
            .Where(x => x.Id == tenantId && !x.IsDeleted)
            .Select(x => new { x.DbPath, x.DbType, x.DbConnection, x.Status })
            .First();
        if (tenant is null || tenant.Status != 1)
        {
            return new TenantDatabaseConnection(baseConnectionString, defaultDbType, defaultName, false);
        }

        // 非 SQLite 独立库：读取加密连接串与类型标识，解密后直接返回。
        if (!string.IsNullOrWhiteSpace(tenant.DbConnection))
        {
            var typeName = string.IsNullOrWhiteSpace(tenant.DbType) ? "Sqlite" : Canonicalize(tenant.DbType);
            var dbType = ParseDbType(typeName);
            var connectionString = TenantSecretProtector.Unprotect(configuration, tenant.DbConnection);
            return new TenantDatabaseConnection(connectionString, dbType, typeName, true);
        }

        if (string.IsNullOrWhiteSpace(tenant.DbPath))
        {
            return new TenantDatabaseConnection(baseConnectionString, defaultDbType, defaultName, false);
        }

        // 旧数据兼容：非 SQLite 类型未配置 db_connection 时，db_path 曾直接保存完整连接串。
        var legacyTypeName = string.IsNullOrWhiteSpace(tenant.DbType) ? defaultName : Canonicalize(tenant.DbType);
        if (legacyTypeName != "Sqlite")
        {
            return new TenantDatabaseConnection(tenant.DbPath, ParseDbType(legacyTypeName), legacyTypeName, true);
        }

        var root = string.IsNullOrWhiteSpace(tenantRootPath)
            ? Path.GetFullPath(contentRootPath)
            : Path.GetFullPath(tenantRootPath);
        var fullPath = Path.IsPathRooted(tenant.DbPath)
            ? Path.GetFullPath(tenant.DbPath)
            : Path.GetFullPath(Path.Combine(root, tenant.DbPath));
        if (!fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("租户独立数据库路径超出允许范围");
        }
        if (!File.Exists(fullPath))
        {
            throw new InvalidOperationException("租户独立数据库文件不存在，请重新初始化租户独立数据库");
        }

        var sqliteBuilder = new DbConnectionStringBuilder();
        if (defaultDbType == DbType.Sqlite && !string.IsNullOrWhiteSpace(baseConnectionString))
        {
            sqliteBuilder.ConnectionString = baseConnectionString;
        }
        sqliteBuilder["Data Source"] = fullPath;
        return new TenantDatabaseConnection(sqliteBuilder.ConnectionString, DbType.Sqlite, "Sqlite", true);
    }

    /// <summary>
    /// 校验并构造租户 SQLite 数据库文件路径：基于租户根目录拼接 Data/tenants/tenant_{租户ID}_{安全编码}.db，
    /// 过滤编码中的非字母数字/下划线/连字符并做目录穿越校验，返回相对路径、绝对路径与连接字符串。
    /// </summary>
    /// <param name="tenantId">租户主键。</param>
    /// <param name="tenantCode">租户编码。</param>
    /// <param name="contentRootPath">应用内容根目录。</param>
    /// <param name="tenantRootPath">配置的租户库根目录，可空。</param>
    /// <returns>SQLite 相对路径、绝对路径与连接字符串。</returns>
    public static (string RelativePath, string FullPath, string ConnectionString) BuildSqliteLocation(
        long tenantId,
        string tenantCode,
        string contentRootPath,
        string? tenantRootPath)
    {
        var safeCode = string.Concat((tenantCode ?? string.Empty).Where(ch => char.IsLetterOrDigit(ch) || ch is '_' or '-'));
        if (safeCode.Length == 0) safeCode = "tenant";
        var relativePath = $"Data/tenants/tenant_{tenantId}_{safeCode}.db";
        var root = string.IsNullOrWhiteSpace(tenantRootPath)
            ? Path.GetFullPath(contentRootPath)
            : Path.GetFullPath(tenantRootPath);
        var fullPath = Path.GetFullPath(Path.Combine(root, relativePath));
        if (!fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessException("租户独立数据库路径不合法");
        }
        return (relativePath, fullPath, $"Data Source={fullPath}");
    }
}
