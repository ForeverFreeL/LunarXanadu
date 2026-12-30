// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Dtos/V4CryptoDtos.cs（核心领域模型、DTO、通用配置与抽象接口）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.ComponentModel.DataAnnotations;

namespace LunarXanadu.Core.Dtos;

/// <summary>
/// Sm3HashRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4CryptoDtos.cs）
/// </summary>
public class Sm3HashRequest
{
    /// <summary>
    /// Text 属性：Text
    /// </summary>
    [Required(ErrorMessage = "文本不能为空")]
    [StringLength(20000, ErrorMessage = "文本长度不能超过 20000")]
    public string Text { get; set; } = string.Empty;
}

/// <summary>
/// Sm4Request：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4CryptoDtos.cs）
/// </summary>
public class Sm4Request
{
    /// <summary>
    /// Text 属性：Text
    /// </summary>
    [Required(ErrorMessage = "文本不能为空")]
    [StringLength(20000, ErrorMessage = "文本长度不能超过 20000")]
    public string Text { get; set; } = string.Empty;

    /// <summary>
    /// Key 属性：密钥
    /// </summary>
    [Required(ErrorMessage = "密钥不能为空")]
    [StringLength(128, ErrorMessage = "密钥长度不能超过 128")]
    public string Key { get; set; } = string.Empty;

    /// <summary>ECB 或 CBC，默认 CBC。</summary>
    [StringLength(8)]
    public string Mode { get; set; } = "CBC";

    /// <summary>
    /// Iv 属性：Iv
    /// </summary>
    [StringLength(128)]
    public string? Iv { get; set; }
}

/// <summary>
/// GuomiResultDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4CryptoDtos.cs）
/// </summary>
public class GuomiResultDto
{
    /// <summary>
    /// Algorithm 属性：Algorithm
    /// </summary>
    public string Algorithm { get; set; } = string.Empty;
    /// <summary>
    /// Mode 属性：模式
    /// </summary>
    public string Mode { get; set; } = string.Empty;
    /// <summary>
    /// Result 属性：结果
    /// </summary>
    public string Result { get; set; } = string.Empty;
}

/// <summary>
/// Sm2KeyPairDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4CryptoDtos.cs）
/// </summary>
public class Sm2KeyPairDto
{
    /// <summary>
    /// PrivateKey 属性：Private 密钥
    /// </summary>
    public string PrivateKey { get; set; } = string.Empty;
    /// <summary>
    /// PublicKey 属性：Public 密钥
    /// </summary>
    public string PublicKey { get; set; } = string.Empty;
}

/// <summary>
/// Sm2SignRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4CryptoDtos.cs）
/// </summary>
public class Sm2SignRequest
{
    [Required(ErrorMessage = "文本不能为空")] [StringLength(20000, ErrorMessage = "文本长度不能超过 20000")] public string Text { get; set; } = string.Empty;
    [Required(ErrorMessage = "私钥不能为空")] [StringLength(128)] public string PrivateKey { get; set; } = string.Empty;
    [StringLength(64)] public string? UserId { get; set; }
}

/// <summary>
/// Sm2VerifyRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4CryptoDtos.cs）
/// </summary>
public class Sm2VerifyRequest
{
    [Required(ErrorMessage = "文本不能为空")] [StringLength(20000, ErrorMessage = "文本长度不能超过 20000")] public string Text { get; set; } = string.Empty;
    [Required(ErrorMessage = "公钥不能为空")] [StringLength(256)] public string PublicKey { get; set; } = string.Empty;
    [Required(ErrorMessage = "签名不能为空")] [StringLength(256)] public string Signature { get; set; } = string.Empty;
    [StringLength(64)] public string? UserId { get; set; }
}

/// <summary>
/// Sm2EncryptRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4CryptoDtos.cs）
/// </summary>
public class Sm2EncryptRequest
{
    [Required(ErrorMessage = "文本不能为空")] [StringLength(20000, ErrorMessage = "文本长度不能超过 20000")] public string Text { get; set; } = string.Empty;
    [Required(ErrorMessage = "公钥不能为空")] [StringLength(256)] public string PublicKey { get; set; } = string.Empty;
}

/// <summary>
/// Sm2DecryptRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4CryptoDtos.cs）
/// </summary>
public class Sm2DecryptRequest
{
    [Required(ErrorMessage = "密文不能为空")] [StringLength(200000)] public string Cipher { get; set; } = string.Empty;
    [Required(ErrorMessage = "私钥不能为空")] [StringLength(128)] public string PrivateKey { get; set; } = string.Empty;
}
