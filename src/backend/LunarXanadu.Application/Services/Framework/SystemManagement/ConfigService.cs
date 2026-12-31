// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/SystemManagement/ConfigService.cs
// 主要职责：负责系统参数配置（SysConfig）的分页查询、详情、新增、修改与软删除，
//           保证配置键唯一、标记内置配置禁止删除，并支持按分组与关键字筛选。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;
using ConfigQuery = LunarXanadu.Core.Dtos.ConfigQuery;

namespace LunarXanadu.Application.Services.Framework.SystemManagement;

/// <summary>
/// 系统参数配置应用服务：维护键值型系统参数（SysConfig），供系统管理端进行参数日常维护。
/// 配置实体继承 EntityBase，自动受全局租户过滤器限制；所有查询过滤软删除记录，
/// 新增/修改对配置键（ConfigKey）做全表唯一校验，新增记录一律标记为非内置（IsBuiltIn = false），
/// 删除仅允许对非内置配置执行软删除；本服务直接操作数据库，不维护额外本地缓存。
/// </summary>
public class ConfigService
{
    /// <summary>SqlSugar 数据库访问客户端，用于系统参数配置表的查询与持久化。</summary>
    private readonly ISqlSugarClient _db;

    /// <summary>
    /// 注入数据库访问客户端；本服务无其他外部依赖或实例状态。
    /// </summary>
    public ConfigService(ISqlSugarClient db)
    {
        _db = db;
    }

    /// <summary>
    /// 分页查询未删除的系统配置：关键字同时模糊匹配配置名称与配置键，可按配置分组精确筛选，
    /// 结果按 Id 升序稳定排序，并返回 DTO 列表、总记录数与规范化后的分页参数。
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
    /// 按主键查询单条未删除配置的详情；记录不存在或已软删除时抛出 404 业务异常。
    /// 返回值包含配置键、配置值、分组、是否内置等完整字段。
    /// </summary>
    public async Task<ConfigDto> GetAsync(long id)
    {
        var config = await GetEntityAsync(id);
        return ToDto(config);
    }

    /// <summary>
    /// 新增系统配置：对配置键 Trim 后校验唯一性（校验范围包含已软删除记录，与唯一索引口径一致），
    /// 重复时抛出 409；配置值按原文保存不做裁剪，名称与分组去首尾空白，备注空白归一为 null；
    /// 新配置固定标记 IsBuiltIn = false，防止通过创建接口伪造不可删除的内置项，返回新配置 Id。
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
    /// 修改系统配置：先加载未删除实体（不存在抛 404），再校验新的配置键在其它配置中不重复
    /// （排除当前记录但包含已软删除记录）；随后更新名称、配置键、配置值、分组、备注及更新人/时间。
    /// 注意：更新不会修改 IsBuiltIn 标记，内置配置允许修改配置值但依旧不可删除。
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
    /// 软删除系统配置：先确认配置存在，若记录标记为内置配置（IsBuiltIn 为 true）
    /// 则抛出业务异常拒绝删除，保护系统运行所依赖的预置参数；校验通过后仅设置软删除标记
    /// 并记录更新人与更新时间，不物理删除数据。
    /// </summary>
    public async Task DeleteAsync(long id, string currentAccount)
    {
        var config = await GetEntityAsync(id);
        // 内置参数由系统初始化写入，删除会破坏默认行为，因此禁止通过接口移除
        if (config.IsBuiltIn)
        {
            throw new BusinessException("内置配置不能删除");
        }

        if (!DeleteModeContext.UseSoftDelete)
        {
            await _db.Deleteable<SysConfig>().Where(x => x.Id == id).ExecuteCommandAsync();
            return;
        }
        config.IsDeleted = true;
        config.UpdateBy = currentAccount;
        config.UpdateTime = DateTime.Now;
        await _db.Updateable(config).ExecuteCommandAsync();
    }

    /// <summary>
    /// 加载未软删除的配置实体，供详情查询与更新/删除复用；记录不存在时抛出 404 业务异常。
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
    /// 将配置实体映射为 ConfigDto，输出接口所需字段（不含审计字段 UpdateBy/UpdateTime）。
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
    /// 将可选文本去除首尾空白，空白内容统一归一为 null。
    /// </summary>
    private static string? TrimToNull(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
