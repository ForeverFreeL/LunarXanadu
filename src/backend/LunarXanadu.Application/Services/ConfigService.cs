// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/ConfigService.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;
using ConfigQuery = LunarXanadu.Core.Dtos.ConfigQuery;

namespace LunarXanadu.Application.Services;

/// <summary>
/// ConfigService：应用服务/处理器（src/backend/LunarXanadu.Application/Services/ConfigService.cs）
/// </summary>
public class ConfigService
{
    private readonly ISqlSugarClient _db;

    /// <summary>
    /// 构造函数：初始化 ConfigService 实例及其依赖
    /// </summary>
    public ConfigService(ISqlSugarClient db)
    {
        _db = db;
    }

    /// <summary>
    /// 分页查询（ConfigService.GetPageAsync）
    /// </summary>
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

    /// <summary>
    /// 获取（ConfigService.GetAsync）
    /// </summary>
    public async Task<ConfigDto> GetAsync(long id)
    {
        var config = await GetEntityAsync(id);
        return ToDto(config);
    }

    /// <summary>
    /// 创建（ConfigService.CreateAsync）
    /// </summary>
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

    /// <summary>
    /// 更新（ConfigService.UpdateAsync）
    /// </summary>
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

    /// <summary>
    /// 删除（ConfigService.DeleteAsync）
    /// </summary>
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

    /// <summary>
    /// 获取实体（ConfigService.GetEntityAsync）
    /// </summary>
    private async Task<SysConfig> GetEntityAsync(long id)
    {
        var config = await _db.Queryable<SysConfig>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync();
        if (config is null)
        {
            throw new BusinessException("配置不存在", 404);
        }

        return config;
    }

    /// <summary>
    /// 转换为 DTO（ConfigService.ToDto）
    /// </summary>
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

    /// <summary>
    /// Trim 转 Null（ConfigService.TrimToNull）
    /// </summary>
    private static string? TrimToNull(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
