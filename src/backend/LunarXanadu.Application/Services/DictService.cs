// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/DictService.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Application.Common;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

/// <summary>
/// DictService：应用服务/处理器（src/backend/LunarXanadu.Application/Services/DictService.cs）
/// </summary>
public class DictService
{
    private readonly ISqlSugarClient _db;

    /// <summary>
    /// 构造函数：初始化 DictService 实例及其依赖
    /// </summary>
    public DictService(ISqlSugarClient db)
    {
        _db = db;
    }

    /// <summary>
    /// 获取类型分页（DictService.GetTypesPageAsync）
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
    /// 获取全部类型（DictService.GetAllTypesAsync）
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
    /// 获取类型（DictService.GetTypeAsync）
    /// </summary>
    public async Task<DictTypeDto> GetTypeAsync(long id)
    {
        var type = await GetTypeEntityAsync(id);
        return ToDto(type);
    }

    /// <summary>
    /// 创建类型（DictService.CreateTypeAsync）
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
    /// 更新类型（DictService.UpdateTypeAsync）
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
    /// 删除类型（DictService.DeleteTypeAsync）
    /// </summary>
    public async Task DeleteTypeAsync(long id, string currentAccount)
    {
        var type = await GetTypeEntityAsync(id);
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
    /// 获取数据列表（DictService.GetDataListAsync）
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
    /// 获取数据（DictService.GetDataAsync）
    /// </summary>
    public async Task<DictDataDto> GetDataAsync(long id)
    {
        var data = await GetDataEntityAsync(id);
        return ToDto(data);
    }

    /// <summary>
    /// 创建数据（DictService.CreateDataAsync）
    /// </summary>
    public async Task<long> CreateDataAsync(CreateDictDataRequest request, string currentAccount)
    {
        var typeCode = await EnsureTypeExistsAsync(request.TypeCode);
        var value = request.Value.Trim();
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
    /// 更新数据（DictService.UpdateDataAsync）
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
    /// 删除数据（DictService.DeleteDataAsync）
    /// </summary>
    public async Task DeleteDataAsync(long id, string currentAccount)
    {
        var data = await GetDataEntityAsync(id);
        data.IsDeleted = true;
        data.UpdateBy = currentAccount;
        data.UpdateTime = DateTime.Now;
        await _db.Updateable(data).ExecuteCommandAsync();
    }

    /// <summary>
    /// 确保类型 Exists（DictService.EnsureTypeExistsAsync）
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
    /// 获取类型实体（DictService.GetTypeEntityAsync）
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
    /// 获取数据实体（DictService.GetDataEntityAsync）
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
    /// 转换为 DTO（DictService.ToDto）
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
    /// 转换为 DTO（DictService.ToDto）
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
    /// Trim 转 Null（DictService.TrimToNull）
    /// </summary>
    private static string? TrimToNull(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
