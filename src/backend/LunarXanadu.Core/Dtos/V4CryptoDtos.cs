// ------------------------------------------------------------
// 开放工具箱 · 国密算法 DTO（V4CryptoDtos.cs）
// 提供 SM3 摘要、SM4 对称加解密、SM2 非对称密钥/签名验签/加解密的请求与响应模型，
// 供 ToolsController 的 api/tools/sm3、sm4/encrypt、sm4/decrypt、sm2/keypair、
// sm2/sign、sm2/verify、sm2/encrypt、sm2/decrypt 接口及 ToolService 使用。
// 所有算法参数校验与错误提示由 ToolService 及各 DTO 上的 DataAnnotations 共同完成。
// ------------------------------------------------------------
using System.ComponentModel.DataAnnotations;

namespace LunarXanadu.Core.Dtos;

/// <summary>
/// 国密 SM3 摘要计算请求体（POST api/tools/sm3）。对传入的 UTF-8 文本计算 SM3 摘要，
/// 并以 GuomiResultDto 返回算法标识 SM3、模式 Hash 及小写十六进制摘要值。
/// </summary>
public class Sm3HashRequest
{
    /// <summary>
    /// 待计算 SM3 摘要的原文，必填，长度不超过 20000 个字符；按 UTF-8 编码参与哈希计算。
    /// </summary>
    [Required(ErrorMessage = "文本不能为空")]
    [StringLength(20000, ErrorMessage = "文本长度不能超过 20000")]
    public string Text { get; set; } = string.Empty;
}

/// <summary>
/// 国密 SM4 对称加解密请求体（POST api/tools/sm4/encrypt 与 api/tools/sm4/decrypt），采用 PKCS7 填充。
/// 加密时 Text 为 UTF-8 明文、返回小写十六进制密文；解密时 Text 为十六进制密文、返回 UTF-8 明文；
/// 加密与解密必须使用相同的 Key、Mode 和 Iv。
/// </summary>
public class Sm4Request
{
    /// <summary>
    /// 待加密的 UTF-8 明文（加密接口）或待解密的十六进制密文（解密接口），必填，长度不超过 20000 个字符；
    /// 解密时密文不是合法十六进制会返回业务异常。
    /// </summary>
    [Required(ErrorMessage = "文本不能为空")]
    [StringLength(20000, ErrorMessage = "文本长度不能超过 20000")]
    public string Text { get; set; } = string.Empty;

    /// <summary>
    /// SM4 对称密钥，必填，长度不超过 128 个字符；实际必须为 16 字节原始文本或 32 位十六进制字符串
    /// （对应 16 字节密钥），长度不符时由 ToolService 抛出业务异常。
    /// </summary>
    [Required(ErrorMessage = "密钥不能为空")]
    [StringLength(128, ErrorMessage = "密钥长度不能超过 128")]
    public string Key { get; set; } = string.Empty;

    /// <summary>
    /// SM4 分组工作模式，取值 ECB 或 CBC（忽略首尾空白与大小写，默认 CBC），长度不超过 8 个字符；
    /// ECB 模式不需要初始向量，CBC 模式必须提供 Iv。
    /// </summary>
    [StringLength(8)]
    public string Mode { get; set; } = "CBC";

    /// <summary>
    /// CBC 模式使用的初始向量，长度不超过 128 个字符；CBC 模式下必填且实际必须为 16 字节原始文本
    /// 或 32 位十六进制字符串，ECB 模式下服务端忽略该值。
    /// </summary>
    [StringLength(128)]
    public string? Iv { get; set; }
}

/// <summary>
/// 国密算法统一响应模型，用于 SM3 摘要、SM4 加解密以及 SM2 签名/验签/加解密接口，
/// 同时返回本次运算的算法标识、操作模式和运算结果文本。
/// </summary>
public class GuomiResultDto
{
    /// <summary>
    /// 本次运算使用的国密算法标识：SM3（摘要）、SM4（对称加解密）或 SM2（非对称签名/验签/加解密）。
    /// </summary>
    public string Algorithm { get; set; } = string.Empty;
    /// <summary>
    /// 本次运算的操作模式：SM3 固定为 Hash；SM4 为规范化后的 ECB 或 CBC；SM2 为 Sign、Verify、Encrypt 或 Decrypt。
    /// </summary>
    public string Mode { get; set; } = string.Empty;
    /// <summary>
    /// 运算结果文本：SM3 摘要、SM4 加密密文、SM2 加密密文与签名值为十六进制字符串；SM4/SM2 解密结果为 UTF-8 明文。
    /// </summary>
    public string Result { get; set; } = string.Empty;
}

/// <summary>
/// SM2 非对称密钥对响应模型（POST api/tools/sm2/keypair）。返回一次性新生成的国密 SM2 公私钥文本，
/// 可用于随后的签名、验签、加密或解密工具调用。
/// </summary>
public class Sm2KeyPairDto
{
    /// <summary>
    /// SM2 私钥，64 位十六进制字符串（32 字节标量）；仅用于本地加密工具演示，请妥善保管且不要明文长久存储。
    /// </summary>
    public string PrivateKey { get; set; } = string.Empty;
    /// <summary>
    /// SM2 公钥，由公钥点 X、Y 坐标拼接而成的 128 位十六进制字符串（64 字节，不含 04 前缀）。
    /// </summary>
    public string PublicKey { get; set; } = string.Empty;
}

