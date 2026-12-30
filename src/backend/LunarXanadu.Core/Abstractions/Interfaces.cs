// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Abstractions/Interfaces.cs（核心领域模型、DTO、通用配置与抽象接口）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Core.Abstractions;

/// <summary>
/// ICurrentUser：接口定义（src/backend/LunarXanadu.Core/Abstractions/Interfaces.cs）
/// </summary>
public interface ICurrentUser
{
    /// <summary>
    /// 用户编号（ICurrentUser.UserId）
    /// </summary>
    long? UserId { get; }
    /// <summary>
    /// 账号（ICurrentUser.Account）
    /// </summary>
    string Account { get; }
    /// <summary>
    /// 名称（ICurrentUser.Name）
    /// </summary>
    string Name { get; }
    /// <summary>
    /// Is Super 管理员（ICurrentUser.IsSuperAdmin）
    /// </summary>
    bool IsSuperAdmin { get; }
    /// <summary>
    /// Session 编号（ICurrentUser.SessionId）
    /// </summary>
    string? SessionId { get; }
}

/// <summary>
/// IPasswordHasher：接口定义（src/backend/LunarXanadu.Core/Abstractions/Interfaces.cs）
/// </summary>
public interface IPasswordHasher
{
    /// <summary>
    /// 哈希（IPasswordHasher.Hash）
    /// </summary>
    string Hash(string password);
    /// <summary>
    /// 验证（IPasswordHasher.Verify）
    /// </summary>
    bool Verify(string password, string hashedPassword);
}

/// <summary>
/// ITokenService：接口定义（src/backend/LunarXanadu.Core/Abstractions/Interfaces.cs）
/// </summary>
public interface ITokenService
{
    (string AccessToken, int ExpiresInSeconds) CreateAccessToken(SysUser user, string sessionId);
    /// <summary>
    /// 创建刷新令牌（ITokenService.CreateRefreshToken）
    /// </summary>
    string CreateRefreshToken();
    /// <summary>
    /// 哈希刷新令牌（ITokenService.HashRefreshToken）
    /// </summary>
    string HashRefreshToken(string refreshToken);
}
