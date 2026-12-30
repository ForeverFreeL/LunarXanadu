// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Modules/Tools/ToolService.cs（开发工具箱应用服务）
// 主要职责：提供 Base64/URL 编解码、MD5/SHA1/SHA256/SHA512 与国密 SM3 摘要、
// SM4 对称加解密、SM2 国密密钥/签名/验签/加解密、二维码 SVG 生成，以及 UUID 和雪花编号批量生成。
// ------------------------------------------------------------
using System.Security.Cryptography;
using System.Text;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Application.Services.Modules.Tools;

/// <summary>
/// 开发工具箱应用服务：集中提供无状态文本编码、摘要、国密算法、二维码和标识生成能力，
/// 供工具箱接口直接调用。所有算法参数（哈希算法、SM4 模式、密钥/初始向量长度、十六进制密文格式）
/// 都在方法内校验，非法输入统一转换为 BusinessException 返回给前端。
/// </summary>
public class ToolService
{
    /// <summary>
    /// 雪花 ID 生成器：为 GenerateSnowflakeIds 批量生成全局唯一、趋势递增的 64 位整数编号，
    /// 具体时间戳/机器位/序列号策略由注入实现决定。
    /// </summary>
    private readonly ISnowflakeIdGenerator _idGenerator;

    /// <summary>
    /// 构造函数：注入雪花编号生成器，用于生成分布式唯一编号工具结果。
    /// </summary>
    public ToolService(ISnowflakeIdGenerator idGenerator)
    {
        _idGenerator = idGenerator;
    }

    /// <summary>
    /// 将输入文本按 UTF-8 编码后转换为标准 Base64 字符串，便于在文本协议中传输或存储二进制内容。
    /// </summary>
    public ToolTextResultDto Base64Encode(string text)
        => new() { Result = Convert.ToBase64String(Encoding.UTF8.GetBytes(text)) };

    /// <summary>
    /// 将 Base64 字符串去除首尾空白后解码，并按 UTF-8 还原为文本；
    /// 内容不是合法 Base64 时转换为业务异常，避免将格式错误暴露为系统异常。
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
    /// 对文本执行 UTF-8 的 URL 百分号编码，用于将任意文本安全放入 URL 路径或查询参数。
    /// </summary>
    public ToolTextResultDto UrlEncode(string text)
        => new() { Result = Uri.EscapeDataString(text) };