/// <summary>
/// SM2 数字签名请求体（POST api/tools/sm2/sign）。服务端使用私钥和可选用户标识对 UTF-8 原文计算签名，
/// 返回 GuomiResultDto（Algorithm=SM2，Mode=Sign，Result 为 r、s 拼接的签名十六进制串）。
/// </summary>
public class Sm2SignRequest
{
    /// <summary>
    /// 待签名的原文，必填，长度不超过 20000 个字符，按 UTF-8 编码参与签名计算。
    /// </summary>
    [Required(ErrorMessage = "文本不能为空")] [StringLength(20000, ErrorMessage = "文本长度不能超过 20000")] public string Text { get; set; } = string.Empty;
    /// <summary>
    /// 签名使用的 SM2 私钥，必填，长度不超过 128 个字符；实际应为 64 位十六进制字符串。
    /// </summary>
    [Required(ErrorMessage = "私钥不能为空")] [StringLength(128)] public string PrivateKey { get; set; } = string.Empty;
    /// <summary>
    /// 可选的签名用户标识（SM2 的 ID 值，参与 ZA 计算），长度不超过 64 个字符；不传时使用标准默认标识。
    /// </summary>
    [StringLength(64)] public string? UserId { get; set; }
}

/// <summary>
/// SM2 签名验签请求体（POST api/tools/sm2/verify）。按原文、公钥、签名值和可选用户标识校验签名，
/// 接口返回布尔值：匹配为 true；密钥或签名格式非法、验签不通过均返回 false。
/// </summary>
public class Sm2VerifyRequest
{
    /// <summary>
    /// 待验签的原文，必填，长度不超过 20000 个字符。
    /// </summary>
    [Required(ErrorMessage = "文本不能为空")] [StringLength(20000, ErrorMessage = "文本长度不能超过 20000")] public string Text { get; set; } = string.Empty;
    /// <summary>
    /// 验签使用的 SM2 公钥，必填，长度不超过 256 个字符；应为 128 位十六进制 X、Y 坐标拼接串。
    /// </summary>
    [Required(ErrorMessage = "公钥不能为空")] [StringLength(256)] public string PublicKey { get; set; } = string.Empty;
    /// <summary>
    /// 待校验的签名值，必填，长度不超过 256 个字符；通常为 r、s 拼接的十六进制字符串。
    /// </summary>
    [Required(ErrorMessage = "签名不能为空")] [StringLength(256)] public string Signature { get; set; } = string.Empty;
    /// <summary>
    /// 可选的签名用户标识，长度不超过 64 个字符；需与签名时使用的标识一致，不传时按标准默认值处理。
    /// </summary>
    [StringLength(64)] public string? UserId { get; set; }
}

/// <summary>
/// SM2 公钥加密请求体（POST api/tools/sm2/encrypt）。使用公钥对 UTF-8 原文加密，
/// 返回 C1C3C2 排列的小写十六进制密文（GuomiResultDto，Algorithm=SM2，Mode=Encrypt）。
/// </summary>
public class Sm2EncryptRequest
{
    /// <summary>
    /// 待加密的明文，必填，长度不超过 20000 个字符，按 UTF-8 编码处理。
    /// </summary>
    [Required(ErrorMessage = "文本不能为空")] [StringLength(20000, ErrorMessage = "文本长度不能超过 20000")] public string Text { get; set; } = string.Empty;
    /// <summary>
    /// 加密使用的 SM2 公钥，必填，长度不超过 256 个字符；应为 128 位十六进制 X、Y 坐标拼接串。
    /// </summary>
    [Required(ErrorMessage = "公钥不能为空")] [StringLength(256)] public string PublicKey { get; set; } = string.Empty;
}

/// <summary>
/// SM2 私钥解密请求体（POST api/tools/sm2/decrypt）。使用私钥解密十六进制 C1C3C2 密文并还原 UTF-8 明文，
/// 密文长度、C1 曲线点或 C3 摘要校验失败时抛出业务异常。
/// </summary>
public class Sm2DecryptRequest
{
    /// <summary>
    /// 待解密的 SM2 密文，必填，长度不超过 200000 个字符；格式为十六进制 C1C3C2 串。
    /// </summary>
    [Required(ErrorMessage = "密文不能为空")] [StringLength(200000)] public string Cipher { get; set; } = string.Empty;
    /// <summary>
    /// 解密使用的 SM2 私钥，必填，长度不超过 128 个字符；实际应为 64 位十六进制字符串。
    /// </summary>
    [Required(ErrorMessage = "私钥不能为空")] [StringLength(128)] public string PrivateKey { get; set; } = string.Empty;
}
