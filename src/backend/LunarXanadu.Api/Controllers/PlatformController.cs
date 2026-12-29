using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

[ApiController]
[Route("api/system/platform")]
[Authorize]
public class PlatformController : ControllerBase
{
    private const int MaxBatchIdCount = 100;
    private readonly ISnowflakeIdGenerator _idGenerator;
    private readonly IHttpClientService _httpClientService;
    private readonly SnowflakeSettings _snowflakeSettings;

    public PlatformController(
        ISnowflakeIdGenerator idGenerator,
        IHttpClientService httpClientService,
        SnowflakeSettings snowflakeSettings)
    {
        _idGenerator = idGenerator;
        _httpClientService = httpClientService;
        _snowflakeSettings = snowflakeSettings;
    }

    [HttpGet("id")]
    [Permission(PermissionCodes.Platform.Id)]
    [OperationLog("平台工具", "生成分布式ID")]
    public ApiResult<PlatformIdBatchDto> NextIds([FromQuery] int count = 1)
    {
        if (count is < 1 or > MaxBatchIdCount)
        {
            throw new BusinessException($"count 取值范围为 1-{MaxBatchIdCount}");
        }

        var ids = new List<string>(count);
        for (var i = 0; i < count; i++)
        {
            ids.Add(_idGenerator.NextId().ToString());
        }

        return ApiResult<PlatformIdBatchDto>.Ok(new PlatformIdBatchDto
        {
            WorkerId = _snowflakeSettings.WorkerId.ToString(),
            DatacenterId = _snowflakeSettings.DatacenterId.ToString(),
            Ids = ids
        });
    }

    [HttpPost("remote-http/test")]
    [Permission(PermissionCodes.Platform.RemoteHttp)]
    [OperationLog("平台工具", "远程请求测试")]
    public async Task<ApiResult<PlatformRemoteResultDto>> RemoteHttpTest([FromBody] PlatformRemoteRequest request)
    {
        var method = (request.Method ?? "GET").Trim().ToUpperInvariant();
        var result = method switch
        {
            "GET" => await _httpClientService.GetAsync<string>(request.Path),
            "POST" => await _httpClientService.PostJsonAsync<string>(request.Path, new { ping = true }),
            "PUT" => await _httpClientService.PutJsonAsync<string>(request.Path, new { ping = true }),
            "DELETE" => await _httpClientService.DeleteAsync<string>(request.Path),
            _ => throw new BusinessException("请求方法仅支持 GET/POST/PUT/DELETE")
        };

        return ApiResult<PlatformRemoteResultDto>.Ok(new PlatformRemoteResultDto
        {
            Success = result.Success,
            StatusCode = result.StatusCode,
            Body = result.Data,
            Error = result.Error
        });
    }
}
