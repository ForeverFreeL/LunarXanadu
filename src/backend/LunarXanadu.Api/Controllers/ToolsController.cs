using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

[ApiController]
[Route("api/tools")]
[Authorize]
public class ToolsController : ControllerBase
{
    private const int MaxBatchCount = 100;
    private readonly ToolService _toolService;

    public ToolsController(ToolService toolService)
    {
        _toolService = toolService;
    }

    [HttpPost("base64/encode")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<ToolTextResultDto> Base64Encode([FromBody] ToolTextRequest request)
        => ApiResult<ToolTextResultDto>.Ok(_toolService.Base64Encode(request.Text));

    [HttpPost("base64/decode")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<ToolTextResultDto> Base64Decode([FromBody] ToolTextRequest request)
        => ApiResult<ToolTextResultDto>.Ok(_toolService.Base64Decode(request.Text));

    [HttpPost("url/encode")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<ToolTextResultDto> UrlEncode([FromBody] ToolTextRequest request)
        => ApiResult<ToolTextResultDto>.Ok(_toolService.UrlEncode(request.Text));

    [HttpPost("url/decode")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<ToolTextResultDto> UrlDecode([FromBody] ToolTextRequest request)
        => ApiResult<ToolTextResultDto>.Ok(_toolService.UrlDecode(request.Text));

    [HttpPost("hash")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<ToolHashResultDto> Hash([FromBody] ToolHashRequest request)
        => ApiResult<ToolHashResultDto>.Ok(_toolService.Hash(request.Text, request.Algorithm));

    [HttpPost("sm3")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<GuomiResultDto> Sm3([FromBody] Sm3HashRequest request)
        => ApiResult<GuomiResultDto>.Ok(_toolService.Sm3Hash(request.Text));

    [HttpPost("sm4/encrypt")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<GuomiResultDto> Sm4Encrypt([FromBody] Sm4Request request)
        => ApiResult<GuomiResultDto>.Ok(_toolService.Sm4Encrypt(request));

    [HttpPost("sm4/decrypt")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<GuomiResultDto> Sm4Decrypt([FromBody] Sm4Request request)
        => ApiResult<GuomiResultDto>.Ok(_toolService.Sm4Decrypt(request));

    [HttpPost("sm2/keypair")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<Sm2KeyPairDto> Sm2KeyPair()
        => ApiResult<Sm2KeyPairDto>.Ok(_toolService.Sm2GenerateKeyPair());

    [HttpPost("sm2/sign")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<GuomiResultDto> Sm2Sign([FromBody] Sm2SignRequest request)
        => ApiResult<GuomiResultDto>.Ok(_toolService.Sm2Sign(request));

    [HttpPost("sm2/verify")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<bool> Sm2Verify([FromBody] Sm2VerifyRequest request)
        => ApiResult<bool>.Ok(_toolService.Sm2Verify(request));

    [HttpPost("sm2/encrypt")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<GuomiResultDto> Sm2Encrypt([FromBody] Sm2EncryptRequest request)
        => ApiResult<GuomiResultDto>.Ok(_toolService.Sm2Encrypt(request));

    [HttpPost("sm2/decrypt")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<GuomiResultDto> Sm2Decrypt([FromBody] Sm2DecryptRequest request)
        => ApiResult<GuomiResultDto>.Ok(_toolService.Sm2Decrypt(request));

    [HttpGet("qrcode")]
    [Permission(PermissionCodes.Tools.Use)]
    public ApiResult<QrCodeResultDto> QrCode([FromQuery] string text, [FromQuery] int size = 240)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new BusinessException("文本不能为空");
        if (text.Length > 1000) throw new BusinessException("文本长度不能超过 1000");
        if (size is < 80 or > 800) throw new BusinessException("size 取值范围为 80-800");
        return ApiResult<QrCodeResultDto>.Ok(_toolService.GenerateQrCode(text, size));
    }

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
