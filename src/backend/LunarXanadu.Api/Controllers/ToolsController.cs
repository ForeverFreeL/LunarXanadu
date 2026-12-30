// ------------------------------------------------------------
// 开放工具 · 通用工具箱控制器
// 提供无状态的在线开发与安全工具接口：Base64 编解码、URL 编解码、常用哈希、国密 SM3/SM4/SM2 运算、
// 二维码 SVG 生成，以及 UUID 与雪花 ID 批量生成；供后台“系统工具”页面调用。
// 路由前缀：api/tools；所有接口均要求登录并校验 Tools.Use 权限点。
// ------------------------------------------------------------
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

/// <summary>
/// 通用工具箱控制器（工具中心模块）。
/// 集中暴露纯计算型的日常开发辅助接口，覆盖文本编码转换（Base64、URL）、摘要哈希（MD5/SHA 系列、SM3）、
/// 国密对称与非对称密码工具（SM4 的 ECB/CBC 加解密、SM2 密钥对/签名验签/加解密）、二维码生成（输出 SVG），
/// 以及 UUID 和雪花算法 ID 的批量生成；除二维码与 ID 生成外，输入输出均为文本，不写入业务数据库。
/// </summary>
[ApiController]
[Route("api/tools")]
[Authorize]
public class ToolsController : ControllerBase
{
    /// <summary>UUID 与雪花 ID 批量生成接口允许的单次最大返回条数。</summary>
    private const int MaxBatchCount = 100;

    /// <summary>通用工具业务服务：封装 Base64 与 URL 编解码、哈希算法调度、SM3/SM4/SM2 国密运算、二维码 SVG 生成以及 UUID/雪花 ID 生成。</summary>
    private readonly ToolService _toolService;

    /// <summary>
    /// 注入通用工具业务服务，由其实施各类编解码、哈希、国密算法与 ID/二维码生成的实际计算。
    /// </summary>
    public ToolsController(ToolService toolService)
    {
        _toolService = toolService;
    }

