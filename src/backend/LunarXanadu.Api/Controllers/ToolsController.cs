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
