// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Common/TreeBuilder.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Common;

/// <summary>
/// TreeBuilder：类型定义（src/backend/LunarXanadu.Application/Common/TreeBuilder.cs）
/// </summary>
public static class TreeBuilder
{
    /// <summary>
    /// 转菜单 DTO（TreeBuilder.ToMenuDto）
    /// </summary>
    public static MenuDto ToMenuDto(SysMenu m) => new()
    {
        Id = m.Id,
        ParentId = m.ParentId,
        Name = m.Name,
        Type = m.Type,
        Path = m.Path,
        Component = m.Component,
        PermissionCode = m.PermissionCode,
        Icon = m.Icon,
        Sort = m.Sort,
        Visible = m.Visible,
        KeepAlive = m.KeepAlive,
        IsExternal = m.IsExternal,
        Status = m.Status,
        Remark = m.Remark,
        CreateTime = m.CreateTime
    };

    /// <summary>
    /// 构建菜单树（TreeBuilder.BuildMenuTree）
    /// </summary>
    public static List<MenuDto> BuildMenuTree(IEnumerable<SysMenu> menus)
    {
        var dtos = menus.Select(ToMenuDto).ToList();
        return BuildTree(dtos, x => x.Id, x => x.ParentId, x => x.Children, x => x.Sort);
    }

    /// <summary>
    /// 转机构 DTO（TreeBuilder.ToOrgDto）
    /// </summary>
    public static OrgDto ToOrgDto(SysOrg o) => new()
    {
        Id = o.Id,
        ParentId = o.ParentId,
        Name = o.Name,
        Code = o.Code,
        Sort = o.Sort,
        Leader = o.Leader,
        Phone = o.Phone,
        Email = o.Email,
        Status = o.Status,
        Remark = o.Remark,
        CreateTime = o.CreateTime
    };

    /// <summary>
    /// 构建机构树（TreeBuilder.BuildOrgTree）
    /// </summary>
    public static List<OrgDto> BuildOrgTree(IEnumerable<SysOrg> orgs)
    {
        var dtos = orgs.Select(ToOrgDto).ToList();
        return BuildTree(dtos, x => x.Id, x => x.ParentId, x => x.Children, x => x.Sort);
    }

    /// <summary>
    /// 构建树（TreeBuilder.BuildTree）
    /// </summary>
    private static List<T> BuildTree<T>(
        List<T> nodes,
        Func<T, long> getId,
        Func<T, long> getParentId,
        Func<T, List<T>> getChildren,
        Func<T, int> getSort)
    {
        var lookup = nodes.ToDictionary(getId);
        var roots = new List<T>();
        foreach (var node in nodes)
        {
            var parentId = getParentId(node);
            if (parentId != 0 && lookup.TryGetValue(parentId, out var parent))
            {
                getChildren(parent).Add(node);
            }
            else
            {
                roots.Add(node);
            }
        }

        SortRecursive(roots, getChildren, getSort, getId);
        return roots;
    }

    /// <summary>
    /// 排序 Recursive（TreeBuilder.SortRecursive）
    /// </summary>
    private static void SortRecursive<T>(List<T> nodes, Func<T, List<T>> getChildren, Func<T, int> getSort, Func<T, long> getId)
    {
        nodes.Sort((a, b) =>
        {
            var cmp = getSort(a).CompareTo(getSort(b));
            return cmp != 0 ? cmp : getId(a).CompareTo(getId(b));
        });

        foreach (var node in nodes)
        {
            var children = getChildren(node);
            if (children.Count > 0)
            {
                SortRecursive(children, getChildren, getSort, getId);
            }
        }
    }
}
