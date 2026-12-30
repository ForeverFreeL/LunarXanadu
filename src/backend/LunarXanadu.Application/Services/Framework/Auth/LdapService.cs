// ------------------------------------------------------------
// 文件说明：LdapService.cs 负责 LDAPv3 目录账号登录：支持“服务账号绑定 + 搜索用户 DN + 用户 DN 二次绑定”的搜索模式，
//          以及按 UserDnTemplate 直接拼接 DN 绑定的模板模式；认证通过后按配置自动创建本地用户并交由 AuthService 签发令牌。
// 安全说明：用户名进入搜索过滤器与 DN 前分别做 RFC 4515/4514 转义，防止 LDAP 注入。
// ------------------------------------------------------------
using System.DirectoryServices.Protocols;
using System.Net;
using System.Security.Cryptography;
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Framework.Auth;

/// <summary>
/// LDAP 目录认证服务。按 LdapSettings 决定是否启用：配置 BindDn 时先用服务账号绑定并搜索用户真实 DN，
/// 再用该 DN 与用户密码进行第二次绑定以验证身份并读取 displayName/mail/mobile 等属性；
/// 未配置 BindDn 但配置 UserDnTemplate 时直接套用模板生成 DN 绑定，搜索失败不影响认证。
/// 认证成功后查找本地绑定用户，不存在且允许自动建号时创建本地 SysUser，最后调用 AuthService 完成令牌签发和登录审计。
/// </summary>
public class LdapService
{
    /// <summary>LDAP 连接与目录结构配置：启用开关、主机端口、SSL、BindDn/BindPassword、BaseDn、搜索过滤器、DN 模板与自动建号开关。</summary>
    private readonly LdapSettings _settings;
    /// <summary>数据库访问入口，用于查询本地 SysUser 及在自动建号时插入新用户。</summary>
    private readonly ISqlSugarClient _db;
    /// <summary>认证服务，LDAP 身份校验通过后委托其签发令牌、写登录日志并发布登录成功事件。</summary>
    private readonly AuthService _authService;
    /// <summary>密码哈希器，为自动创建的本地用户生成随机占位密码哈希，避免该账号可被本地密码流程直接登录。</summary>
    private readonly IPasswordHasher _passwordHasher;

    /// <summary>
    /// 注入 LDAP 配置、数据库、认证服务与密码哈希器；构造时不建立任何 LDAP 连接。
    /// </summary>
    public LdapService(LdapSettings settings, ISqlSugarClient db, AuthService authService, IPasswordHasher passwordHasher)
    {
        _settings = settings;
        _db = db;
        _authService = authService;
        _passwordHasher = passwordHasher;
    }

    /// <summary>只读标识当前部署是否已在配置中启用 LDAP 登录，供认证入口决定是否展示或允许该登录方式。</summary>
    public bool Enabled => _settings.Enabled;

