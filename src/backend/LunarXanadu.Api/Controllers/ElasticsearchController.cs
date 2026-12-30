// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/ElasticsearchController.cs（Web API 控制器、中间件、过滤器与后台服务）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Api.Controllers;

/// <summary>
/// ElasticsearchController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/ElasticsearchController.cs）
/// </summary>
[ApiController]
[Route("api/monitor/elasticsearch")]
[Authorize]
public class ElasticsearchController : ControllerBase
{
    private readonly ElasticsearchService _elasticsearch;

    /// <summary>
    /// 构造函数：初始化 ElasticsearchController 实例及其依赖
    /// </summary>
    public ElasticsearchController(ElasticsearchService elasticsearch)
    {
        _elasticsearch = elasticsearch;
    }

    /// <summary>
    /// 状态（ElasticsearchController.Status）
    /// </summary>
    [HttpGet("status")]
    [Permission(PermissionCodes.DomainEvent.List)]
    public ApiResult<object?> Status()
        => ApiResult<object?>.Ok(new { enabled = _elasticsearch.Enabled });

    /// <summary>
    /// 搜索（ElasticsearchController.Search）
    /// </summary>
    [HttpGet("search")]
    [Permission(PermissionCodes.DomainEvent.List)]
    public async Task<ApiResult<object?>> Search([FromQuery] string? q, [FromQuery] int size = 20)
    {
        var body = await _elasticsearch.SearchAsync(q, size);
        return ApiResult<object?>.Ok(new { raw = body });
    }
}
