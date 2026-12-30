// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/OrgService.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Application.Common;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

/// <summary>
/// OrgService：应用服务/处理器（src/backend/LunarXanadu.Application/Services/OrgService.cs）
/// </summary>
public class OrgService
{
    private readonly ISqlSugarClient _db;

    /// <summary>
    /// 构造函数：初始化 OrgService 实例及其依赖
    /// </summary>
    public OrgService(ISqlSugarClient db)
    {
        _db = db;
    }

    /// <summary>
    /// 获取树（OrgService.GetTreeAsync）
    /// </summary>
    public async Task<List<OrgDto>> GetTreeAsync()
    {
        var orgs = await _db.Queryable<SysOrg>()
            .Where(x => !x.IsDeleted)
            .OrderBy(x => x.Sort, OrderByType.Asc)
            .OrderBy(x => x.Id, OrderByType.Asc)
            .ToListAsync();

        return TreeBuilder.BuildOrgTree(orgs);
    }

    /// <summary>
    /// 获取（OrgService.GetAsync）
    /// </summary>
    public async Task<OrgDto> GetAsync(long id)
    {
        var org = await GetEntityAsync(id);
        return TreeBuilder.ToOrgDto(org);
    }

    /// <summary>
    /// 创建（OrgService.CreateAsync）
    /// </summary>
    public async Task<long> CreateAsync(CreateOrgRequest request, string currentAccount)
    {
        await ValidateAsync(request, null);

        var org = new SysOrg
        {
            ParentId = request.ParentId,
            Name = request.Name.Trim(),
            Code = request.Code.Trim(),
            Sort = request.Sort,
            Leader = TrimToNull(request.Leader),
            Phone = TrimToNull(request.Phone),
            Email = TrimToNull(request.Email),
            Status = request.Status,
            Remark = TrimToNull(request.Remark),
            CreateBy = currentAccount,
            CreateTime = DateTime.Now
        };

        return await _db.Insertable(org).ExecuteReturnBigIdentityAsync();
    }

    /// <summary>
    /// 更新（OrgService.UpdateAsync）
    /// </summary>
    public async Task UpdateAsync(long id, UpdateOrgRequest request, string currentAccount)
    {
        var org = await GetEntityAsync(id);
        await ValidateAsync(request, id);

        org.ParentId = request.ParentId;
        org.Name = request.Name.Trim();
        org.Code = request.Code.Trim();
        org.Sort = request.Sort;
        org.Leader = TrimToNull(request.Leader);
        org.Phone = TrimToNull(request.Phone);
        org.Email = TrimToNull(request.Email);
        org.Status = request.Status;
        org.Remark = TrimToNull(request.Remark);
        org.UpdateBy = currentAccount;
        org.UpdateTime = DateTime.Now;
        await _db.Updateable(org).ExecuteCommandAsync();
    }

    /// <summary>
    /// 删除（OrgService.DeleteAsync）
    /// </summary>
    public async Task DeleteAsync(long id, string currentAccount)
    {
        var org = await GetEntityAsync(id);

        var hasChildren = await _db.Queryable<SysOrg>().AnyAsync(x => x.ParentId == id && !x.IsDeleted);
        if (hasChildren)
        {
            throw new BusinessException("存在下级机构，不能删除");
        }

        var hasUsers = await _db.Queryable<SysUser>().AnyAsync(x => x.OrgId == id && !x.IsDeleted);
        if (hasUsers)
        {
            throw new BusinessException("机构下存在用户，不能删除");
        }

        org.IsDeleted = true;
        org.UpdateBy = currentAccount;
        org.UpdateTime = DateTime.Now;
        await _db.Updateable(org).ExecuteCommandAsync();
    }

    /// <summary>
    /// 校验（OrgService.ValidateAsync）
    /// </summary>
    private async Task ValidateAsync(CreateOrgRequest request, long? currentId)
    {
        if (request.ParentId != 0)
        {
            if (currentId.HasValue && request.ParentId == currentId.Value)
            {
                throw new BusinessException("父机构不能选择自己");
            }

            var parent = await _db.Queryable<SysOrg>().Where(x => x.Id == request.ParentId && !x.IsDeleted).FirstAsync();
            if (parent is null)
            {
                throw new BusinessException("父机构不存在");
            }

            if (currentId.HasValue)
            {
                var all = await _db.Queryable<SysOrg>()
                    .Where(x => !x.IsDeleted)
                    .Select(x => new { x.Id, x.ParentId })
                    .ToListAsync();
                var parentId = request.ParentId;
                while (parentId != 0)
                {
                    if (parentId == currentId.Value)
                    {
                        throw new BusinessException("父机构不能选择自己的子节点");
                    }

                    var node = all.FirstOrDefault(x => x.Id == parentId);
                    if (node is null)
                    {
                        break;
                    }

                    parentId = node.ParentId;
                }
            }
        }

        var code = request.Code.Trim();
        var exists = currentId.HasValue
            ? await _db.Queryable<SysOrg>().AnyAsync(x => x.Code == code && x.Id != currentId.Value)
            : await _db.Queryable<SysOrg>().AnyAsync(x => x.Code == code);
        if (exists)
        {
            throw new BusinessException("机构编码已存在", 409);
        }
    }

    /// <summary>
    /// 获取实体（OrgService.GetEntityAsync）
    /// </summary>
    private async Task<SysOrg> GetEntityAsync(long id)
    {
        var org = await _db.Queryable<SysOrg>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync();
        if (org is null)
        {
            throw new BusinessException("机构不存在", 404);
        }

        return org;
    }

    /// <summary>
    /// Trim 转 Null（OrgService.TrimToNull）
    /// </summary>
    private static string? TrimToNull(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
