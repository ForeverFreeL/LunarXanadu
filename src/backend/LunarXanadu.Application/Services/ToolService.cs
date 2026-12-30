// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/ToolService.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.Security.Cryptography;
using System.Text;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Application.Services;

/// <summary>
/// ToolService：应用服务/处理器（src/backend/LunarXanadu.Application/Services/ToolService.cs）
/// </summary>
public class ToolService
{
    private readonly ISnowflakeIdGenerator _idGenerator;

    /// <summary>
    /// 构造函数：初始化 ToolService 实例及其依赖
    /// </summary>
    public ToolService(ISnowflakeIdGenerator idGenerator)
    {
        _idGenerator = idGenerator;
    }

    /// <summary>
    /// 处理 Base64Encode 相关业务逻辑（ToolService.Base64Encode）
    /// </summary>
    public ToolTextResultDto Base64Encode(string text)
        => new() { Result = Convert.ToBase64String(Encoding.UTF8.GetBytes(text)) };

    /// <summary>
    /// 处理 Base64Decode 相关业务逻辑（ToolService.Base64Decode）
    /// </summary>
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

    /// <summary>
    /// 链接 Encode（ToolService.UrlEncode）
    /// </summary>
    public ToolTextResultDto UrlEncode(string text)
        => new() { Result = Uri.EscapeDataString(text) };

    /// <summary>
    /// 链接 Decode（ToolService.UrlDecode）
    /// </summary>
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

    /// <summary>
    /// 哈希（ToolService.Hash）
    /// </summary>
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

    /// <summary>
    /// SM 3 哈希（ToolService.Sm3Hash）
    /// </summary>
    public GuomiResultDto Sm3Hash(string text)
        => new()
        {
            Algorithm = "SM3",
            Mode = "Hash",
            Result = Convert.ToHexString(Sm3.Hash(Encoding.UTF8.GetBytes(text))).ToLowerInvariant()
        };

    /// <summary>
    /// SM 4 加密（ToolService.Sm4Encrypt）
    /// </summary>
    public GuomiResultDto Sm4Encrypt(Sm4Request request)
    {
        var (key, mode, iv) = ParseSm4Parameters(request);
        var data = Encoding.UTF8.GetBytes(request.Text);
        var cipher = mode == "ECB" ? Sm4.EncryptEcbPkcs7(data, key) : Sm4.EncryptCbcPkcs7(data, key, iv!);
        return new GuomiResultDto { Algorithm = "SM4", Mode = mode, Result = Convert.ToHexString(cipher).ToLowerInvariant() };
    }

    /// <summary>
    /// SM 4 解密（ToolService.Sm4Decrypt）
    /// </summary>
    public GuomiResultDto Sm4Decrypt(Sm4Request request)
    {
        var (key, mode, iv) = ParseSm4Parameters(request);
        byte[] cipher;
        try
        {
            cipher = Convert.FromHexString(request.Text.Trim());
        }
        catch (FormatException)
        {
            throw new BusinessException("SM4 密文必须是有效的十六进制字符串");
        }

        byte[] plain;
        try
        {
            plain = mode == "ECB" ? Sm4.DecryptEcbPkcs7(cipher, key) : Sm4.DecryptCbcPkcs7(cipher, key, iv!);
        }
        catch (ArgumentException)
        {
            throw new BusinessException("SM4 解密失败：密文、密钥、初始向量或填充不正确");
        }

        return new GuomiResultDto { Algorithm = "SM4", Mode = mode, Result = Encoding.UTF8.GetString(plain) };
    }

    /// <summary>
    /// 生成二维码编码（ToolService.GenerateQrCode）
    /// </summary>
    public QrCodeResultDto GenerateQrCode(string text, int size = 240)
    {
        using var generator = new QRCoder.QRCodeGenerator();
        using var data = generator.CreateQrCode(text, QRCoder.QRCodeGenerator.ECCLevel.M);
        var svg = new QRCoder.SvgQRCode(data).GetGraphic(size);
        return new QrCodeResultDto { Text = text, Svg = svg };
    }

