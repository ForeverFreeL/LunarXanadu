// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/PlatformController.cs（Web API 控制器、中间件、过滤器与后台服务）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

/// <summary>
/// PlatformController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/PlatformController.cs）
/// </summary>
[ApiController]
[Route("api/system/platform")]
[Authorize]
public class PlatformController : ControllerBase
{
    private const int MaxBatchIdCount = 100;
    private readonly ISnowflakeIdGenerator _idGenerator;
    private readonly IHttpClientService _httpClientService;
    private readonly SnowflakeSettings _snowflakeSettings;

    /// <summary>
    /// 构造函数：初始化 PlatformController 实例及其依赖
    /// </summary>
    public PlatformController(
        ISnowflakeIdGenerator idGenerator,
        IHttpClientService httpClientService,
        SnowflakeSettings snowflakeSettings)
    {
        _idGenerator = idGenerator;
        _httpClientService = httpClientService;
        _snowflakeSettings = snowflakeSettings;
    }

    /// <summary>
    /// Next 编号列表（PlatformController.NextIds）
    /// </summary>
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

    /// <summary>
    /// Remote http 测试（PlatformController.RemoteHttpTest）
    /// </summary>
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