    /// <summary>
    /// 将输入文本按 UTF-8 编码后转换为标准 Base64 字符串。
    /// 请求体的 Text 为待编码明文（必填，最长 20000 字符），返回结果放在 ToolTextResultDto.Result 中。
    /// </summary>
    [HttpPost("base64/encode")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<ToolTextResultDto> Base64Encode([FromBody] ToolTextRequest request)
        => ApiResult<ToolTextResultDto>.Ok(_toolService.Base64Encode(request.Text));

    /// <summary>
    /// 将 Base64 字符串解码并按 UTF-8 还原为文本。
    /// 请求体的 Text 为 Base64 内容（服务会先去除首尾空白）；格式非法时抛出“无效的 Base64 字符串”业务异常，
    /// 解码结果放在 ToolTextResultDto.Result 中。
    /// </summary>
    [HttpPost("base64/decode")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<ToolTextResultDto> Base64Decode([FromBody] ToolTextRequest request)
        => ApiResult<ToolTextResultDto>.Ok(_toolService.Base64Decode(request.Text));

    /// <summary>
    /// 对输入文本执行 URL 百分号编码。
    /// 请求体的 Text 为原始文本（必填，最长 20000 字符），按 RFC 3986 规则转义后返回编码结果。
    /// </summary>
    [HttpPost("url/encode")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<ToolTextResultDto> UrlEncode([FromBody] ToolTextRequest request)
        => ApiResult<ToolTextResultDto>.Ok(_toolService.UrlEncode(request.Text));

    /// <summary>
    /// 对 URL 百分号编码字符串执行解码。
    /// 请求体的 Text 为编码文本，非法转义序列会抛出“无效的 URL 编码字符串”业务异常，解码结果放在 ToolTextResultDto.Result 中。
    /// </summary>
    [HttpPost("url/decode")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<ToolTextResultDto> UrlDecode([FromBody] ToolTextRequest request)
        => ApiResult<ToolTextResultDto>.Ok(_toolService.UrlDecode(request.Text));

    /// <summary>
    /// 计算输入文本的摘要哈希。
    /// 请求体的 Text 为原文，Algorithm 为哈希算法（忽略大小写与连字符，支持 MD5、SHA1、SHA256、SHA512，默认 SHA256）；
    /// 返回规范化后的算法名和对应的小写十六进制摘要，不支持的算法会抛出业务异常。
    /// </summary>
    [HttpPost("hash")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<ToolHashResultDto> Hash([FromBody] ToolHashRequest request)
        => ApiResult<ToolHashResultDto>.Ok(_toolService.Hash(request.Text, request.Algorithm));

    /// <summary>
    /// 计算输入文本的国密 SM3 摘要哈希。
    /// 请求体的 Text 为 UTF-8 原文（必填，最长 20000 字符），返回算法标识 SM3、模式 Hash 以及小写十六进制摘要值。
    /// </summary>
    [HttpPost("sm3")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<GuomiResultDto> Sm3([FromBody] Sm3HashRequest request)
        => ApiResult<GuomiResultDto>.Ok(_toolService.Sm3Hash(request.Text));

    /// <summary>
    /// 使用国密 SM4 对称算法加密文本，采用 PKCS7 填充。
    /// 请求体包含待加密原文 Text、密钥 Key（16 字节原文或 32 位十六进制）、模式 Mode（ECB 或 CBC，默认 CBC）
    /// 以及 CBC 模式必需的 16 字节初始向量 Iv；返回算法 SM4、实际模式和十六进制小写密文。
    /// </summary>
    [HttpPost("sm4/encrypt")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<GuomiResultDto> Sm4Encrypt([FromBody] Sm4Request request)
        => ApiResult<GuomiResultDto>.Ok(_toolService.Sm4Encrypt(request));

    /// <summary>
    /// 使用国密 SM4 对称算法解密文本。
    /// 请求体的 Text 为十六进制密文，Key、Mode（ECB 或 CBC，默认 CBC）与 Iv 需与加密时一致；
    /// 密文格式、密钥、向量或填充不正确时抛出业务异常，成功返回算法 SM4、模式和按 UTF-8 还原的明文。
    /// </summary>
    [HttpPost("sm4/decrypt")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<GuomiResultDto> Sm4Decrypt([FromBody] Sm4Request request)
        => ApiResult<GuomiResultDto>.Ok(_toolService.Sm4Decrypt(request));

    /// <summary>
    /// 生成一对新的国密 SM2 非对称密钥。
    /// 无请求参数，返回 64 位十六进制私钥 PrivateKey 与由公钥点 X、Y 坐标拼接而成的 128 位十六进制公钥 PublicKey。
    /// </summary>
    [HttpPost("sm2/keypair")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<Sm2KeyPairDto> Sm2KeyPair()
        => ApiResult<Sm2KeyPairDto>.Ok(_toolService.Sm2GenerateKeyPair());

    /// <summary>
    /// 使用 SM2 私钥对文本生成数字签名。
    /// 请求体包含待签名原文 Text、64 位十六进制私钥 PrivateKey 及可选的签名用户标识 UserId（缺省使用标准默认值）；
    /// 返回算法 SM2、模式 Sign 以及由 r、s 拼接成的十六进制签名值。
    /// </summary>
    [HttpPost("sm2/sign")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<GuomiResultDto> Sm2Sign([FromBody] Sm2SignRequest request)
        => ApiResult<GuomiResultDto>.Ok(_toolService.Sm2Sign(request));

    /// <summary>
    /// 使用 SM2 公钥校验文本签名是否有效。
    /// 请求体包含原文 Text、公钥 PublicKey、签名 Signature 及可选的用户标识 UserId；
    /// 返回布尔值，签名匹配为 true，密钥或签名格式非法、验签不通过均为 false。
    /// </summary>
    [HttpPost("sm2/verify")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<bool> Sm2Verify([FromBody] Sm2VerifyRequest request)
        => ApiResult<bool>.Ok(_toolService.Sm2Verify(request));

    /// <summary>
    /// 使用 SM2 公钥加密文本，密文采用 C1C3C2 排列并以十六进制小写字符串返回。
    /// 请求体包含原文 Text 和公钥 PublicKey（128 位十六进制 X、Y 坐标拼接）；
    /// 返回算法 SM2、模式 Encrypt 及密文结果。
    /// </summary>
    [HttpPost("sm2/encrypt")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<GuomiResultDto> Sm2Encrypt([FromBody] Sm2EncryptRequest request)
        => ApiResult<GuomiResultDto>.Ok(_toolService.Sm2Encrypt(request));

    /// <summary>
    /// 使用 SM2 私钥解密密文。
    /// 请求体包含十六进制密文 Cipher 和 64 位十六进制私钥 PrivateKey；
    /// 服务会校验密文长度、C1 曲线点及 C3 摘要，失败时抛出业务异常，成功返回算法 SM2、模式 Decrypt 和 UTF-8 明文。
    /// </summary>
    [HttpPost("sm2/decrypt")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<GuomiResultDto> Sm2Decrypt([FromBody] Sm2DecryptRequest request)
        => ApiResult<GuomiResultDto>.Ok(_toolService.Sm2Decrypt(request));

    /// <summary>
    /// 将文本编码为二维码并返回 SVG 图形。
    /// 查询参数 text 为二维码承载内容（校验非空白且不超过 1000 字符），size 为 SVG 边长像素（默认 240，允许 80-800）；
    /// 使用 M 级纠错生成，返回原始文本和 SVG 标记字符串。
    /// </summary>
    [HttpGet("qrcode")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<QrCodeResultDto> QrCode([FromQuery] string text, [FromQuery] int size = 240)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new BusinessException("文本不能为空");
        if (text.Length > 1000) throw new BusinessException("文本长度不能超过 1000");
        if (size is < 80 or > 800) throw new BusinessException("size 取值范围为 80-800");
        return ApiResult<QrCodeResultDto>.Ok(_toolService.GenerateQrCode(text, size));
    }

    /// <summary>
    /// 批量生成标准 UUID 字符串。
    /// 查询参数 count 为生成数量（默认 1，允许 1-100），返回 count 个采用 D 格式（含连字符的 36 位）的 Guid 字符串列表。
    /// </summary>
    [HttpGet("uuid")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<List<string>> Uuid([FromQuery] int count = 1)
    {
        if (count is < 1 or > MaxBatchCount)
        {
            throw new BusinessException($"count 取值范围为 1-{MaxBatchCount}");
        }

        return ApiResult<List<string>>.Ok(_toolService.GenerateUuids(count));
    }

    /// <summary>
    /// 批量生成雪花算法（Snowflake）分布式数字 ID。
    /// 查询参数 count 为生成数量（默认 1，允许 1-100），由注入的雪花 ID 生成器逐条产生，返回十进制字符串列表。
    /// </summary>
    [HttpGet("snowflake")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<List<string>> Snowflake([FromQuery] int count = 1)
    {
        if (count is < 1 or > MaxBatchCount)
        {
            throw new BusinessException($"count 取值范围为 1-{MaxBatchCount}");
        }

        return ApiResult<List<string>>.Ok(_toolService.GenerateSnowflakeIds(count));
    }
}
