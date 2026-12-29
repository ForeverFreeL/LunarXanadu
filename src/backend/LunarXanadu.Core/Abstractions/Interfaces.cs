using LunarXanadu.Core.Entities;

namespace LunarXanadu.Core.Abstractions;

public interface ICurrentUser
{
    long? UserId { get; }
    string Account { get; }
    string Name { get; }
    bool IsSuperAdmin { get; }
}

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string password, string hashedPassword);
}

public interface ITokenService
{
    (string AccessToken, int ExpiresInSeconds) CreateAccessToken(SysUser user);
    string CreateRefreshToken();
    string HashRefreshToken(string refreshToken);
}
