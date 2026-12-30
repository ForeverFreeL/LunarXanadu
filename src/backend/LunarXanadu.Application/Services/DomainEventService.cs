// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/DomainEventService.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

/// <summary>
/// DomainEventService：应用服务/处理器（src/backend/LunarXanadu.Application/Services/DomainEventService.cs）
/// </summary>
public class DomainEventService
{
    private readonly ISqlSugarClient _db;
    private readonly ShardingSettings _shardingSettings;

    /// <summary>
    /// 构造函数：初始化 DomainEventService 实例及其依赖
    /// </summary>
    public DomainEventService(ISqlSugarClient db, ShardingSettings shardingSettings)
    {
        _db = db;
        _shardingSettings = shardingSettings;
    }

    /// <summary>
    /// 获取 Sharding 状态（DomainEventService.GetShardingStatusAsync）
    /// </summary>
    public async Task<DomainEventShardingStatusDto> GetShardingStatusAsync()
    {
        var tables = await DomainEventSharding.GetExistingTablesAsync(_db);
        return new DomainEventShardingStatusDto
        {
            Enabled = DomainEventSharding.IsEnabled(_shardingSettings),
            Strategy = "Monthly",
            CurrentTable = DomainEventSharding.TableFor(DateTime.Now),
            Tables = tables
        };
    }

    /// <summary>
    /// 分页查询（DomainEventService.GetPageAsync）
    /// </summary>
    public async Task<PageResult<DomainEventDto>> GetPageAsync(DomainEventQuery query)
    {
        var keyword = query.Keyword?.Trim();
        var eventName = query.EventName?.Trim();
        var tables = await DomainEventSharding.GetExistingTablesAsync(_db);
        var branches = tables.Select(table =>
            $"SELECT id AS Id, tenant_id AS TenantId, create_by AS CreateBy, create_time AS CreateTime, update_by AS UpdateBy, " +
            $"update_time AS UpdateTime, is_deleted AS IsDeleted, event_name AS EventName, payload AS Payload, status AS Status, " +
            $"error AS Error, occurred_at AS OccurredAt FROM {table}");
        var union = string.Join(" UNION ALL ", branches);
        var parameters = new List<SugarParameter> { new("@tenantId", TenantContext.CurrentTenantId) };
        var where = " WHERE IsDeleted = 0 AND TenantId = @tenantId";
        if (query.Status.HasValue)
        {
            where += " AND Status = @status";
            parameters.Add(new SugarParameter("@status", query.Status.Value));
        }

        if (!string.IsNullOrWhiteSpace(eventName))
        {
            where += " AND EventName LIKE @eventLike";
            parameters.Add(new SugarParameter("@eventLike", $"%{eventName}%"));
        }

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            where += " AND (EventName LIKE @keywordLike OR Payload LIKE @keywordLike OR Error LIKE @keywordLike)";
            parameters.Add(new SugarParameter("@keywordLike", $"%{keyword}%"));
        }

        var countRows = await _db.Ado.SqlQueryAsync<int>($"SELECT COUNT(1) AS Total FROM ({union}) t{where}", parameters.ToArray());
        var total = countRows.Count > 0 ? countRows[0] : 0;
        var offset = (query.NormalizedPageIndex - 1) * query.NormalizedPageSize;
        var pageParameters = new List<SugarParameter>(parameters)
        {
            new("@pageSize", query.NormalizedPageSize),
            new("@offset", offset)
        };
        var rows = await _db.Ado.SqlQueryAsync<SysDomainEvent>(
            $"SELECT * FROM ({union}) t{where} ORDER BY OccurredAt DESC, Id DESC LIMIT @pageSize OFFSET @offset",
            pageParameters.ToArray());
        return new PageResult<DomainEventDto>
        {
            Items = rows.Select(x => new DomainEventDto
            {
                Id = x.Id,
                EventName = x.EventName,
                Payload = x.Payload,
                Status = x.Status,
                Error = x.Error,
                OccurredAt = x.OccurredAt,
                CreateTime = x.CreateTime
            }).ToList(),
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }
}