    /// <summary>
    /// 使用 LDAP 目录账号登录。先校验 LDAP 已启用且账号、密码非空，调用 Authenticate 完成目录绑定认证并获取
    /// 用户 DN 与目录属性；随后按账号查询本地未删除用户：不存在时，仅在开启 AutoCreateUser 的情况下
    /// 以 displayName/cn/账号名及 mail/mobile 等属性自动创建普通本地用户，否则拒绝；
    /// 本地用户被禁用时返回 403。最终调用 AuthService.LoginByExternalAsync 以“LDAP 登录成功”签发令牌并记录日志。
    /// LDAP 密码错误、连接失败等目录异常统一转换为 BusinessException。
    /// </summary>
    public async Task<LoginResult> LoginAsync(string username, string password, string? ip, string? userAgent, string? traceId)
    {
        if (!_settings.Enabled) throw new BusinessException("LDAP 登录未启用");
        var account = username.Trim();
        if (account.Length == 0 || password.Length == 0) throw new BusinessException("账号和密码不能为空");

        // 只有目录绑定校验通过才会返回 DN 和属性；认证失败直接抛业务异常，不会查询或创建本地用户。
        var (dn, attributes) = Authenticate(account, password);
        var user = await _db.Queryable<SysUser>().Where(x => x.Account == account && !x.IsDeleted).FirstAsync();
        if (user is null)
        {
            // 未开启自动建号时要求管理员预先绑定本地用户，防止 LDAP 任意账号自助进入系统。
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

    /// <summary>
    /// 执行 LDAP 目录认证并返回用户真实 DN 与目录属性。优先采用“服务账号绑定”模式：
    /// 用 BindDn/BindPassword 建立连接，在 BaseDn 下按过滤器搜索唯一用户 DN，再用用户 DN 与明文密码二次绑定验证身份；
    /// 未配置 BindDn 时若配置了 UserDnTemplate，则对用户名做 DN 转义后套用模板得到 DN 并直接绑定，
    /// 绑定成功后再尝试读取属性（无搜索权限时忽略 LdapException 仅返回空的属性集）。
    /// 两种模式都未配置、搜索不到用户、密码错误或连接失败时抛出 BusinessException；连接均使用 using 及时释放。
    /// </summary>
    private (string Dn, Dictionary<string, string> Attributes) Authenticate(string username, string password)
    {
        try
        {
            string dn;
            var attributes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrWhiteSpace(_settings.BindDn))
            {
                // 服务账号先绑定并搜索用户真实 DN，随后必须再用用户密码绑定一次才算认证成功，服务账号本身不作为登录凭据。
                using var serviceConnection = CreateConnection();
                serviceConnection.Bind(new NetworkCredential(_settings.BindDn, _settings.BindPassword));
                var (foundDn, attrs) = SearchUser(serviceConnection, username);
                dn = foundDn;
                attributes = attrs;
                using var userConnection = CreateConnection();
                // 二次绑定使用用户 DN 与登录密码，绑定抛异常即代表账号或密码错误。
                userConnection.Bind(new NetworkCredential(dn, password));
            }
            else if (!string.IsNullOrWhiteSpace(_settings.UserDnTemplate))
            {
                // 模板模式把转义后的用户名代入模板构造 DN，防止逗号/加号等破坏 DN 层级结构。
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
            // 目录返回的协议/凭据异常转为对用户友好的业务错误，避免泄露 LDAP 内部细节到非预期位置。
            throw new BusinessException($"LDAP 登录失败：{ex.Message}");
        }
        catch (Exception ex)
        {
            // 网络、TLS、DNS 等非目录协议异常统一归类为服务连接失败。
            throw new BusinessException($"LDAP 服务连接失败：{ex.Message}");
        }
    }

    /// <summary>
    /// 创建 LDAPv3 连接对象并设置基础认证方式与 10 秒超时。UseSsl 开启时使用 SSL 标识（不校验主机名）；
    /// 返回的连接尚未绑定，由调用方负责 using 释放并执行 Bind/SearchRequest。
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

    /// <summary>
    /// 在 BaseDn 下按配置的 UserSearchFilter 子树搜索用户。用户名先做过滤器值转义再代入过滤器模板，
    /// 仅请求 displayName、cn、mail、mobile、uid、sAMAccountName 属性；要求 BaseDn 已配置且至少匹配一个条目，
    /// 否则抛出“LDAP 账号或密码错误”或配置错误。返回首个命中条目的 DistinguishedName 及属性名到首值的字典（忽略空值）。
    /// </summary>
    private (string Dn, Dictionary<string, string> Attributes) SearchUser(LdapConnection connection, string username)
    {
        if (string.IsNullOrWhiteSpace(_settings.BaseDn)) throw new BusinessException("LDAP 未配置 BaseDn");
        // 先转义用户输入中的 \ ( ) * 等特殊字符，防止通过用户名注入任意 LDAP 过滤器条件。
        var filter = string.Format(_settings.UserSearchFilter, EscapeFilterValue(username));
        var request = new SearchRequest(_settings.BaseDn, filter, SearchScope.Subtree, "displayName", "cn", "mail", "mobile", "uid", "sAMAccountName");
        var response = (SearchResponse)connection.SendRequest(request);
        if (response.Entries.Count == 0) throw new BusinessException("LDAP 账号或密码错误");
        var entry = response.Entries[0];
        var attributes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (DirectoryAttribute attribute in entry.Attributes.Values)
        {
            // 每个属性只取第一个值用于本地用户昵称、邮箱、手机号填充，空值不写入字典。
            var value = attribute[0]?.ToString();
            if (!string.IsNullOrWhiteSpace(value)) attributes[attribute.Name] = value;
        }

        return (entry.DistinguishedName, attributes);
    }

    /// <summary>
    /// 按 RFC 4515 转义 LDAP 搜索过滤器中的特殊字符（反斜杠、括号、星号、NUL），
    /// 防止用户名注入通配符或额外过滤条件。
    /// </summary>
    private static string EscapeFilterValue(string value)
        => value.Replace("\\", "\\5c").Replace("(", "\\28").Replace(")", "\\29").Replace("*", "\\2a").Replace("\0", "\\00");

    /// <summary>
    /// 按 RFC 4514 转义 LDAP DN 属性值中的分隔符与保留字符（反斜杠、逗号、加号、引号、尖括号、分号），
    /// 保证拼接进 UserDnTemplate 后仍然是单个 RDN 值，不能越级构造任意 DN。
    /// </summary>
    private static string EscapeDnValue(string value)
        => value.Replace("\\", "\\\\").Replace(",", "\\,").Replace("+", "\\+").Replace("\"", "\\\"").Replace("<", "\\<").Replace(">", "\\>").Replace(";", "\\;");
}
