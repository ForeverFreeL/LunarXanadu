// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/SystemManagement/DictService.cs
// 主要职责：负责数据字典类型（SysDictType）与字典数据项（SysDictData）的完整维护，
//           包括分页/下拉查询、新增修改软删除、字典编码与同类型字典值唯一性校验，
//           并在类型编码变更或类型删除时同步迁移/清理其下字典数据。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Application.Common;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Framework.SystemManagement;

/// <summary>
/// 数据字典应用服务：管理系统字典类型与字典数据项两层级基础数据。
/// 字典类型以 Code 业务编码标识，字典数据通过 TypeCode 关联所属类型，同一类型下 Value 不可重复。
/// 类型编码变更时在同一数据库事务内把其下未删除字典数据的 TypeCode 级联更新为新编码；
/// 删除类型时在同一事务内软删除类型并物理清理该编码下的全部字典数据（含已软删除项），
/// 避免残留孤儿数据；所有实体受全局租户过滤器约束。
/// </summary>
public class DictService
{
    /// <summary>SqlSugar 数据库访问客户端，用于字典类型、字典数据查询与事务内更新。</summary>
    private readonly ISqlSugarClient _db;

    /// <summary>
    /// 注入数据库访问客户端；本服务无缓存或其他外部依赖，字典查询每次直接读取数据库。
    /// </summary>
    public DictService(ISqlSugarClient db)
    {
        _db = db;
    }

