using System.Security.Cryptography;
using System.Text;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Application.Services;

public class ToolService
{
    private readonly ISnowflakeIdGenerator _idGenerator;

    public ToolService(ISnowflakeIdGenerator idGenerator)
    {
        _idGenerator = idGenerator;
    }

    public ToolTextResultDto Base64Encode(string text)
        => new() { Result = Convert.ToBase64String(Encoding.UTF8.GetBytes(text)) };

    public ToolTextResultDto Base64Decode(string text)
    {
        try
        {
            var bytes = Convert.FromBase64String(text.Trim());
            return new ToolTextResultDto { Result = Encoding.UTF8.GetString(bytes) };
        }
        catch (FormatException)
        {
            throw new BusinessException("无效的 Base64 字符串");
        }
    }

    public ToolTextResultDto UrlEncode(string text)
        => new() { Result = Uri.EscapeDataString(text) };

    public ToolTextResultDto UrlDecode(string text)
    {
        try
        {
            return new ToolTextResultDto { Result = Uri.UnescapeDataString(text) };
        }
        catch (UriFormatException)
        {
            throw new BusinessException("无效的 URL 编码字符串");
        }
    }

    public ToolHashResultDto Hash(string text, string algorithm)
    {
        var normalized = algorithm.Trim().ToUpperInvariant().Replace("-", string.Empty);
        var bytes = Encoding.UTF8.GetBytes(text);
        byte[] hash = normalized switch
        {
            "MD5" => MD5.HashData(bytes),
            "SHA1" or "SHA-1" => SHA1.HashData(bytes),
            "SHA256" or "SHA-256" => SHA256.HashData(bytes),
            "SHA512" or "SHA-512" => SHA512.HashData(bytes),
            _ => throw new BusinessException("哈希算法仅支持 MD5、SHA1、SHA256、SHA512")
        };

        return new ToolHashResultDto
        {
            Algorithm = normalized,
            Result = Convert.ToHexString(hash).ToLowerInvariant()
        };
    }

    public List<string> GenerateUuids(int count)
        => Enumerable.Range(0, count).Select(_ => Guid.NewGuid().ToString("D")).ToList();

    public List<string> GenerateSnowflakeIds(int count)
        => Enumerable.Range(0, count).Select(_ => _idGenerator.NextId().ToString()).ToList();
}
