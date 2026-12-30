// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/ToolsController.cs（Web API 控制器、中间件、过滤器与后台服务）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

/// <summary>
/// ToolsController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/ToolsController.cs）
/// </summary>
[ApiController]
[Route("api/tools")]
[Authorize]
public class ToolsController : ControllerBase
{
    private const int MaxBatchCount = 100;
    private readonly ToolService _toolService;

    /// <summary>
    /// 构造函数：初始化 ToolsController 实例及其依赖
    /// </summary>
    public ToolsController(ToolService toolService)
    {
        _toolService = toolService;
    }

    /// <summary>
    /// 处理 Base64Encode 相关业务逻辑（ToolsController.Base64Encode）
    /// </summary>
    [HttpPost("base64/encode")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<ToolTextResultDto> Base64Encode([FromBody] ToolTextRequest request)
        => ApiResult<ToolTextResultDto>.Ok(_toolService.Base64Encode(request.Text));

    /// <summary>
    /// 处理 Base64Decode 相关业务逻辑（ToolsController.Base64Decode）
    /// </summary>
    [HttpPost("base64/decode")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<ToolTextResultDto> Base64Decode([FromBody] ToolTextRequest request)
        => ApiResult<ToolTextResultDto>.Ok(_toolService.Base64Decode(request.Text));

    /// <summary>
    /// 链接 Encode（ToolsController.UrlEncode）
    /// </summary>
    [HttpPost("url/encode")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<ToolTextResultDto> UrlEncode([FromBody] ToolTextRequest request)
        => ApiResult<ToolTextResultDto>.Ok(_toolService.UrlEncode(request.Text));

    /// <summary>
    /// 链接 Decode（ToolsController.UrlDecode）
    /// </summary>
    [HttpPost("url/decode")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<ToolTextResultDto> UrlDecode([FromBody] ToolTextRequest request)
        => ApiResult<ToolTextResultDto>.Ok(_toolService.UrlDecode(request.Text));

    /// <summary>
    /// 哈希（ToolsController.Hash）
    /// </summary>
    [HttpPost("hash")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<ToolHashResultDto> Hash([FromBody] ToolHashRequest request)
        => ApiResult<ToolHashResultDto>.Ok(_toolService.Hash(request.Text, request.Algorithm));

    /// <summary>
    /// SM 3（ToolsController.Sm3）
    /// </summary>
    [HttpPost("sm3")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<GuomiResultDto> Sm3([FromBody] Sm3HashRequest request)
        => ApiResult<GuomiResultDto>.Ok(_toolService.Sm3Hash(request.Text));

    /// <summary>
    /// SM 4 加密（ToolsController.Sm4Encrypt）
    /// </summary>
    [HttpPost("sm4/encrypt")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<GuomiResultDto> Sm4Encrypt([FromBody] Sm4Request request)
        => ApiResult<GuomiResultDto>.Ok(_toolService.Sm4Encrypt(request));

    /// <summary>
    /// SM 4 解密（ToolsController.Sm4Decrypt）
    /// </summary>
    [HttpPost("sm4/decrypt")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<GuomiResultDto> Sm4Decrypt([FromBody] Sm4Request request)
        => ApiResult<GuomiResultDto>.Ok(_toolService.Sm4Decrypt(request));

    /// <summary>
    /// SM 2 密钥 Pair（ToolsController.Sm2KeyPair）
    /// </summary>
    [HttpPost("sm2/keypair")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<Sm2KeyPairDto> Sm2KeyPair()
        => ApiResult<Sm2KeyPairDto>.Ok(_toolService.Sm2GenerateKeyPair());

    /// <summary>
    /// SM 2 签名（ToolsController.Sm2Sign）
    /// </summary>
    [HttpPost("sm2/sign")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<GuomiResultDto> Sm2Sign([FromBody] Sm2SignRequest request)
        => ApiResult<GuomiResultDto>.Ok(_toolService.Sm2Sign(request));

    /// <summary>
    /// SM 2 验证（ToolsController.Sm2Verify）
    /// </summary>
    [HttpPost("sm2/verify")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<bool> Sm2Verify([FromBody] Sm2VerifyRequest request)
        => ApiResult<bool>.Ok(_toolService.Sm2Verify(request));

    /// <summary>
    /// SM 2 加密（ToolsController.Sm2Encrypt）
    /// </summary>
    [HttpPost("sm2/encrypt")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<GuomiResultDto> Sm2Encrypt([FromBody] Sm2EncryptRequest request)
        => ApiResult<GuomiResultDto>.Ok(_toolService.Sm2Encrypt(request));

    /// <summary>
    /// SM 2 解密（ToolsController.Sm2Decrypt）
    /// </summary>
    [HttpPost("sm2/decrypt")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<GuomiResultDto> Sm2Decrypt([FromBody] Sm2DecryptRequest request)
        => ApiResult<GuomiResultDto>.Ok(_toolService.Sm2Decrypt(request));

    /// <summary>
    /// 二维码编码（ToolsController.QrCode）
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
    /// 处理 Uuid 相关业务逻辑（ToolsController.Uuid）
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
    /// 处理 Snowflake 相关业务逻辑（ToolsController.Snowflake）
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
