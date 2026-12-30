// 运维监控模块 - 领域事件查询接口（路由前缀 api/monitor/events）
// 领域事件按月份分表存储，本控制器提供跨所有月度分表的分页查询（按当前租户隔离）以及分片启用状态、
// 分片策略、当前表名和已存在分表列表的观测接口，用于事件排查与分表运维。
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

/// <summary>
/// 领域事件监控控制器，挂载路由 api/monitor/events。
/// 面向运维监控场景提供领域事件记录的分页检索与分表状态查看：
/// 查询时会把所有已存在的月度事件分表 UNION 后按当前租户过滤，支持按事件名、状态和关键字筛选；
/// 同时可查看分片启用情况、分片策略、当前时间对应的月度表及存量分表清单，需 monitor:event:list 权限。
/// </summary>
[ApiController]
[Route("api/monitor/events")]
[Authorize]
public class DomainEventsController : ControllerBase
{
    /// <summary>
    /// 领域事件应用服务，负责获取月度事件分表清单、跨分表聚合分页查询事件记录，以及汇总分片配置与当前表信息。
    /// </summary>
    private readonly DomainEventService _domainEventService;

    /// <summary>
    /// 构造函数：注入领域事件应用服务，由其在查询时聚合各月度分表并返回事件数据或分片状态。
    /// </summary>
    public DomainEventsController(DomainEventService domainEventService)
    {
        _domainEventService = domainEventService;
    }

    /// <summary>
    /// 分页查询领域事件记录：自动合并当前已存在的全部月度事件分表，仅返回当前租户且未删除的记录；
    /// 支持按事件名 EventName 模糊匹配、状态 Status 精确筛选，以及关键字 Keyword 同时模糊匹配事件名、事件载荷 Payload 和错误信息 Error，
    /// 结果按发生时间 OccurredAt 倒序、Id 倒序分页返回。需要 monitor:event:list 权限。
    /// </summary>
    [HttpGet]
    [Permission(PermissionCodes.DomainEvent.List)]
    public async Task<ApiResult<PageResult<DomainEventDto>>> GetPage([FromQuery] DomainEventQuery query)
        => ApiResult<PageResult<DomainEventDto>>.Ok(await _domainEventService.GetPageAsync(query));

    /// <summary>
    /// 获取领域事件分片状态：返回分片功能是否启用 Enabled、当前分片策略 Strategy（Monthly 按月分表）、
    /// 当前时间对应的月度事件表名 CurrentTable，以及数据库中已存在的所有事件分表名称列表 Tables，供运维排查分表与数据分布。
    /// 需要 monitor:event:list 权限，只读查询。
    /// </summary>
    [HttpGet("sharding")]
    [Permission(PermissionCodes.DomainEvent.List)]
    public async Task<ApiResult<DomainEventShardingStatusDto>> GetShardingStatus()
        => ApiResult<DomainEventShardingStatusDto>.Ok(await _domainEventService.GetShardingStatusAsync());
}
