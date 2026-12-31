// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Infrastructure/Security/ConfigSecretProtector.cs
// 主要职责：实现 ISecretProtector，复用 TenantSecretProtector 的 AES-GCM 加密逻辑保护运行配置中心敏感配置。
// ------------------------------------------------------------
using Microsoft.Extensions.Configuration;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Infrastructure.Data;

namespace LunarXanadu.Infrastructure.Security;

/// <summary>
/// 配置敏感信息保护器：从应用配置读取主密钥并通过 TenantSecretProtector 加密/解密敏感配置文本。
/// </summary>
public sealed class ConfigSecretProtector : ISecretProtector
{
    private readonly IConfiguration _configuration;

    /// <summary>注入应用配置以获取加密主密钥。</summary>
    public ConfigSecretProtector(IConfiguration configuration) => _configuration = configuration;

    /// <summary>加密明文配置文本。</summary>
    public string Protect(string plainText) => TenantSecretProtector.Protect(_configuration, plainText);

    /// <summary>解密加密后的配置文本。</summary>
    public string Unprotect(string protectedText) => TenantSecretProtector.Unprotect(_configuration, protectedText);
}
