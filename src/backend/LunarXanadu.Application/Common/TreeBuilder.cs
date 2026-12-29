using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Common;

public static class TreeBuilder
{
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

    public static List<MenuDto> BuildMenuTree(IEnumerable<SysMenu> menus)
    {
        var dtos = menus.Select(ToMenuDto).ToList();
        return BuildTree(dtos, x => x.Id, x => x.ParentId, x => x.Children, x => x.Sort);
    }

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

    public static List<OrgDto> BuildOrgTree(IEnumerable<SysOrg> orgs)
    {
        var dtos = orgs.Select(ToOrgDto).ToList();
        return BuildTree(dtos, x => x.Id, x => x.ParentId, x => x.Children, x => x.Sort);
    }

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
