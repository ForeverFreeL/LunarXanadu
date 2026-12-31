// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Abstractions/ISecretProtector.cs
// 主要职责：定义敏感配置加密/解密抽象，供运行配置中心对含密码/密钥的配置 JSON 进行落库加密。
// ------------------------------------------------------------
namespace LunarXanadu.Core.Abstractions;

/// <summary>
/// 敏感配置保护接口：对运行配置 JSON 等敏感文本加密后存入数据库，并在需要时解密还原。
/// </summary>
public interface ISecretProtector
{
    /// <summary>加密明文文本，返回可安全落库的密文。</summary>
    string Protect(string plainText);

    /// <summary>解密由 Protect 生成的密文。</summary>
    string Unprotect(string protectedText);
}
