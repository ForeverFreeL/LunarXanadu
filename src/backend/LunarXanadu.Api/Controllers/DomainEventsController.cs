// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/DomainEventsController.cs（Web API 控制器、中间件、过滤器与后台服务）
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
/// DomainEventsController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/DomainEventsController.cs）
/// </summary>
[ApiController]
[Route("api/monitor/events")]
[Authorize]
public class DomainEventsController : ControllerBase
{
    private readonly DomainEventService _domainEventService;

    /// <summary>
    /// 构造函数：初始化 DomainEventsController 实例及其依赖
    /// </summary>
    public DomainEventsController(DomainEventService domainEventService)
    {
        _domainEventService = domainEventService;
    }

    /// <summary>
    /// 分页查询（DomainEventsController.GetPage）
    /// </summary>
    [HttpGet]
    [Permission(PermissionCodes.DomainEvent.List)]
    public async Task<ApiResult<PageResult<DomainEventDto>>> GetPage([FromQuery] DomainEventQuery query)
        => ApiResult<PageResult<DomainEventDto>>.Ok(await _domainEventService.GetPageAsync(query));

    /// <summary>
    /// 获取 Sharding 状态（DomainEventsController.GetShardingStatus）
    /// </summary>
    [HttpGet("sharding")]
    [Permission(PermissionCodes.DomainEvent.List)]
    public async Task<ApiResult<DomainEventShardingStatusDto>> GetShardingStatus()
        => ApiResult<DomainEventShardingStatusDto>.Ok(await _domainEventService.GetShardingStatusAsync());
}
