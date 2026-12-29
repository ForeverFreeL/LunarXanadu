using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;
using ConfigQuery = LunarXanadu.Core.Dtos.ConfigQuery;

namespace LunarXanadu.Application.Services;

public class ConfigService
{
    private readonly ISqlSugarClient _db;

    public ConfigService(ISqlSugarClient db)
    {
        _db = db;
    }

    public async Task<PageResult<ConfigDto>> GetPageAsync(ConfigQuery query)
    {
        var keyword = query.Keyword?.Trim();
        var groupName = query.GroupName?.Trim();
        RefAsync<int> total = 0;

        var list = await _db.Queryable<SysConfig>()
            .Where(x => !x.IsDeleted)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x => x.Name.Contains(keyword!) || x.ConfigKey.Contains(keyword!))
            .WhereIF(!string.IsNullOrWhiteSpace(groupName), x => x.GroupName == groupName)
            .OrderBy(x => x.Id, OrderByType.Asc)
            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);

        return new PageResult<ConfigDto>
        {
            Items = list.Select(ToDto).ToList(),
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

    public async Task<ConfigDto> GetAsync(long id)
    {
        var config = await GetEntityAsync(id);
        return ToDto(config);
    }

    public async Task<long> CreateAsync(CreateConfigRequest request, string currentAccount)
    {
        var key = request.ConfigKey.Trim();
        if (await _db.Queryable<SysConfig>().AnyAsync(x => x.ConfigKey == key))
        {
            throw new BusinessException("配置键已存在", 409);
        }

        var config = new SysConfig
        {
            Name = request.Name.Trim(),
            ConfigKey = key,
            ConfigValue = request.ConfigValue,
            GroupName = request.GroupName.Trim(),
            IsBuiltIn = false,
            Remark = TrimToNull(request.Remark),
            CreateBy = currentAccount,
            CreateTime = DateTime.Now
        };

        return await _db.Insertable(config).ExecuteReturnBigIdentityAsync();
    }

    public async Task UpdateAsync(long id, UpdateConfigRequest request, string currentAccount)
    {
        var config = await GetEntityAsync(id);
        var key = request.ConfigKey.Trim();
        if (await _db.Queryable<SysConfig>().AnyAsync(x => x.ConfigKey == key && x.Id != id))
        {
            throw new BusinessException("配置键已存在", 409);
        }

        config.Name = request.Name.Trim();
        config.ConfigKey = key;
        config.ConfigValue = request.ConfigValue;
        config.GroupName = request.GroupName.Trim();
        config.Remark = TrimToNull(request.Remark);
        config.UpdateBy = currentAccount;
        config.UpdateTime = DateTime.Now;
        await _db.Updateable(config).ExecuteCommandAsync();
    }

    public async Task DeleteAsync(long id, string currentAccount)
    {
        var config = await GetEntityAsync(id);
        if (config.IsBuiltIn)
        {
            throw new BusinessException("内置配置不能删除");
        }

        config.IsDeleted = true;
        config.UpdateBy = currentAccount;
        config.UpdateTime = DateTime.Now;
        await _db.Updateable(config).ExecuteCommandAsync();
    }

    private async Task<SysConfig> GetEntityAsync(long id)
    {
        var config = await _db.Queryable<SysConfig>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync();
        if (config is null)
        {
            throw new BusinessException("配置不存在", 404);
        }

        return config;
    }

    private static ConfigDto ToDto(SysConfig config) => new()
    {
        Id = config.Id,
        Name = config.Name,
        ConfigKey = config.ConfigKey,
        ConfigValue = config.ConfigValue,
        GroupName = config.GroupName,
        IsBuiltIn = config.IsBuiltIn,
        Remark = config.Remark,
        CreateTime = config.CreateTime
    };

    private static string? TrimToNull(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
