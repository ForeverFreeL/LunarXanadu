// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/Monitor/DomainEventService.cs
// 主要职责：负责领域事件的分表状态查询与跨分表分页检索。领域事件按发生月份水平拆分到
//           sys_domain_event_yyyyMM 月度分表，查询时会合并基础表与全部已存在分表，
//           并在合并结果上统一应用租户隔离、状态、事件名与关键字筛选。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Framework.Monitor;

/// <summary>
/// 领域事件查询应用服务：提供领域事件按月分表的状态查询（是否启用、分表策略、当前月份表名、
/// 已存在分表清单），以及跨基础表与全部月度分表的统一分页查询。查询通过 UNION ALL 合并各物理表，
/// 并以当前租户、未删除标记及状态/事件名/关键字条件进行过滤。
/// </summary>
public class DomainEventService
{
    /// <summary>SqlSugar 数据库客户端，用于枚举分表并执行原生 UNION 分页查询。</summary>
    private readonly ISqlSugarClient _db;

    /// <summary>分表配置，Enabled 控制领域事件是否写入按月拆分的物理分表。</summary>
    private readonly ShardingSettings _shardingSettings;

    /// <summary>
    /// 注入数据库客户端与分表配置；构造阶段不访问数据库，分表清单在查询时动态读取。
    /// </summary>
    public DomainEventService(ISqlSugarClient db, ShardingSettings shardingSettings)
    {
        _db = db;
        _shardingSettings = shardingSettings;
    }

    /// <summary>
    /// 查询领域事件分表状态：读取配置判断分表开关是否启用，返回固定策略 Monthly、
    /// 以当前时间计算的本月目标分表名，以及数据库中实际存在的基表与全部月度分表清单，
    /// 供运维确认分表是否按预期创建与启用。
    /// </summary>
    /// <returns>领域事件分表状态 DTO。</returns>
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
    /// 跨分表分页查询领域事件：先枚举基础表与所有已存在月度分表，逐表投影出统一列后
    /// 用 UNION ALL 合并成逻辑结果集；随后强制限定当前租户且未删除，并可选按处理状态、
    /// 事件名模糊匹配及关键字（事件名、负载、错误信息）模糊筛选；最后先统计总数，
    /// 再按 OccurredAt、Id 倒序以 LIMIT/OFFSET 取当前页并映射为 DTO。筛选值全部参数化传递。
    /// </summary>
    /// <param name="query">领域事件分页、状态、事件名与关键字查询条件。</param>
    /// <returns>当前页领域事件 DTO 列表及合并后的总条数。</returns>
    public async Task<PageResult<DomainEventDto>> GetPageAsync(DomainEventQuery query)
    {
        var keyword = query.Keyword?.Trim();
        var eventName = query.EventName?.Trim();
        var tables = await DomainEventSharding.GetExistingTablesAsync(_db);
        // 为每个物理表生成列结构一致的 SELECT 分支，使分表布局对上层查询透明。
        var branches = tables.Select(table =>
            $"SELECT id AS Id, tenant_id AS TenantId, create_by AS CreateBy, create_time AS CreateTime, update_by AS UpdateBy, " +
            $"update_time AS UpdateTime, is_deleted AS IsDeleted, event_name AS EventName, payload AS Payload, status AS Status, " +
            $"error AS Error, occurred_at AS OccurredAt FROM {table}");
        var union = string.Join(" UNION ALL ", branches);
        // 合并各分表后再统一过滤；租户条件通过参数传入以防止 SQL 注入并实现租户数据隔离。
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

        // 先对合并后的结果集统计总数，保证分页组件拿到跨全部分表的准确 Total。
        var countRows = await _db.Ado.SqlQueryAsync<int>($"SELECT COUNT(1) AS Total FROM ({union}) t{where}", parameters.ToArray());
        var total = countRows.Count > 0 ? countRows[0] : 0;
        // SQLite 使用 LIMIT/OFFSET 分页，偏移量由归一化页码与页大小换算得到。
        var offset = (query.NormalizedPageIndex - 1) * query.NormalizedPageSize;
        var pageParameters = new List<SugarParameter>(parameters)
        {
            new("@pageSize", query.NormalizedPageSize),
            new("@offset", offset)
        };
        // 按事件发生时间与主键倒序取当前页，保证最新事件优先展示且同秒事件顺序稳定。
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
