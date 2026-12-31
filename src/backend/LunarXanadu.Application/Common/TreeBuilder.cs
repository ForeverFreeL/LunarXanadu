// 树形结构构建工具：把菜单/机构等扁平实体转换为带 Children 的树形 DTO，供菜单管理、机构选择器和权限树使用。
using System.Text.Json;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Common;

/// <summary>
/// 菜单与机构树构建器：负责把数据库查询出的扁平列表按 ParentId 组装为多层级树，
/// 并在每一层按 Sort 升序、Id 升序稳定排序，保证前端树组件展示顺序一致。
/// </summary>
public static class TreeBuilder
{
    /// <summary>
    /// 将菜单实体转换为菜单 DTO，保留前端动态路由与权限控制所需的路径、组件、权限码、可见性、缓存和排序字段。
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
        SoftDelete = m.SoftDelete,
        Status = m.Status,
        Remark = m.Remark,
        DataSourceType = m.DataSourceType,
        DataSourceName = m.DataSourceName,
        CodeTable = m.CodeTable,
        CodeField = m.CodeField,
        CodeFields = ParseCodeFields(m.CodeFieldsJson),
        CodeRule = m.CodeRule,
        FormDefId = m.FormDefId,
        CreateTime = m.CreateTime
    };

    /// <summary>
    /// 解析 sys_menu.code_fields 中保存的 JSON 字符串数组，用于菜单编辑弹窗回显编码规则已选字段；
    /// 空值、非法 JSON 或非字符串数组均安全降级为空集合，避免历史脏数据导致菜单树接口报错。
    /// </summary>
    private static List<string> ParseCodeFields(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<string>>(json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>
    /// 将扁平菜单列表构建为菜单树：ParentId 为 0 或父节点不存在的菜单作为根节点，
    /// 用于菜单管理页和角色授权树展示完整层级。
    /// </summary>
    public static List<MenuDto> BuildMenuTree(IEnumerable<SysMenu> menus)
    {
        var dtos = menus.Select(ToMenuDto).ToList();
        return BuildTree(dtos, x => x.Id, x => x.ParentId, x => x.Children, x => x.Sort);
    }

    /// <summary>
    /// 将机构实体转换为机构 DTO，携带负责人、联系电话、邮箱、状态和创建时间等组织信息。
    /// </summary>
    public static OrgDto ToOrgDto(SysOrg o) => new()
    {
        Id = o.Id,
        ParentId = o.ParentId,
        TenantId = o.TenantId,
        RowKey = $"{o.TenantId}:{o.Id}",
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
    /// 将扁平机构列表构建为机构树，用于机构管理页、用户归属机构选择和数据权限范围授权。
    /// </summary>
    public static List<OrgDto> BuildOrgTree(IEnumerable<SysOrg> orgs)
    {
        var dtos = orgs.Select(ToOrgDto).ToList();
        return BuildTree(dtos, x => x.Id, x => x.ParentId, x => x.Children, x => x.Sort);
    }

    /// <summary>
    /// 通用树构建算法：先按主键建立索引，再把子节点挂到父节点的 Children 集合，
    /// 父节点缺失（ParentId 非 0 但记录不在列表中）时降级为根节点，随后递归排序。
    /// </summary>
    private static List<T> BuildTree<T>(
        List<T> nodes,
        Func<T, long> getId,
        Func<T, long> getParentId,
        Func<T, List<T>> getChildren,
        Func<T, int> getSort)
    {
        // 使用字典做一次 O(n) 父节点定位，避免多层循环查找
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
    /// 递归对同一层级的节点按 Sort 升序排序，Sort 相同时再按主键 Id 升序，保证树形展示顺序稳定可预测。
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
