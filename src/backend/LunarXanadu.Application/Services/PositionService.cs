// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/PositionService.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

/// <summary>
/// PositionService：应用服务/处理器（src/backend/LunarXanadu.Application/Services/PositionService.cs）
/// </summary>
public class PositionService
{
    private readonly ISqlSugarClient _db;
    private readonly IObjectMapper _mapper;

    /// <summary>
    /// 构造函数：初始化 PositionService 实例及其依赖
    /// </summary>
    public PositionService(ISqlSugarClient db, IObjectMapper mapper)
    {
        _db = db;
        _mapper = mapper;
    }

    /// <summary>
    /// 分页查询（PositionService.GetPageAsync）
    /// </summary>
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

    /// <summary>
    /// 获取全部（PositionService.GetAllAsync）
    /// </summary>
    public async Task<List<PositionDto>> GetAllAsync()
    {
        var positions = await _db.Queryable<SysPosition>()
            .Where(x => !x.IsDeleted && x.Status == 1)
            .OrderBy(x => x.Sort, OrderByType.Asc)
            .OrderBy(x => x.Id, OrderByType.Asc)
            .ToListAsync();

        return positions.Select(ToDto).ToList();
    }

    /// <summary>
    /// 获取（PositionService.GetAsync）
    /// </summary>
    public async Task<PositionDto> GetAsync(long id)
    {
        var position = await GetEntityAsync(id);
        return ToDto(position);
    }

    /// <summary>
    /// 创建（PositionService.CreateAsync）
    /// </summary>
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

    /// <summary>
    /// 更新（PositionService.UpdateAsync）
    /// </summary>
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

    /// <summary>
    /// 删除（PositionService.DeleteAsync）
    /// </summary>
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

    /// <summary>
    /// 获取实体（PositionService.GetEntityAsync）
    /// </summary>
    private async Task<SysPosition> GetEntityAsync(long id)
    {
        var position = await _db.Queryable<SysPosition>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync();
        if (position is null)
        {
            throw new BusinessException("职位不存在", 404);
        }

        return position;
    }

    /// <summary>
    /// 转换为 DTO（PositionService.ToDto）
    /// </summary>
    private PositionDto ToDto(SysPosition position) => _mapper.Map<PositionDto>(position);

    /// <summary>
    /// Trim 转 Null（PositionService.TrimToNull）
    /// </summary>
    private static string? TrimToNull(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
