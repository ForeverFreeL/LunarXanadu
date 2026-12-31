// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Modules/Platform/ApiKeyService.cs
// 主要职责：开放平台 API Key 生命周期管理。按当前租户隔离地分页查询、创建（生成唯一 AccessKey 与随机
//           SecretKey）、编辑名称/状态/过期时间、重置密钥、软删除 API Key，并对列表查询的 SecretKey 做脱敏展示；
//           所签发的 AK/SK 由 ApiKeyAuthMiddleware 用于 /api/open 接口的 HMAC-SHA256 签名校验与防重放。
// ------------------------------------------------------------
using System.Security.Cryptography;
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Modules.Platform;

/// <summary>
/// 开放平台 API Key 管理服务：面向系统管理端维护调用开放接口所需的凭证对。
/// 负责在当前租户范围内分页查询（SecretKey 始终脱敏）、创建凭证（生成全局唯一 ak_ 前缀 AccessKey
/// 与随机 sk_ 前缀 SecretKey，仅在创建/重置时返回完整明文）、编辑名称/启用状态/过期时间/备注、
/// 重置密钥（旧密钥立即失效）和软删除。密钥持久化后由 <c>ApiKeyAuthMiddleware</c> 在 /api/open
/// 请求中执行 HMAC-SHA256 验签、时间窗口与 Nonce 防重放校验；本服务自身不参与请求验签。
/// </summary>
public class ApiKeyService
{
    /// <summary>SqlSugar 数据库客户端：读写 sys_api_key 表，所有业务查询均结合当前租户上下文做租户隔离。</summary>
    private readonly ISqlSugarClient _db;

    /// <summary>
    /// 注入数据库客户端，供 API Key 的租户隔离查询、密钥生成落库、状态更新和软删除使用。
    /// </summary>
    public ApiKeyService(ISqlSugarClient db) => _db = db;