    /// <summary>
    /// 分页查询未删除字典类型：关键字模糊匹配类型名称或类型编码，可按状态精确筛选，
    /// 结果按 Id 升序排列，返回 DTO 列表、总数与规范化分页参数。
    /// </summary>
    public async Task<PageResult<DictTypeDto>> GetTypesPageAsync(DictTypeQuery query)
    {
        var keyword = query.Keyword?.Trim();
        RefAsync<int> total = 0;

        var types = await _db.Queryable<SysDictType>()
            .Where(x => !x.IsDeleted)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x => x.Name.Contains(keyword!) || x.Code.Contains(keyword!))
            .WhereIF(query.Status.HasValue, x => x.Status == query.Status!.Value)
            .OrderBy(x => x.Id, OrderByType.Asc)
            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);

        return new PageResult<DictTypeDto>
        {
            Items = types.Select(ToDto).ToList(),
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

    /// <summary>
    /// 查询全部未删除且已启用（Status 等于 1）的字典类型，按 Id 升序返回，
    /// 主要用于前端字典类型筛选、配置关联下拉等只需启用项的场景。
    /// </summary>
    public async Task<List<DictTypeDto>> GetAllTypesAsync()
    {
        var types = await _db.Queryable<SysDictType>()
            .Where(x => !x.IsDeleted && x.Status == 1)
            .OrderBy(x => x.Id, OrderByType.Asc)
            .ToListAsync();
        return types.Select(ToDto).ToList();
    }

    /// <summary>
    /// 按主键查询单个未删除字典类型的详情；不存在或已软删除时抛出 404 业务异常。
    /// </summary>
    public async Task<DictTypeDto> GetTypeAsync(long id)
    {
        var type = await GetTypeEntityAsync(id);
        return ToDto(type);
    }

    /// <summary>
    /// 新增字典类型：对类型编码 Trim 后校验全局唯一（校验包含已软删除记录，
    /// 与数据库编码唯一索引口径一致），重复时返回 409；名称去空白、备注空白归一为 null，
    /// 记录创建人与创建时间后返回新类型 Id。
    /// </summary>
    public async Task<long> CreateTypeAsync(CreateDictTypeRequest request, string currentAccount)
    {
        var code = request.Code.Trim();
        if (await _db.Queryable<SysDictType>().AnyAsync(x => x.Code == code))
        {
            throw new BusinessException("字典编码已存在", 409);
        }

        var type = new SysDictType
        {
            Name = request.Name.Trim(),
            Code = code,
            Status = request.Status,
            Remark = TrimToNull(request.Remark),
            CreateBy = currentAccount,
            CreateTime = DateTime.Now
        };

        return await _db.Insertable(type).ExecuteReturnBigIdentityAsync();
    }

    /// <summary>
    /// 修改字典类型：校验新编码在其它类型中不重复（排除自身但包含已软删除记录）；
    /// 若编码发生变化，则在同一个事务内更新类型记录，并把该旧编码下所有未删除字典数据的
    /// TypeCode 一并改为新编码（同时写入更新人/时间），保证类型与数据关联不断裂；
    /// 若编码未变则仅更新类型本身的名称、状态与备注。
    /// </summary>
    public async Task UpdateTypeAsync(long id, UpdateDictTypeRequest request, string currentAccount)
    {
        var type = await GetTypeEntityAsync(id);
        var newCode = request.Code.Trim();
        if (await _db.Queryable<SysDictType>().AnyAsync(x => x.Code == newCode && x.Id != id))
        {
            throw new BusinessException("字典编码已存在", 409);
        }

        var oldCode = type.Code;
        type.Name = request.Name.Trim();
        type.Code = newCode;
        type.Status = request.Status;
        type.Remark = TrimToNull(request.Remark);
        type.UpdateBy = currentAccount;
        type.UpdateTime = DateTime.Now;

        await _db.ExecuteInTransactionAsync(async () =>
        {
            await _db.Updateable(type).ExecuteCommandAsync();
            // 字典数据通过 TypeCode 字符串关联类型，编码变更必须同步迁移，且与类型更新同事务提交
            if (!string.Equals(oldCode, newCode, StringComparison.Ordinal))
            {
                await _db.Updateable<SysDictData>()
                    .SetColumns(x => new SysDictData { TypeCode = newCode, UpdateBy = currentAccount, UpdateTime = DateTime.Now })
                    .Where(x => x.TypeCode == oldCode && !x.IsDeleted)
                    .ExecuteCommandAsync();
            }
        });
    }

    /// <summary>
    /// 删除字典类型：先确认类型存在，然后在一个事务内软删除类型记录并物理删除该类型编码下
    /// 的全部字典数据（包含此前已软删除的数据项），防止留下无法通过类型访问的孤儿字典值；
    /// 物理删除字典数据不可恢复，属于级联清理语义。
    /// </summary>
    public async Task DeleteTypeAsync(long id, string currentAccount)
    {
        var type = await GetTypeEntityAsync(id);
        if (!DeleteModeContext.UseSoftDelete)
        {
            await _db.ExecuteInTransactionAsync(async () =>
            {
                await _db.Deleteable<SysDictType>().Where(x => x.Id == id).ExecuteCommandAsync();
                await _db.Deleteable<SysDictData>().Where(x => x.TypeCode == type.Code).ExecuteCommandAsync();
            });
            return;
        }
        type.IsDeleted = true;
        type.UpdateBy = currentAccount;
        type.UpdateTime = DateTime.Now;

        await _db.ExecuteInTransactionAsync(async () =>
        {
            await _db.Updateable(type).ExecuteCommandAsync();
            await _db.Deleteable<SysDictData>().Where(x => x.TypeCode == type.Code).ExecuteCommandAsync();
        });
    }

    /// <summary>
    /// 按类型编码查询字典数据列表：先对 TypeCode 与关键字 Trim，只返回未删除数据，
    /// 支持仅启用项过滤（OnlyEnabled）、按标签或值模糊搜索，结果按 Sort 升序、Id 升序排列；
    /// 不校验类型本身是否存在，类型不存在时自然返回空列表。
    /// </summary>
    public async Task<List<DictDataDto>> GetDataListAsync(DictDataQuery query)
    {
        var typeCode = query.TypeCode.Trim();
        var keyword = query.Keyword?.Trim();

        var list = await _db.Queryable<SysDictData>()
            .Where(x => x.TypeCode == typeCode && !x.IsDeleted)
            .WhereIF(query.OnlyEnabled, x => x.Status == 1)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x => x.Label.Contains(keyword!) || x.Value.Contains(keyword!))
            .OrderBy(x => x.Sort, OrderByType.Asc)
            .OrderBy(x => x.Id, OrderByType.Asc)
            .ToListAsync();

        return list.Select(ToDto).ToList();
    }

    /// <summary>
    /// 按主键查询单个未删除字典数据项的详情；不存在或已软删除时抛出 404 业务异常。
    /// </summary>
    public async Task<DictDataDto> GetDataAsync(long id)
    {
        var data = await GetDataEntityAsync(id);
        return ToDto(data);
    }

    /// <summary>
    /// 新增字典数据项：先校验所属字典类型存在且未删除（确保 TypeCode 合法），
    /// 再校验同一类型下未删除数据的 Value 不重复（重复返回 409）；随后写入标签、值、排序、
    /// 状态、是否默认、样式类与备注，返回新数据 Id。
    /// </summary>
    public async Task<long> CreateDataAsync(CreateDictDataRequest request, string currentAccount)
    {
        var typeCode = await EnsureTypeExistsAsync(request.TypeCode);
        var value = request.Value.Trim();
        // 同一字典类型下 Value 是业务实际存储与匹配的依据，必须在未删除范围内保持唯一
        if (await _db.Queryable<SysDictData>().AnyAsync(x => x.TypeCode == typeCode && x.Value == value && !x.IsDeleted))
        {
            throw new BusinessException("该字典值已存在", 409);
        }

        var data = new SysDictData
        {
            TypeCode = typeCode,
            Label = request.Label.Trim(),
            Value = value,
            Sort = request.Sort,
            Status = request.Status,
            IsDefault = request.IsDefault,
            CssClass = TrimToNull(request.CssClass),
            Remark = TrimToNull(request.Remark),
            CreateBy = currentAccount,
            CreateTime = DateTime.Now
        };

        return await _db.Insertable(data).ExecuteReturnBigIdentityAsync();
    }

    /// <summary>
    /// 修改字典数据项：加载未删除数据项（不存在抛 404），校验目标类型存在且未删除，
    /// 并校验新类型+新值组合在其它未删除数据项中不重复（排除自身，重复返回 409）；
    /// 允许通过修改 TypeCode 将数据项移动到另一个字典类型下。随后更新全部业务字段与更新审计字段。
    /// </summary>
    public async Task UpdateDataAsync(long id, UpdateDictDataRequest request, string currentAccount)
    {
        var data = await GetDataEntityAsync(id);
        var typeCode = await EnsureTypeExistsAsync(request.TypeCode);
        var value = request.Value.Trim();

        var duplicate = await _db.Queryable<SysDictData>()
            .AnyAsync(x => x.TypeCode == typeCode && x.Value == value && x.Id != id && !x.IsDeleted);
        if (duplicate)
        {
            throw new BusinessException("该字典值已存在", 409);
        }

        data.TypeCode = typeCode;
        data.Label = request.Label.Trim();
        data.Value = value;
        data.Sort = request.Sort;
        data.Status = request.Status;
        data.IsDefault = request.IsDefault;
        data.CssClass = TrimToNull(request.CssClass);
        data.Remark = TrimToNull(request.Remark);
        data.UpdateBy = currentAccount;
        data.UpdateTime = DateTime.Now;
        await _db.Updateable(data).ExecuteCommandAsync();
    }

    /// <summary>
    /// 软删除单个字典数据项：确认数据项存在后仅标记 IsDeleted 并记录更新人/更新时间，
    /// 不做物理删除，以便历史业务数据仍能通过原始 Value 追溯含义。
    /// </summary>
    public async Task DeleteDataAsync(long id, string currentAccount)
    {
        var data = await GetDataEntityAsync(id);
        if (!DeleteModeContext.UseSoftDelete)
        {
            await _db.Deleteable<SysDictData>().Where(x => x.Id == id).ExecuteCommandAsync();
            return;
        }
        data.IsDeleted = true;
        data.UpdateBy = currentAccount;
        data.UpdateTime = DateTime.Now;
        await _db.Updateable(data).ExecuteCommandAsync();
    }

    /// <summary>
    /// 校验字典类型编码对应的类型存在且未被软删除，不存在时抛出业务异常；
    /// 校验通过后返回 Trim 后的规范编码，供字典数据写入时统一使用，
    /// 避免因空白差异导致 TypeCode 关联不上类型。
    /// </summary>
    private async Task<string> EnsureTypeExistsAsync(string? typeCode)
    {
        var code = typeCode?.Trim() ?? string.Empty;
        var exists = await _db.Queryable<SysDictType>().AnyAsync(x => x.Code == code && !x.IsDeleted);
        if (!exists)
        {
            throw new BusinessException("字典类型不存在");
        }

        return code;
    }

    /// <summary>
    /// 加载未软删除的字典类型实体；不存在或已软删除时抛出 404 业务异常。
    /// </summary>
    private async Task<SysDictType> GetTypeEntityAsync(long id)
    {
        var type = await _db.Queryable<SysDictType>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync();
        if (type is null)
        {
            throw new BusinessException("字典类型不存在", 404);
        }

        return type;
    }

    /// <summary>
    /// 加载未软删除的字典数据项实体；不存在或已软删除时抛出 404 业务异常。
    /// </summary>
    private async Task<SysDictData> GetDataEntityAsync(long id)
    {
        var data = await _db.Queryable<SysDictData>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync();
        if (data is null)
        {
            throw new BusinessException("字典数据不存在", 404);
        }

        return data;
    }

    /// <summary>
    /// 将字典类型实体映射为 DictTypeDto，输出基础字段与创建时间。
    /// </summary>
    private static DictTypeDto ToDto(SysDictType type) => new()
    {
        Id = type.Id,
        Name = type.Name,
        Code = type.Code,
        Status = type.Status,
        Remark = type.Remark,
        CreateTime = type.CreateTime
    };

    /// <summary>
    /// 将字典数据实体映射为 DictDataDto，输出类型编码、标签值、排序、状态、默认标记与样式等字段。
    /// </summary>
    private static DictDataDto ToDto(SysDictData data) => new()
    {
        Id = data.Id,
        TypeCode = data.TypeCode,
        Label = data.Label,
        Value = data.Value,
        Sort = data.Sort,
        Status = data.Status,
        IsDefault = data.IsDefault,
        CssClass = data.CssClass,
        Remark = data.Remark,
        CreateTime = data.CreateTime
    };

    /// <summary>
    /// 将可选文本去除首尾空白，空白内容统一归一为 null。
    /// </summary>
    private static string? TrimToNull(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
