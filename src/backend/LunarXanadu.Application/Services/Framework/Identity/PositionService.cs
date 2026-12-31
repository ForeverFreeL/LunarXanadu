// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/Identity/PositionService.cs
// 主要职责：负责岗位/职位（SysPosition）的分页查询、启用职位下拉列表、详情、新增、修改与软删除，
//           维护职位编码唯一性，并在删除前阻止删除仍被用户引用的职位。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Framework.Identity;

/// <summary>
/// 职位应用服务：管理系统职位基础数据（SysPosition）及其与用户的多对多关联（SysUserPosition）。
/// 职位继承 EntityBase，查询写入均受全局租户过滤器约束；删除为软删除且要求该职位未被任何用户绑定；
/// 职位详情/分页输出统一通过 IObjectMapper 映射为 PositionDto，避免手工字段遗漏。
/// </summary>
public class PositionService
{
    /// <summary>SqlSugar 数据库访问客户端，用于职位及用户职位关联表的查询与写入。</summary>
    private readonly ISqlSugarClient _db;
    /// <summary>对象映射器，将 SysPosition 实体映射为输出 DTO，保证字段映射口径一致。</summary>
    private readonly IObjectMapper _mapper;

    /// <summary>
    /// 注入数据库客户端与对象映射器；两者均为无状态依赖，由 DI 容器按请求作用域提供。
    /// </summary>
    public PositionService(ISqlSugarClient db, IObjectMapper mapper)
    {
        _db = db;
        _mapper = mapper;
    }

    /// <summary>
    /// 分页查询未删除职位：支持按关键字模糊匹配名称或编码、按状态精确筛选，
    /// 结果按 Sort 升序、Id 升序稳定排序，并返回 DTO 列表、总记录数及规范化后的分页参数。
    /// 空关键字会先 Trim，全空白时忽略关键字条件。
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
    /// 查询全部未删除且启用（Status 等于 1）的职位下拉选项，按 Sort 升序、Id 升序排列，
    /// 供用户表单分配职位等场景使用；不返回禁用或已软删除的职位。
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
    /// 按主键查询单个未删除职位的详情；职位不存在或已软删除时抛出 404 业务异常。
    /// </summary>
    public async Task<PositionDto> GetAsync(long id)
    {
        var position = await GetEntityAsync(id);
        return ToDto(position);
    }

    /// <summary>
    /// 新增职位：对编码做 Trim 后校验唯一性（包含已软删除记录，与数据库唯一索引口径一致），
    /// 重复时抛出 409；名称与编码去空白、备注空白归一为 null，写入创建人与创建时间并返回新职位 Id。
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
    /// 修改职位：先加载未删除实体（不存在抛 404），再校验修改后的编码在其它职位中不重复
    /// （校验排除当前职位自身，仍包含已软删除记录）；随后更新名称、编码、排序、状态、备注
    /// 及更新人/更新时间。已绑定该职位的用户无需变更关联，直接按 Id 生效。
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
    /// 软删除职位：先确认职位存在；若 SysUserPosition 中仍存在任何绑定记录（无论用户是否禁用），
    /// 则拒绝删除并提示“职位已分配给用户，不能删除”；否则仅标记 IsDeleted 并记录更新审计字段。
    /// </summary>
    public async Task DeleteAsync(long id, string currentAccount)
    {
        var position = await GetEntityAsync(id);
        // 关联表不区分租户/软删除，只要存在绑定即阻止删除，保证用户职位关联不悬空
        var assigned = await _db.Queryable<SysUserPosition>().AnyAsync(x => x.PositionId == id);
        if (assigned)
        {
            throw new BusinessException("职位已分配给用户，不能删除");
        }

        if (!DeleteModeContext.UseSoftDelete)
        {
            await _db.Deleteable<SysPosition>().Where(x => x.Id == id).ExecuteCommandAsync();
            return;
        }
        position.IsDeleted = true;
        position.UpdateBy = currentAccount;
        position.UpdateTime = DateTime.Now;
        await _db.Updateable(position).ExecuteCommandAsync();
    }

    /// <summary>
    /// 加载未软删除的职位实体；不存在或已软删除时抛出 404 业务异常。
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
    /// 使用对象映射器将职位实体转换为 PositionDto，供查询结果输出。
    /// </summary>
    private PositionDto ToDto(SysPosition position) => _mapper.Map<PositionDto>(position);

    /// <summary>
    /// 将可选文本去除首尾空白，空白内容统一归一为 null，避免写入无意义的空字符串。
    /// </summary>
    private static string? TrimToNull(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
