// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Infrastructure/Security/Pbkdf2PasswordHasher.cs
// 主要职责：实现 IPasswordHasher，使用 PBKDF2-HMAC-SHA256 配合随机盐对用户密码做不可逆哈希与验密；
//           哈希串内含迭代次数、盐与派生密钥，支持按存储的迭代次数兼容校验并在未来平滑提升迭代强度。
// ------------------------------------------------------------
using System.Security.Cryptography;
using LunarXanadu.Core.Abstractions;

namespace LunarXanadu.Infrastructure.Security;

/// <summary>
/// PBKDF2 密码哈希器：每次哈希生成 16 字节随机盐，使用 210,000 次迭代的 PBKDF2-HMAC-SHA256 派生 32 字节密钥，
/// 输出格式为“迭代次数.盐Base64.密钥Base64”。验证时解析该格式并使用存储的迭代次数重新派生，
/// 通过 CryptographicOperations.FixedTimeEquals 进行常量时间比较，避免时序攻击与彩虹表攻击。
/// </summary>
public class Pbkdf2PasswordHasher : IPasswordHasher
{
    // PBKDF2 迭代次数：提高离线暴力破解成本；该值写入哈希串，修改后历史密码仍按其原有迭代次数验证。
    private const int Iterations = 210_000;
    // 随机盐字节长度：16 字节（128 位），保证相同密码每次生成不同哈希，抵御预计算彩虹表。
    private const int SaltSize = 16;
    // 派生密钥字节长度：32 字节（256 位），与 SHA-256 摘要长度一致。
    private const int KeySize = 32;

    /// <summary>
    /// 为明文密码生成随机盐并计算 PBKDF2 哈希，返回“迭代次数.盐Base64.密钥Base64”格式字符串。
    /// 密码为 null 或空字符串时抛出 ArgumentException；每次调用都会生成新的随机盐，因此相同密码得到不同哈希串。
    /// </summary>
    public string Hash(string password)
    {
        if (string.IsNullOrEmpty(password))
        {
            throw new ArgumentException("密码不能为空", nameof(password));
        }

        // 每次哈希生成独立随机盐，禁止复用固定盐或全局盐。
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        // 使用 PBKDF2-HMAC-SHA256 派生 256 位密钥，并把迭代次数与盐一并写入结果，便于未来升级迭代次数后仍能校验旧密码。
        var key = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, KeySize);
        return $"{Iterations}.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(key)}";
    }

    /// <summary>
    /// 校验明文密码与已存储哈希是否匹配。密码或哈希为空字符串时直接返回 false；
    /// 哈希串必须为三段“迭代次数.盐Base64.密钥Base64”格式且迭代次数为正整数，Base64 解码失败或盐/密钥为空时返回 false，不抛异常。
    /// 使用哈希串中记录的迭代次数与盐重新派生密钥，并通过常量时间比较判断是否一致。
    /// </summary>
    public bool Verify(string password, string hashedPassword)
    {
        if (string.IsNullOrEmpty(password) || string.IsNullOrEmpty(hashedPassword))
        {
            return false;
        }

        var parts = hashedPassword.Split('.');
        // 格式非法或字段为空时按验证失败处理，避免损坏的历史哈希导致登录接口抛异常。
        if (parts.Length != 3 || !int.TryParse(parts[0], out var iterations) || iterations <= 0)
        {
            return false;
        }

        try
        {
            var salt = Convert.FromBase64String(parts[1]);
            var expected = Convert.FromBase64String(parts[2]);
            if (salt.Length == 0 || expected.Length == 0)
            {
                return false;
            }

            // 使用存储的迭代次数而非当前常量，保证升级 Iterations 后历史密码仍可正常验证。
            var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
            // 常量时间比较，避免通过响应时间差异逐字节猜测摘要。
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch (FormatException)
        {
            // Base64 解码失败视为哈希格式非法，返回 false 而不是向上抛出异常。
            return false;
        }
    }
}
