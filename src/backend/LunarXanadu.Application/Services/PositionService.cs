using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

public class PositionService
{
    private readonly ISqlSugarClient _db;

    public PositionService(ISqlSugarClient db)
    {
        _db = db;
    }

    public async Task<PageResult<PositionDto>> GetPageAsync(PositionQuery query)
    {
        var keyword = query.Keyword?.Trim();
        RefAsync<int> total = 0;

        var positions = await _db.Queryable<SysPosition>()
            .Where(x => !x.IsDeleted)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x => x.Name.Contains(keyword!) || x.Code.Contains(keyword!))
            .WhereIF(query.Status.HasValue, x => x.Status == query.Status!.Value)
            .OrderBy(x => x.Sort, OrderByType.Asc)
            .OrderBy(x => x.Id, OrderByType.Asc)
            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);

        return new PageResult<PositionDto>
        {
            Items = positions.Select(ToDto).ToList(),
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

    public async Task<List<PositionDto>> GetAllAsync()
    {
        var positions = await _db.Queryable<SysPosition>()
            .Where(x => !x.IsDeleted && x.Status == 1)
            .OrderBy(x => x.Sort, OrderByType.Asc)
            .OrderBy(x => x.Id, OrderByType.Asc)
            .ToListAsync();

        return positions.Select(ToDto).ToList();
    }

    public async Task<PositionDto> GetAsync(long id)
    {
        var position = await GetEntityAsync(id);
        return ToDto(position);
    }

    public async Task<long> CreateAsync(CreatePositionRequest request, string currentAccount)
    {
        var code = request.Code.Trim();
        if (await _db.Queryable<SysPosition>().AnyAsync(x => x.Code == code))
        {
            throw new BusinessException("职位编码已存在", 409);
        }

        var position = new SysPosition
        {
            Name = request.Name.Trim(),
            Code = code,
            Sort = request.Sort,
            Status = request.Status,
            Remark = TrimToNull(request.Remark),
            CreateBy = currentAccount,
            CreateTime = DateTime.Now
        };

        return await _db.Insertable(position).ExecuteReturnBigIdentityAsync();
    }

    public async Task UpdateAsync(long id, UpdatePositionRequest request, string currentAccount)
    {
        var position = await GetEntityAsync(id);
        var code = request.Code.Trim();
        if (await _db.Queryable<SysPosition>().AnyAsync(x => x.Code == code && x.Id != id))
        {
            throw new BusinessException("职位编码已存在", 409);
        }

        position.Name = request.Name.Trim();
        position.Code = code;
        position.Sort = request.Sort;
        position.Status = request.Status;
        position.Remark = TrimToNull(request.Remark);
        position.UpdateBy = currentAccount;
        position.UpdateTime = DateTime.Now;
        await _db.Updateable(position).ExecuteCommandAsync();
    }

    public async Task DeleteAsync(long id, string currentAccount)
    {
        var position = await GetEntityAsync(id);
        var assigned = await _db.Queryable<SysUserPosition>().AnyAsync(x => x.PositionId == id);
        if (assigned)
        {
            throw new BusinessException("职位已分配给用户，不能删除");
        }

        position.IsDeleted = true;
        position.UpdateBy = currentAccount;
        position.UpdateTime = DateTime.Now;
        await _db.Updateable(position).ExecuteCommandAsync();
    }

    private async Task<SysPosition> GetEntityAsync(long id)
    {
        var position = await _db.Queryable<SysPosition>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync();
        if (position is null)
        {
            throw new BusinessException("职位不存在", 404);
        }

        return position;
    }

    private static PositionDto ToDto(SysPosition position) => new()
    {
        Id = position.Id,
        Name = position.Name,
        Code = position.Code,
        Sort = position.Sort,
        Status = position.Status,
        Remark = position.Remark,
        CreateTime = position.CreateTime
    };

    private static string? TrimToNull(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
