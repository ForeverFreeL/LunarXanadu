using System.ComponentModel.DataAnnotations;

namespace LunarXanadu.Core.Dtos;

public class Sm3HashRequest
{
    [Required(ErrorMessage = "文本不能为空")]
    [StringLength(20000, ErrorMessage = "文本长度不能超过 20000")]
    public string Text { get; set; } = string.Empty;
}

public class Sm4Request
{
    [Required(ErrorMessage = "文本不能为空")]
    [StringLength(20000, ErrorMessage = "文本长度不能超过 20000")]
    public string Text { get; set; } = string.Empty;

    [Required(ErrorMessage = "密钥不能为空")]
    [StringLength(128, ErrorMessage = "密钥长度不能超过 128")]
    public string Key { get; set; } = string.Empty;

    /// <summary>ECB 或 CBC，默认 CBC。</summary>
    [StringLength(8)]
    public string Mode { get; set; } = "CBC";

    [StringLength(128)]
    public string? Iv { get; set; }
}

public class GuomiResultDto
{
    public string Algorithm { get; set; } = string.Empty;
    public string Mode { get; set; } = string.Empty;
    public string Result { get; set; } = string.Empty;
}

public class Sm2KeyPairDto
{
    public string PrivateKey { get; set; } = string.Empty;
    public string PublicKey { get; set; } = string.Empty;
}

public class Sm2SignRequest
{
    [Required(ErrorMessage = "文本不能为空")] [StringLength(20000, ErrorMessage = "文本长度不能超过 20000")] public string Text { get; set; } = string.Empty;
    [Required(ErrorMessage = "私钥不能为空")] [StringLength(128)] public string PrivateKey { get; set; } = string.Empty;
    [StringLength(64)] public string? UserId { get; set; }
}

public class Sm2VerifyRequest
{
    [Required(ErrorMessage = "文本不能为空")] [StringLength(20000, ErrorMessage = "文本长度不能超过 20000")] public string Text { get; set; } = string.Empty;
    [Required(ErrorMessage = "公钥不能为空")] [StringLength(256)] public string PublicKey { get; set; } = string.Empty;
    [Required(ErrorMessage = "签名不能为空")] [StringLength(256)] public string Signature { get; set; } = string.Empty;
    [StringLength(64)] public string? UserId { get; set; }
}

public class Sm2EncryptRequest
{
    [Required(ErrorMessage = "文本不能为空")] [StringLength(20000, ErrorMessage = "文本长度不能超过 20000")] public string Text { get; set; } = string.Empty;
    [Required(ErrorMessage = "公钥不能为空")] [StringLength(256)] public string PublicKey { get; set; } = string.Empty;
}

public class Sm2DecryptRequest
{
    [Required(ErrorMessage = "密文不能为空")] [StringLength(200000)] public string Cipher { get; set; } = string.Empty;
    [Required(ErrorMessage = "私钥不能为空")] [StringLength(128)] public string PrivateKey { get; set; } = string.Empty;
}
