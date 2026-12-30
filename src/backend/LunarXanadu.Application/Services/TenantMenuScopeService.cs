// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/TenantMenuScopeService.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

/// <summary>根据租户绑定套餐的 menu_ids 计算当前租户允许访问的菜单集合（含祖先目录）。返回 null 表示不限制。</summary>
public class TenantMenuScopeService
{
    private readonly ISqlSugarClient _db;

    /// <summary>
    /// 构造函数：初始化 TenantMenuScopeService 实例及其依赖
    /// </summary>
    public TenantMenuScopeService(ISqlSugarClient db) => _db = db;

    /// <summary>
    /// 获取 Allowed 菜单编号列表（TenantMenuScopeService.GetAllowedMenuIdsAsync）
    /// </summary>
    public async Task<HashSet<long>?> GetAllowedMenuIdsAsync()
    {
        var tenantId = TenantContext.CurrentTenantId;
        if (tenantId <= 1) return null;
        var tenant = await _db.Queryable<SysTenant>()
            .Where(x => x.Id == tenantId && !x.IsDeleted)
            .FirstAsync();
        if (tenant?.PackageId is null) return null;
        var package = await _db.Queryable<SysTenantPackage>()
            .Where(x => x.Id == tenant.PackageId.Value && !x.IsDeleted && x.Status == 1)
            .FirstAsync();
        if (package is null) return null;

        var allowed = new HashSet<long>();
        if (!string.IsNullOrWhiteSpace(package.MenuIds))
        {
            foreach (var part in package.MenuIds.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                if (long.TryParse(part.Trim(), out var id) && id > 0) allowed.Add(id);
            }
        }

        if (allowed.Count == 0) return allowed;

        var menus = await _db.Queryable<SysMenu>()
            .Where(x => !x.IsDeleted)
            .Select(x => new { x.Id, x.ParentId })
            .ToListAsync();
        var parentMap = menus.ToDictionary(x => x.Id, x => x.ParentId);
        var queue = new Queue<long>(allowed);
        while (queue.Count > 0)
        {
            var id = queue.Dequeue();
            if (parentMap.TryGetValue(id, out var parentId) && parentId > 0 && allowed.Add(parentId))
            {
                queue.Enqueue(parentId);
            }
        }

        return allowed;
    }
}
