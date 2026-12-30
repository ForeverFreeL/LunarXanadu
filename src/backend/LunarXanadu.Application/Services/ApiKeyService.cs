// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/ApiKeyService.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.Security.Cryptography;
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

/// <summary>
/// ApiKeyService：应用服务/处理器（src/backend/LunarXanadu.Application/Services/ApiKeyService.cs）
/// </summary>
public class ApiKeyService
{
    private readonly ISqlSugarClient _db;

    /// <summary>
    /// 构造函数：初始化 ApiKeyService 实例及其依赖
    /// </summary>
    public ApiKeyService(ISqlSugarClient db) => _db = db;

    /// <summary>
    /// 分页查询（ApiKeyService.GetPageAsync）
    /// </summary>
    public async Task<PageResult<ApiKeyDto>> GetPageAsync(ApiKeyQuery query)
    {
        var keyword = query.Keyword?.Trim();
        var tenantId = TenantContext.CurrentTenantId;
        RefAsync<int> total = 0;
        var list = await _db.Queryable<SysApiKey>()
            .Where(x => !x.IsDeleted && x.TenantId == tenantId)
            .WhereIF(query.Status.HasValue, x => x.Status == query.Status!.Value)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x =>
                x.Name.Contains(keyword!) || x.AccessKey.Contains(keyword!) ||
                (x.Remark != null && x.Remark.Contains(keyword!)))
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);
        return new PageResult<ApiKeyDto>
        {
            Items = list.Select(ToDto).ToList(),
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

    /// <summary>
    /// 创建（ApiKeyService.CreateAsync）
    /// </summary>
    public async Task<ApiKeySecretDto> CreateAsync(CreateApiKeyRequest request, string account)
    {
        var now = DateTime.Now;
        if (request.ExpireTime.HasValue && request.ExpireTime.Value <= now)
            throw new BusinessException("过期时间必须晚于当前时间");
        var accessKey = await GenerateAccessKeyAsync();
        var secretKey = GenerateSecretKey();
        var entity = new SysApiKey
        {
            Name = request.Name.Trim(),
            AccessKey = accessKey,
            SecretKey = secretKey,
            TenantId = TenantContext.CurrentTenantId,
            Status = 1,
            ExpireTime = request.ExpireTime,
            Remark = request.Remark?.Trim(),
            CreateBy = account,
            CreateTime = now
        };
        entity.Id = await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
        return new ApiKeySecretDto
        {
            Id = entity.Id,
            Name = entity.Name,
            AccessKey = accessKey,
            SecretKey = secretKey,
            Message = "密钥仅在创建或重置时完整展示，请妥善保存"
        };
    }

    /// <summary>
    /// 更新（ApiKeyService.UpdateAsync）
    /// </summary>
    public async Task UpdateAsync(long id, UpdateApiKeyRequest request, string account)
    {
        var entity = await FindAsync(id);
        if (request.ExpireTime.HasValue && request.ExpireTime.Value <= DateTime.Now)
            throw new BusinessException("过期时间必须晚于当前时间");
        entity.Name = request.Name.Trim();
        entity.Status = request.Status;
        entity.ExpireTime = request.ExpireTime;
        entity.Remark = request.Remark?.Trim();
        entity.UpdateBy = account;
        entity.UpdateTime = DateTime.Now;
        await _db.Updateable(entity).ExecuteCommandAsync();
    }

    /// <summary>
    /// 重置凭证（ApiKeyService.ResetSecretAsync）
    /// </summary>
    public async Task<ApiKeySecretDto> ResetSecretAsync(long id, string account)
    {
        var entity = await FindAsync(id);
        entity.SecretKey = GenerateSecretKey();
        entity.UpdateBy = account;
        entity.UpdateTime = DateTime.Now;
        await _db.Updateable(entity).ExecuteCommandAsync();
        return new ApiKeySecretDto
        {
            Id = entity.Id,
            Name = entity.Name,
            AccessKey = entity.AccessKey,
            SecretKey = entity.SecretKey,
            Message = "密钥已重置，旧密钥立即失效"
        };
    }

    /// <summary>
    /// 删除（ApiKeyService.DeleteAsync）
    /// </summary>
    public async Task DeleteAsync(long id, string account)
    {
        _ = await FindAsync(id);
        await _db.Updateable<SysApiKey>()
            .SetColumns(x => new SysApiKey { IsDeleted = true, UpdateBy = account, UpdateTime = DateTime.Now })
            .Where(x => x.Id == id && !x.IsDeleted)
            .ExecuteCommandAsync();
    }

    /// <summary>
    /// 查找（ApiKeyService.FindAsync）
    /// </summary>
    private async Task<SysApiKey> FindAsync(long id)
    {
        var tenantId = TenantContext.CurrentTenantId;
        return await _db.Queryable<SysApiKey>()
            .Where(x => x.Id == id && !x.IsDeleted && x.TenantId == tenantId)
            .FirstAsync() ?? throw new BusinessException("API Key 不存在", 404);
    }

    /// <summary>
    /// 生成 Access 密钥（ApiKeyService.GenerateAccessKeyAsync）
    /// </summary>
    private async Task<string> GenerateAccessKeyAsync()
    {
        while (true)
        {
            var key = "ak_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(12)).ToLowerInvariant();
            if (!await _db.Queryable<SysApiKey>().AnyAsync(x => x.AccessKey == key)) return key;
        }
    }

    /// <summary>
    /// 生成凭证密钥（ApiKeyService.GenerateSecretKey）
    /// </summary>
    private static string GenerateSecretKey()
        => "sk_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();

    /// <summary>
    /// 转换为 DTO（ApiKeyService.ToDto）
    /// </summary>
    private static ApiKeyDto ToDto(SysApiKey x) => new()
    {
        Id = x.Id,
        Name = x.Name,
        AccessKey = x.AccessKey,
        SecretKeyMasked = string.IsNullOrEmpty(x.SecretKey) ? "******" : "sk_****" + x.SecretKey[^4..],
        TenantId = x.TenantId,
        Status = x.Status,
        ExpireTime = x.ExpireTime,
        LastUsedTime = x.LastUsedTime,
        Remark = x.Remark,
        CreateBy = x.CreateBy,
        CreateTime = x.CreateTime
    };
}
