using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

public class DomainEventService
{
    private readonly ISqlSugarClient _db;

    public DomainEventService(ISqlSugarClient db)
    {
        _db = db;
    }

    public async Task<PageResult<DomainEventDto>> GetPageAsync(DomainEventQuery query)
    {
        var keyword = query.Keyword?.Trim();
        var eventName = query.EventName?.Trim();
        RefAsync<int> total = 0;
        var list = await _db.Queryable<SysDomainEvent>()
            .Where(x => !x.IsDeleted)
            .WhereIF(query.Status.HasValue, x => x.Status == query.Status!.Value)
            .WhereIF(!string.IsNullOrWhiteSpace(eventName), x => x.EventName.Contains(eventName!))
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x =>
                x.EventName.Contains(keyword!) ||
                (x.Payload != null && x.Payload.Contains(keyword!)) ||
                (x.Error != null && x.Error.Contains(keyword!)))
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);

        return new PageResult<DomainEventDto>
        {
            Items = list.Select(x => new DomainEventDto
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
