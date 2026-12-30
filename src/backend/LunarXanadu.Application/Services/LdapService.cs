// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/LdapService.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.DirectoryServices.Protocols;
using System.Net;
using System.Security.Cryptography;
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

/// <summary>
/// LdapService：应用服务/处理器（src/backend/LunarXanadu.Application/Services/LdapService.cs）
/// </summary>
public class LdapService
{
    private readonly LdapSettings _settings;
    private readonly ISqlSugarClient _db;
    private readonly AuthService _authService;
    private readonly IPasswordHasher _passwordHasher;

    /// <summary>
    /// 构造函数：初始化 LdapService 实例及其依赖
    /// </summary>
    public LdapService(LdapSettings settings, ISqlSugarClient db, AuthService authService, IPasswordHasher passwordHasher)
    {
        _settings = settings;
        _db = db;
        _authService = authService;
        _passwordHasher = passwordHasher;
    }

    /// <summary>
    /// Enabled 属性：已启用
    /// </summary>
    public bool Enabled => _settings.Enabled;

    /// <summary>
    /// 登录（LdapService.LoginAsync）
    /// </summary>
    public async Task<LoginResult> LoginAsync(string username, string password, string? ip, string? userAgent, string? traceId)
    {
        if (!_settings.Enabled) throw new BusinessException("LDAP 登录未启用");
        var account = username.Trim();
        if (account.Length == 0 || password.Length == 0) throw new BusinessException("账号和密码不能为空");

        var (dn, attributes) = Authenticate(account, password);
        var user = await _db.Queryable<SysUser>().Where(x => x.Account == account && !x.IsDeleted).FirstAsync();
        if (user is null)
        {
            if (!_settings.AutoCreateUser) throw new BusinessException("LDAP 账号未绑定本地用户，请联系管理员");
            var displayName = attributes.TryGetValue("displayName", out var display) && !string.IsNullOrWhiteSpace(display)
                ? display
                : attributes.TryGetValue("cn", out var cn) && !string.IsNullOrWhiteSpace(cn) ? cn : account;
            user = new SysUser
            {
                Account = account,
                PasswordHash = _passwordHasher.Hash(Guid.NewGuid().ToString("N") + "Aa1!"),
                PasswordChangedTime = DateTime.Now,
                Name = displayName.Length > 64 ? displayName[..64] : displayName,
                Email = attributes.TryGetValue("mail", out var mail) ? mail : null,
                Phone = attributes.TryGetValue("mobile", out var mobile) ? mobile : null,
                Gender = 0,
                Status = 1,
                IsSuperAdmin = false,
                Remark = $"LDAP 自动创建（DN: {dn}）",
                CreateBy = "ldap",
                CreateTime = DateTime.Now
            };
            user.Id = await _db.Insertable(user).ExecuteReturnBigIdentityAsync();
        }

        if (user.Status != 1) throw new BusinessException("账号已被禁用", 403);
        return await _authService.LoginByExternalAsync(user.Id, ip, userAgent, traceId, "LDAP 登录成功");
    }

    private (string Dn, Dictionary<string, string> Attributes) Authenticate(string username, string password)
    {
        try
        {
            string dn;
            var attributes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrWhiteSpace(_settings.BindDn))
            {
                using var serviceConnection = CreateConnection();
                serviceConnection.Bind(new NetworkCredential(_settings.BindDn, _settings.BindPassword));
                var (foundDn, attrs) = SearchUser(serviceConnection, username);
                dn = foundDn;
                attributes = attrs;
                using var userConnection = CreateConnection();
                userConnection.Bind(new NetworkCredential(dn, password));
            }
            else if (!string.IsNullOrWhiteSpace(_settings.UserDnTemplate))
            {
                dn = string.Format(_settings.UserDnTemplate, EscapeDnValue(username));
                using var userConnection = CreateConnection();
                userConnection.Bind(new NetworkCredential(dn, password));
                try
                {
                    var (_, attrs) = SearchUser(userConnection, username);
                    attributes = attrs;
                }
                catch (LdapException)
                {
                    // 部分目录不允许普通用户搜索，使用模板 DN 绑定成功即可完成认证。
                }
            }
            else
            {
                throw new BusinessException("LDAP 未配置 BindDn 或 UserDnTemplate");
            }

            return (dn, attributes);
        }
        catch (BusinessException)
        {
            throw;
        }
        catch (LdapException ex)
        {
            throw new BusinessException($"LDAP 登录失败：{ex.Message}");
        }
        catch (Exception ex)
        {
            throw new BusinessException($"LDAP 服务连接失败：{ex.Message}");
        }
    }

    /// <summary>
    /// 创建 Connection（LdapService.CreateConnection）
    /// </summary>
    private LdapConnection CreateConnection()
    {
        LdapDirectoryIdentifier identifier = _settings.UseSsl
            ? new LdapDirectoryIdentifier(_settings.Host, _settings.Port, false, true)
            : new LdapDirectoryIdentifier(_settings.Host, _settings.Port);
        var connection = new LdapConnection(identifier)
        {
            AuthType = AuthType.Basic,
            Timeout = TimeSpan.FromSeconds(10)
        };
        connection.SessionOptions.ProtocolVersion = 3;
        return connection;
    }

    private (string Dn, Dictionary<string, string> Attributes) SearchUser(LdapConnection connection, string username)
    {
        if (string.IsNullOrWhiteSpace(_settings.BaseDn)) throw new BusinessException("LDAP 未配置 BaseDn");
        var filter = string.Format(_settings.UserSearchFilter, EscapeFilterValue(username));
        var request = new SearchRequest(_settings.BaseDn, filter, SearchScope.Subtree, "displayName", "cn", "mail", "mobile", "uid", "sAMAccountName");
        var response = (SearchResponse)connection.SendRequest(request);
        if (response.Entries.Count == 0) throw new BusinessException("LDAP 账号或密码错误");
        var entry = response.Entries[0];
        var attributes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (DirectoryAttribute attribute in entry.Attributes.Values)
        {
            var value = attribute[0]?.ToString();
            if (!string.IsNullOrWhiteSpace(value)) attributes[attribute.Name] = value;
        }

        return (entry.DistinguishedName, attributes);
    }

    /// <summary>
    /// 转义过滤器值（LdapService.EscapeFilterValue）
    /// </summary>
    private static string EscapeFilterValue(string value)
        => value.Replace("\\", "\\5c").Replace("(", "\\28").Replace(")", "\\29").Replace("*", "\\2a").Replace("\0", "\\00");

    /// <summary>
    /// 转义 DN 值（LdapService.EscapeDnValue）
    /// </summary>
    private static string EscapeDnValue(string value)
        => value.Replace("\\", "\\\\").Replace(",", "\\,").Replace("+", "\\+").Replace("\"", "\\\"").Replace("<", "\\<").Replace(">", "\\>").Replace(";", "\\;");
}
