// ------------------------------------------------------------
// 平台工具控制器：为后台提供分布式雪花 ID 批量生成与远程 HTTP 连通性测试接口（路由 api/system/platform）。
// ID 生成接口受 system:platform:id 权限保护并限制单次数量；远程请求测试受 system:platform:remote-http 权限保护，
// 复用带 BaseAddress 相对路径约束与 AllowedHosts 主机白名单的 IHttpClientService，避免被用于任意地址 SSRF。
// ------------------------------------------------------------
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers.Modules.Platform;

/// <summary>
/// 平台工具模块的 HTTP 入口，面向运维与开发调试提供基础平台能力验证。
/// 提供按指定数量批量生成全局唯一雪花 ID 的接口，以及基于受控远程 HTTP 客户端对配置目标发起
/// GET/POST/PUT/DELETE 探测并返回状态码、响应体与错误信息的连通性测试接口。
/// </summary>
[ApiController]
[Route("api/system/platform")]
[Authorize]
public class PlatformController : ControllerBase
{
    /// <summary>
    /// 单次批量生成分布式 ID 的最大数量，防止一次请求生成过多编号导致响应过大或占用过多 CPU。
    /// </summary>
    private const int MaxBatchIdCount = 100;

    /// <summary>
    /// 雪花算法 ID 生成器：为 NextIds 接口逐个生成全局唯一、趋势递增的 long 型分布式编号。
    /// </summary>
    private readonly ISnowflakeIdGenerator _idGenerator;

    /// <summary>
    /// 受控远程 HTTP 客户端：执行 RemoteHttpTest 的远程请求，仅接受配置 BaseAddress 下的相对路径，
    /// 校验 AllowedHosts 白名单，并统一处理超时、HTTP 错误与响应反序列化。
    /// </summary>
    private readonly IHttpClientService _httpClientService;

    /// <summary>
    /// 雪花算法节点配置：向调用方返回当前实例使用的 WorkerId 与 DatacenterId，用于核对分布式节点配置。
    /// </summary>
    private readonly SnowflakeSettings _snowflakeSettings;

    /// <summary>
    /// 注入雪花 ID 生成器、受控远程 HTTP 客户端与雪花节点配置，支撑平台工具接口的编号生成和远程探测。
    /// </summary>
    /// <param name="idGenerator">分布式雪花 ID 生成器。</param>
    /// <param name="httpClientService">带相对路径与主机白名单限制的远程请求封装。</param>
    /// <param name="snowflakeSettings">当前实例的 WorkerId 与 DatacenterId 等雪花配置。</param>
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
    /// 批量生成指定数量的分布式唯一 ID。
    /// count 来自查询参数，默认 1，合法范围为 1 至 100，越界时抛出业务异常；
    /// 每个 ID 通过雪花算法生成并转为十进制字符串返回，同时返回当前实例的 WorkerId 与 DatacenterId 便于排查节点配置。
    /// </summary>
    /// <param name="count">本次生成的 ID 数量，默认 1，最大 100。</param>
    /// <returns>包含节点编号与 ID 字符串列表的批量结果。</returns>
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
    /// 对配置的远端服务发起一次 HTTP 连通性测试。
    /// 请求体指定相对路径 Path 与请求方法 Method（仅 GET/POST/PUT/DELETE，默认 GET）；
    /// GET/DELETE 不携带请求体，POST/PUT 固定发送 { ping: true } JSON 载荷，
    /// 实际请求由 IHttpClientService 校验相对路径和 AllowedHosts 白名单后发出，并返回 Success、StatusCode、Body 与 Error。
    /// </summary>
    /// <param name="request">远程测试的目标相对路径与 HTTP 方法。</param>
    /// <returns>远程请求的连通性结果 DTO。</returns>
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