    /// <summary>
    /// 分页查询当前租户未删除的 API Key，按主键倒序返回脱敏 DTO：支持按状态（0 停用、1 启用）筛选，
    /// 关键字模糊匹配名称、AccessKey 或备注；任何情况下都不返回 SecretKey 明文，只返回
    /// <c>sk_****后四位</c> 形式的掩码（空密钥为 ******）。分页使用查询对象归一化后的页码和页大小。
    /// </summary>
    public async Task<PageResult<ApiKeyDto>> GetPageAsync(ApiKeyQuery query)
    {
        var keyword = query.Keyword?.Trim();
        // 显式读取当前租户 ID 并加入查询条件：sys_api_key 不参与全局租户过滤器，必须手动隔离不同租户的密钥。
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
    /// 在当前租户下创建一对开放平台 API Key 凭证：校验可选过期时间必须晚于当前时间，
    /// 通过密码学随机数生成全局唯一 AccessKey（ak_ 前缀）与随机 SecretKey（sk_ 前缀），
    /// 以启用状态（1）、当前租户 ID 和操作人审计信息落库，并返回仅此一次可见的完整密钥 DTO 与保存提示。
    /// 过期时间不合法时抛出业务异常。
    /// </summary>
    public async Task<ApiKeySecretDto> CreateAsync(CreateApiKeyRequest request, string account)
    {
        var now = DateTime.Now;
        // 过期时间必须严格晚于当前时间，避免创建即过期或历史时间造成调用端困惑。
        if (request.ExpireTime.HasValue && request.ExpireTime.Value <= now)
            throw new BusinessException("过期时间必须晚于当前时间");
        var accessKey = await GenerateAccessKeyAsync();
        var secretKey = GenerateSecretKey();
        var entity = new SysApiKey
        {
            Name = request.Name.Trim(),
            AccessKey = accessKey,
            SecretKey = secretKey,
            // 绑定当前登录租户，确保后续列表/编辑/删除与开放接口鉴权都限定在同一租户。
            TenantId = TenantContext.CurrentTenantId,
            Status = 1,
            ExpireTime = request.ExpireTime,
            Remark = request.Remark?.Trim(),
            CreateBy = account,
            CreateTime = now
        };
        entity.Id = await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
        // 完整 SecretKey 仅在本次响应返回，后续查询接口只提供掩码，因此通过 Message 提醒调用方妥善保存。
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
    /// 编辑当前租户下指定 API Key 的元数据与启用状态：租户内查找记录（不存在抛 404），
    /// 校验可选过期时间必须晚于当前时间，更新名称、状态（0 停用/1 启用）、过期时间、备注及修改审计字段。
    /// 不修改 AccessKey 与 SecretKey，凭证更换需通过重置密钥完成。
    /// </summary>
    public async Task UpdateAsync(long id, UpdateApiKeyRequest request, string account)
    {
        var entity = await FindAsync(id);
        if (request.ExpireTime.HasValue && request.ExpireTime.Value <= DateTime.Now)
            throw new BusinessException("过期时间必须晚于当前时间");
        // 仅更新可管理字段：AccessKey/SecretKey 与 TenantId 不可通过普通编辑修改，防止租户归属被篡改。
        entity.Name = request.Name.Trim();
        entity.Status = request.Status;
        entity.ExpireTime = request.ExpireTime;
        entity.Remark = request.Remark?.Trim();
        entity.UpdateBy = account;
        entity.UpdateTime = DateTime.Now;
        await _db.Updateable(entity).ExecuteCommandAsync();
    }

    /// <summary>
    /// 重置当前租户下指定 API Key 的 SecretKey：租户内查找记录（不存在抛 404），生成新的 24 字节随机 sk_ 密钥
    /// 覆盖旧值并记录修改审计信息。旧密钥立即失效（验签中间件按数据库最新 SecretKey 计算 HMAC），
    /// 返回包含原 AccessKey 与新 SecretKey 明文的一次性 DTO 及失效提示。
    /// </summary>
    public async Task<ApiKeySecretDto> ResetSecretAsync(long id, string account)
    {
        var entity = await FindAsync(id);
        // 仅轮换 SecretKey，AccessKey 保持不变，调用方只需更新本地签名密钥而无需更换请求头中的 Key 标识。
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
    /// 软删除当前租户下指定 API Key：先通过租户内 FindAsync 确认存在且可见（不存在抛 404），
    /// 再将 IsDeleted 置为 true 并记录操作人与更新时间。删除后验签中间件因过滤已删除记录而立即拒绝该 Key。
    /// </summary>
    public async Task DeleteAsync(long id, string account)
    {
        _ = await FindAsync(id);
        if (!DeleteModeContext.UseSoftDelete)
        {
            await _db.Deleteable<SysApiKey>().Where(x => x.Id == id).ExecuteCommandAsync();
            return;
        }
        await _db.Updateable<SysApiKey>()
            .SetColumns(x => new SysApiKey { IsDeleted = true, UpdateBy = account, UpdateTime = DateTime.Now })
            .Where(x => x.Id == id && !x.IsDeleted)
            .ExecuteCommandAsync();
    }

    /// <summary>
    /// 在当前租户范围内按主键查找未删除的 API Key 实体；不存在、已删除或属于其他租户时统一抛出
    /// 404“API Key 不存在”业务异常（不暴露跨租户记录是否存在），供编辑、重置、删除复用。
    /// </summary>
    private async Task<SysApiKey> FindAsync(long id)
    {
        var tenantId = TenantContext.CurrentTenantId;
        return await _db.Queryable<SysApiKey>()
            .Where(x => x.Id == id && !x.IsDeleted && x.TenantId == tenantId)
            .FirstAsync() ?? throw new BusinessException("API Key 不存在", 404);
    }

    /// <summary>
    /// 生成全局唯一的 AccessKey：使用密码学安全随机数取 12 字节并转小写十六进制，加上 <c>ak_</c> 前缀
    /// （总长 27 字符），循环查询数据库直至确认不存在重复（包括其他租户和已删除记录），避免历史 Key 冲突。
    /// </summary>
    private async Task<string> GenerateAccessKeyAsync()
    {
        while (true)
        {
            var key = "ak_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(12)).ToLowerInvariant();
            // 全局唯一性检查不加租户/软删除过滤，保证 AccessKey 在整张表范围内不重复，防止鉴权查询歧义。
            if (!await _db.Queryable<SysApiKey>().AnyAsync(x => x.AccessKey == key)) return key;
        }
    }

    /// <summary>
    /// 生成高熵 SecretKey：使用密码学安全随机数取 24 字节（192 位）并转小写十六进制，加上 <c>sk_</c> 前缀，
    /// 输出 51 字符随机密钥，供创建凭证和重置密钥使用；该值同时作为开放接口 HMAC-SHA256 签名密钥。
    /// </summary>
    private static string GenerateSecretKey()
        => "sk_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();

    /// <summary>
    /// 将 API Key 实体转换为列表 DTO：对 SecretKey 做脱敏，仅保留 <c>sk_****</c> 前缀和末 4 位，
    /// 密钥为空时返回 ******，绝不返回完整 SecretKey；同时携带租户、状态、过期时间、最后使用时间与创建审计字段。
    /// </summary>
    private static ApiKeyDto ToDto(SysApiKey x) => new()
    {
        Id = x.Id,
        Name = x.Name,
        AccessKey = x.AccessKey,
        // 列表脱敏：固定隐藏前缀与中间内容，仅保留末 4 位用于辨认密钥版本，空密钥统一展示六个星号。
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
