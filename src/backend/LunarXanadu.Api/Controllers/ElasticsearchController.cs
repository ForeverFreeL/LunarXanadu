// 全文检索监控控制器：暴露 Elasticsearch 集成开关状态查询与关键字搜索接口，供系统管理端验证检索能力并查看原始搜索结果。
// 实际连接参数由 IntegrationConfigService 中 elasticsearch 分类的启用配置优先决定，未配置时回退到本地 ElasticsearchSettings。
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Api.Controllers;

/// <summary>
/// Elasticsearch 检索控制器，挂载在 <c>api/monitor/elasticsearch</c> 路由下，归属于监控/运维能力。
/// 提供集成启用状态查询与按关键字搜索文档的调试入口；搜索时优先读取数据库中的激活集成配置（地址、索引、用户名密码或 ApiKey），
/// 未启用集成时返回空结果占位，接口权限复用领域事件列表权限。
/// </summary>
[ApiController]
[Route("api/monitor/elasticsearch")]
[Authorize]
public class ElasticsearchController : ControllerBase
{
    // Elasticsearch 适配服务：解析当前生效的集成配置并在启用时向指定索引发起搜索请求，未启用时返回提示性 JSON。
    private readonly ElasticsearchService _elasticsearch;

    /// <summary>
    /// 注入 Elasticsearch 适配服务 <paramref name="elasticsearch"/>，用于在动作方法中判断检索功能是否启用并执行实际查询。
    /// </summary>
    public ElasticsearchController(ElasticsearchService elasticsearch)
    {
        _elasticsearch = elasticsearch;
    }

    /// <summary>
    /// 查询 Elasticsearch 集成是否处于可用状态：当本地配置启用，或集成配置表中存在已启用的 elasticsearch 类型配置时返回 enabled=true。
    /// 仅返回启用标记，不校验远端连通性。
    /// </summary>
    [HttpGet("status")]
    [Permission(PermissionCodes.DomainEvent.List)]
    public ApiResult<object?> Status()
        => ApiResult<object?>.Ok(new { enabled = _elasticsearch.Enabled });

    /// <summary>
    /// 按关键字搜索 Elasticsearch 当前索引文档：<paramref name="q"/> 为可选的查询字符串（按 Elasticsearch 查询语法拼接到 q 参数），
    /// <paramref name="size"/> 为期望返回条数（默认 20，服务层会限制在 1 至 100 之间）。
    /// 返回结果包装在 raw 字段中为 Elasticsearch 原始响应 JSON；集成未启用时 raw 为包含 enabled=false 与空列表的 JSON，
    /// 远端返回非成功状态码时由服务抛出业务异常。
    /// </summary>
    [HttpGet("search")]
    [Permission(PermissionCodes.DomainEvent.List)]
    public async Task<ApiResult<object?>> Search([FromQuery] string? q, [FromQuery] int size = 20)
    {
        var body = await _elasticsearch.SearchAsync(q, size);
        return ApiResult<object?>.Ok(new { raw = body });
    }
}
