// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Infrastructure/Security/JwtTokenService.cs（基础设施：数据库、缓存、迁移、安全实现）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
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
/// JwtTokenService：应用服务/处理器（src/backend/LunarXanadu.Infrastructure/Security/JwtTokenService.cs）
/// </summary>
public class JwtTokenService : ITokenService
{
    private readonly JwtSettings _settings;
    private readonly SigningCredentials _credentials;

    /// <summary>
    /// 构造函数：初始化 JwtTokenService 实例及其依赖
    /// </summary>
    public JwtTokenService(JwtSettings settings)
    {
        _settings = settings;
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.SecretKey));
        _credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
    }

    public (string AccessToken, int ExpiresInSeconds) CreateAccessToken(SysUser user, string sessionId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        var now = DateTime.UtcNow;
        var expires = now.AddMinutes(_settings.AccessTokenMinutes);
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString(CultureInfo.InvariantCulture)),
            new("account", user.Account),
            new("name", user.Name),
            new("super", user.IsSuperAdmin ? "true" : "false"),
            new("tid", user.TenantId.ToString(CultureInfo.InvariantCulture)),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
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
    /// 创建刷新令牌（JwtTokenService.CreateRefreshToken）
    /// </summary>
    public string CreateRefreshToken()
        => Convert.ToBase64String(RandomNumberGenerator.GetBytes(64))
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');

    /// <summary>
    /// 哈希刷新令牌（JwtTokenService.HashRefreshToken）
    /// </summary>
    public string HashRefreshToken(string refreshToken)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(refreshToken))).ToLowerInvariant();
}
