// ------------------------------------------------------------
// 文件说明：TenantMenuScopeService.cs 负责按租户所绑定套餐的 MenuIds 计算当前租户允许访问的菜单集合，
//          并自动补齐这些菜单的全部祖先目录节点，保证树形菜单/权限计算能够展示完整路径。
// 返回值约定：null 表示当前上下文不受套餐限制；空集合表示套餐未配置任何有效菜单，租户无菜单可访问。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Framework.Auth;

/// <summary>
/// 租户套餐菜单范围服务。根据当前租户（TenantContext.CurrentTenantId）所绑定且启用的套餐，
/// 解析 SysTenantPackage.MenuIds 中的逗号分隔菜单 ID，并沿 SysMenu.ParentId 向上补齐所有祖先目录节点，
/// 输出当前租户允许访问的菜单 ID 集合（包括启用与禁用菜单本身，具体启用状态由调用方再过滤）。
/// 租户为默认平台租户/未识别租户、未绑定套餐或套餐缺失/停用时返回 null 表示不限制；
/// 套餐存在但未配置有效菜单时返回空集合，表示该租户无任何可用菜单。
/// </summary>
public class TenantMenuScopeService
{
    /// <summary>数据库访问入口，用于查询租户、租户套餐以及菜单的父子关系。</summary>
    private readonly ISqlSugarClient _db;

    /// <summary>
    /// 注入数据库访问入口；构造时不计算菜单范围，也不缓存结果。
    /// </summary>
    public TenantMenuScopeService(ISqlSugarClient db) => _db = db;

    /// <summary>
    /// 计算当前租户允许访问的菜单 ID 集合。流程：当租户 ID 小于等于 1 时直接返回 null（不限制）；
    /// 否则查询未删除租户，未绑定 PackageId 返回 null；再查询未删除且启用的套餐，套餐不存在返回 null；
    /// 解析套餐 MenuIds 中所有大于 0 的合法 ID 得到初始集合：若初始集合为空则原样返回空集合；
    /// 否则加载全部未删除菜单的 ID 与 ParentId 映射，广度优先向上查找每个菜单的父节点并合并进集合，
    /// 直到所有祖先目录（ParentId 大于 0）都被包含。返回的集合为可修改的 HashSet。
    /// </summary>
    public async Task<HashSet<long>?> GetAllowedMenuIdsAsync()
    {
        var tenantId = TenantContext.CurrentTenantId;
        // 平台默认租户（<=1）以及未设置租户上下文时不做套餐限制。
        if (tenantId <= 1) return null;
        var tenant = await _db.Queryable<SysTenant>()
            .Where(x => x.Id == tenantId && !x.IsDeleted)
            .FirstAsync();
        // 租户不存在或未绑定套餐时保持向后兼容，按不限制处理；套餐被删除或停用时同样回退为不限制。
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
                // 忽略非数字、非正数及格式异常的分段，避免脏配置导致整体解析失败。
                if (long.TryParse(part.Trim(), out var id) && id > 0) allowed.Add(id);
            }
        }

        // 套餐未配置任何有效菜单时返回空集合，调用方据此判定该租户没有任何可见菜单。
        if (allowed.Count == 0) return allowed;

        var menus = await _db.Queryable<SysMenu>()
            .Where(x => !x.IsDeleted)
            .Select(x => new { x.Id, x.ParentId })
            .ToListAsync();
        var parentMap = menus.ToDictionary(x => x.Id, x => x.ParentId);
        // 从套餐直接授权的菜单出发，逐级向上补齐父目录，确保前端能渲染出完整菜单树路径。
        var queue = new Queue<long>(allowed);
        while (queue.Count > 0)
        {
            var id = queue.Dequeue();
            // allowed.Add 返回 false 表示父节点已在集合中，防止重复入队并兜底异常数据形成的环。
            if (parentMap.TryGetValue(id, out var parentId) && parentId > 0 && allowed.Add(parentId))
            {
                queue.Enqueue(parentId);
            }
        }

        return allowed;
    }
}