    /// <summary>
    /// SM 2 生成密钥 Pair（ToolService.Sm2GenerateKeyPair）
    /// </summary>
    public Sm2KeyPairDto Sm2GenerateKeyPair()
    {
        var (privateKey, publicKey) = Sm2.GenerateKeyPair();
        return new Sm2KeyPairDto { PrivateKey = privateKey, PublicKey = publicKey };
    }

    /// <summary>
    /// SM 2 签名（ToolService.Sm2Sign）
    /// </summary>
    public GuomiResultDto Sm2Sign(Sm2SignRequest request)
        => new()
        {
            Algorithm = "SM2",
            Mode = "Sign",
            Result = Sm2.Sign(Encoding.UTF8.GetBytes(request.Text), request.PrivateKey, request.UserId)
        };

    /// <summary>
    /// SM 2 验证（ToolService.Sm2Verify）
    /// </summary>
    public bool Sm2Verify(Sm2VerifyRequest request)
        => Sm2.Verify(Encoding.UTF8.GetBytes(request.Text), request.PublicKey, request.Signature, request.UserId);

    /// <summary>
    /// SM 2 加密（ToolService.Sm2Encrypt）
    /// </summary>
    public GuomiResultDto Sm2Encrypt(Sm2EncryptRequest request)
        => new()
        {
            Algorithm = "SM2",
            Mode = "Encrypt",
            Result = Sm2.Encrypt(Encoding.UTF8.GetBytes(request.Text), request.PublicKey)
        };

    /// <summary>
    /// SM 2 解密（ToolService.Sm2Decrypt）
    /// </summary>
    public GuomiResultDto Sm2Decrypt(Sm2DecryptRequest request)
    {
        var plain = Sm2.Decrypt(request.Cipher, request.PrivateKey);
        return new GuomiResultDto { Algorithm = "SM2", Mode = "Decrypt", Result = Encoding.UTF8.GetString(plain) };
    }

    /// <summary>
    /// 处理 static 相关业务逻辑（ToolService.static）
    /// </summary>
    private static (byte[] Key, string Mode, byte[]? Iv) ParseSm4Parameters(Sm4Request request)
    {
        var key = ParseKeyMaterial(request.Key, 16, "密钥");
        var mode = string.IsNullOrWhiteSpace(request.Mode) ? "CBC" : request.Mode.Trim().ToUpperInvariant();
        if (mode is not ("ECB" or "CBC")) throw new BusinessException("SM4 模式仅支持 ECB 或 CBC");
        if (mode == "ECB") return (key, mode, null);
        if (string.IsNullOrWhiteSpace(request.Iv)) throw new BusinessException("CBC 模式必须提供 16 字节初始向量 Iv");
        var iv = ParseKeyMaterial(request.Iv, 16, "初始向量");
        return (key, mode, iv);
    }

    /// <summary>
    /// 解析密钥 Material（ToolService.ParseKeyMaterial）
    /// </summary>
    private static byte[] ParseKeyMaterial(string input, int expectedLength, string name)
    {
        var text = input.Trim();
        if (text.Length == expectedLength * 2)
        {
            try
            {
                var hex = Convert.FromHexString(text);
                if (hex.Length == expectedLength) return hex;
            }
            catch (FormatException)
            {
                // 非十六进制则按原始文本处理。
            }
        }

        var bytes = Encoding.UTF8.GetBytes(text);
        if (bytes.Length != expectedLength)
            throw new BusinessException($"SM4 {name}必须为 {expectedLength} 字节，或 {expectedLength * 2} 位十六进制字符串");
        return bytes;
    }

    /// <summary>
    /// 生成 Uuids（ToolService.GenerateUuids）
    /// </summary>
    public List<string> GenerateUuids(int count)
        => Enumerable.Range(0, count).Select(_ => Guid.NewGuid().ToString("D")).ToList();

    /// <summary>
    /// 生成 Snowflake 编号列表（ToolService.GenerateSnowflakeIds）
    /// </summary>
    public List<string> GenerateSnowflakeIds(int count)
        => Enumerable.Range(0, count).Select(_ => _idGenerator.NextId().ToString()).ToList();
}