    /// <summary>
    /// 对 URL 百分号编码文本进行解码还原；编码格式非法时转换为业务异常提示。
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
    /// 计算文本的 UTF-8 字节摘要：忽略算法名大小写及连字符，支持 MD5、SHA1、SHA256、SHA512，
    /// 返回规范化后的算法名和小写十六进制摘要；不支持的算法抛出业务异常。
    /// </summary>
    public ToolHashResultDto Hash(string text, string algorithm)
    {
        var normalized = algorithm.Trim().ToUpperInvariant().Replace("-", string.Empty);
        var bytes = Encoding.UTF8.GetBytes(text);
        // 摘要算法由调用方显式指定白名单分支，避免动态反射或任意算法调用。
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
    /// 计算文本的国密 SM3 哈希值，固定返回 Algorithm 为 SM3、Mode 为 Hash 及小写十六进制摘要。
    /// </summary>
    public GuomiResultDto Sm3Hash(string text)
        => new()
        {
            Algorithm = "SM3",
            Mode = "Hash",
            Result = Convert.ToHexString(Sm3.Hash(Encoding.UTF8.GetBytes(text))).ToLowerInvariant()
        };

    /// <summary>
    /// 使用国密 SM4 对 UTF-8 文本做 PKCS7 填充加密：先校验 16 字节密钥、模式和 CBC 所需初始向量，
    /// 按 ECB 或 CBC 模式加密后以小写十六进制字符串返回密文，同时回显算法与模式。
    /// </summary>
    public GuomiResultDto Sm4Encrypt(Sm4Request request)
    {
        var (key, mode, iv) = ParseSm4Parameters(request);
        var data = Encoding.UTF8.GetBytes(request.Text);
        var cipher = mode == "ECB" ? Sm4.EncryptEcbPkcs7(data, key) : Sm4.EncryptCbcPkcs7(data, key, iv!);
        return new GuomiResultDto { Algorithm = "SM4", Mode = mode, Result = Convert.ToHexString(cipher).ToLowerInvariant() };
    }

    /// <summary>
    /// 使用国密 SM4 解密密文：先校验密钥与模式参数，再将十六进制密文解码并执行 PKCS7 填充的 ECB/CBC 解密，
    /// 最后按 UTF-8 还原明文；密文格式或密钥/向量/填充不当时转换为明确的业务异常。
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
    /// 将文本编码为二维码并输出 SVG 矢量图：采用 M 级纠错（可容忍约 15% 码点损坏），
    /// size 传递给 SvgQRCode.GetGraphic 作为图形缩放参数，返回原始文本与 SVG 内容。
    /// </summary>
    public QrCodeResultDto GenerateQrCode(string text, int size = 240)
    {
        using var generator = new QRCoder.QRCodeGenerator();
        using var data = generator.CreateQrCode(text, QRCoder.QRCodeGenerator.ECCLevel.M);
        var svg = new QRCoder.SvgQRCode(data).GetGraphic(size);
        return new QrCodeResultDto { Text = text, Svg = svg };
    }

    /// <summary>
    /// 生成一对新的国密 SM2 非对称密钥（私钥与公钥字符串），用于后续签名、验签、加密或解密工具调用。
    /// </summary>
    public Sm2KeyPairDto Sm2GenerateKeyPair()
    {
        var (privateKey, publicKey) = Sm2.GenerateKeyPair();
        return new Sm2KeyPairDto { PrivateKey = privateKey, PublicKey = publicKey };
    }

    /// <summary>
    /// 使用调用方提供的 SM2 私钥和用户标识（UserId）对 UTF-8 文本计算数字签名，
    /// 返回算法 SM2、模式 Sign 及签名结果字符串。
    /// </summary>
    public GuomiResultDto Sm2Sign(Sm2SignRequest request)
        => new()
        {
            Algorithm = "SM2",
            Mode = "Sign",
            Result = Sm2.Sign(Encoding.UTF8.GetBytes(request.Text), request.PrivateKey, request.UserId)
        };

    /// <summary>
    /// 使用 SM2 公钥、原始文本、签名值和用户标识验证签名是否有效，返回布尔验证结果。
    /// </summary>
    public bool Sm2Verify(Sm2VerifyRequest request)
        => Sm2.Verify(Encoding.UTF8.GetBytes(request.Text), request.PublicKey, request.Signature, request.UserId);

    /// <summary>
    /// 使用 SM2 公钥加密 UTF-8 文本，返回算法 SM2、模式 Encrypt 及加密结果字符串。
    /// </summary>
    public GuomiResultDto Sm2Encrypt(Sm2EncryptRequest request)
        => new()
        {
            Algorithm = "SM2",
            Mode = "Encrypt",
            Result = Sm2.Encrypt(Encoding.UTF8.GetBytes(request.Text), request.PublicKey)
        };

    /// <summary>
    /// 使用 SM2 私钥解密密文，并将得到的明文字节按 UTF-8 解码返回，回显算法 SM2 与模式 Decrypt。
    /// </summary>
    public GuomiResultDto Sm2Decrypt(Sm2DecryptRequest request)
    {
        var plain = Sm2.Decrypt(request.Cipher, request.PrivateKey);
        return new GuomiResultDto { Algorithm = "SM2", Mode = "Decrypt", Result = Encoding.UTF8.GetString(plain) };
    }

    /// <summary>
    /// 解析并校验 SM4 加密/解密参数：密钥必须为 16 字节或 32 位十六进制字符串；
    /// 模式为空时默认 CBC，仅接受 ECB 或 CBC；ECB 不返回初始向量，CBC 则强制要求并解析 16 字节 Iv。
    /// 返回解析后的密钥字节、规范化模式名和可空初始向量。
    /// </summary>
    private static (byte[] Key, string Mode, byte[]? Iv) ParseSm4Parameters(Sm4Request request)
    {
        var key = ParseKeyMaterial(request.Key, 16, "密钥");
        var mode = string.IsNullOrWhiteSpace(request.Mode) ? "CBC" : request.Mode.Trim().ToUpperInvariant();
        if (mode is not ("ECB" or "CBC")) throw new BusinessException("SM4 模式仅支持 ECB 或 CBC");
        // ECB 不需要初始向量，CBC 必须显式提供 16 字节初始向量。
        if (mode == "ECB") return (key, mode, null);
        if (string.IsNullOrWhiteSpace(request.Iv)) throw new BusinessException("CBC 模式必须提供 16 字节初始向量 Iv");
        var iv = ParseKeyMaterial(request.Iv, 16, "初始向量");
        return (key, mode, iv);
    }

    /// <summary>
    /// 将密钥或初始向量文本解析为固定长度字节：若文本正好为 2 倍目标长度的十六进制字符串则优先按十六进制解码，
    /// 否则按 UTF-8 原始文本取字节；最终字节长度不等于目标长度时抛出业务异常说明格式要求。
    /// </summary>
    private static byte[] ParseKeyMaterial(string input, int expectedLength, string name)
    {
        var text = input.Trim();
        // 优先识别 32 位十六进制密钥/向量；不是合法十六进制时再回退为 16 字符原始文本。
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
    /// 批量生成指定数量的标准 36 位 UUID 字符串（带连字符，格式 D），每次调用使用新的随机 Guid。
    /// </summary>
    public List<string> GenerateUuids(int count)
        => Enumerable.Range(0, count).Select(_ => Guid.NewGuid().ToString("D")).ToList();

    /// <summary>
    /// 通过雪花 ID 生成器批量生成指定数量的分布式唯一整数编号，并以十进制字符串列表返回。
    /// </summary>
    public List<string> GenerateSnowflakeIds(int count)
        => Enumerable.Range(0, count).Select(_ => _idGenerator.NextId().ToString()).ToList();
}
