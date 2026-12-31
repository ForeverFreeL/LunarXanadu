// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Infrastructure/Security/JwtTokenService.cs
// 主要职责：实现 ITokenService，使用 JwtSettings 配置以 HMAC-SHA256 签发包含用户身份、租户、角色与会话信息的 JWT 访问令牌；
//           生成高熵随机刷新令牌并提供其 SHA-256 哈希，供服务端仅保存刷新令牌哈希进行持久化与校验。
// ------------------------------------------------------------
using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Infrastructure.Security;

/// <summary>
/// JWT 令牌服务：依据 JwtSettings 的 SecretKey、Issuer、Audience 与 AccessTokenMinutes 生成并签名访问令牌，
/// 令牌中写入 sub/account/name/super/tid/jti/sid 声明，供认证中间件与 HttpContextCurrentUser 解析当前身份；
/// 同时负责刷新令牌的随机生成与哈希计算，使数据库不保存刷新令牌明文。
/// </summary>
public class JwtTokenService : ITokenService
{
    // JWT 配置：签名密钥、签发者、受众与访问令牌有效分钟数，由配置系统绑定后经 DI 注入。
    private readonly JwtSettings _settings;
    // 预构建的 HMAC-SHA256 对称签名凭据：复用密钥对象，避免每次签发访问令牌时重复从密钥字符串构造。
    private readonly SigningCredentials _credentials;

    /// <summary>
    /// 根据 JwtSettings 构造令牌服务并初始化 HMAC-SHA256 对称签名凭据。
    /// SecretKey 直接按 UTF-8 字节作为对称密钥；配置不合法（如密钥长度不满足算法要求）会在签发令牌时由
    /// Microsoft.IdentityModel 校验并抛出异常，因此应在应用启动时确保配置完整。
    /// </summary>
    public JwtTokenService(JwtSettings settings)
    {
        _settings = settings;
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.SecretKey));
        _credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
    }

    /// <summary>
    /// 为指定用户与登录会话签发访问令牌。sessionId 用于关联在线会话、刷新令牌与强制下线，为空或空白时抛出 ArgumentException。
    /// 令牌声明包含：sub（用户 ID）、account、name、super（"true"/"false"）、tid（租户 ID）、jti（随机唯一 ID）与 sid（会话 ID）；
    /// 签发者、受众与有效期取自 JwtSettings，notBefore 为当前 UTC 时间，expires 为当前时间加 AccessTokenMinutes。
    /// 返回 JWT 字符串及访问令牌有效秒数。
    /// </summary>
    public (string AccessToken, int ExpiresInSeconds) CreateAccessToken(SysUser user, string sessionId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        var now = DateTime.UtcNow;
        var expires = now.AddMinutes(_settings.AccessTokenMinutes);
        var claims = new List<Claim>
        {
            // sub 使用用户主键，与 HttpContextCurrentUser 及认证中间件的用户标识解析约定保持一致。
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString(CultureInfo.InvariantCulture)),
            new("account", user.Account),
            new("name", user.Name),
            new("super", user.IsSuperAdmin ? "true" : "false"),
            new("tid", user.TenantId.ToString(CultureInfo.InvariantCulture)),
            // 机构声明用于审计字段创建人机构快照自动填充与数据权限判断，缺省为 0。
            new("org", (user.OrgId ?? 0).ToString(CultureInfo.InvariantCulture)),
            // 为每个令牌分配全局唯一 jti，便于后续黑名单、审计追踪或令牌撤销。
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
            // sid 绑定登录会话，刷新令牌校验与强制下线时据此定位并作废对应会话。
            new("sid", sessionId)
        };

        var token = new JwtSecurityToken(
            issuer: _settings.Issuer,
            audience: _settings.Audience,
            claims: claims,
            notBefore: now,
            expires: expires,
            signingCredentials: _credentials);

        var accessToken = new JwtSecurityTokenHandler().WriteToken(token);
        return (accessToken, (int)TimeSpan.FromMinutes(_settings.AccessTokenMinutes).TotalSeconds);
    }

    /// <summary>
    /// 生成刷新令牌：取 64 字节（512 位）密码学安全随机数并编码为 URL 安全的 Base64 字符串
    /// （将 + 替换为 -、/ 替换为 _，并去除末尾填充等号），便于安全放入 Cookie、请求头或 JSON 中传输。
    /// </summary>
    public string CreateRefreshToken()
        => Convert.ToBase64String(RandomNumberGenerator.GetBytes(64))
            // Base64Url 编码去掉 +、/、= 等在 URL/Cookie 中需要转义的特殊字符。
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');

    /// <summary>
    /// 计算刷新令牌的 SHA-256 哈希并输出小写十六进制字符串。
    /// 服务端数据库只保存该哈希用于后续比对，即使数据泄露也无法直接还原出可用的刷新令牌明文。
    /// </summary>
    public string HashRefreshToken(string refreshToken)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(refreshToken))).ToLowerInvariant();
}
