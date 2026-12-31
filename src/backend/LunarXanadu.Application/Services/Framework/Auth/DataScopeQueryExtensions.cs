// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/Auth/DataScopeQueryExtensions.cs
// 主要职责：提供业务单据可使用的新行级数据权限过滤扩展与单条访问校验方法，
//           统一复用 DataScopeService 计算出的角色数据范围（全部/本机构及下级/本机构/仅本人/自定义机构）。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Framework.Auth;

/// <summary>
/// 通用数据权限扩展：对继承 BusinessEntityBase 的业务实体，按当前用户角色数据范围构造 SqlSugar 查询条件，
/// 并提供实体级访问判断。所有业务单据列表/导出查询应调用 ApplyDataScope，详情/修改/删除应调用 CanAccess。
/// </summary>
public static class DataScopeQueryExtensions
{
    /// <summary>
    /// 按数据范围过滤业务实体查询：AllData 不过滤；IncludeSelf 允许 CreatorId 为当前用户；
    /// OrgIds 允许 CreatorOrgId 位于可见机构集合；没有任何可见范围时返回恒假条件避免泄露数据。
    /// </summary>
    /// <typeparam name="T">继承 BusinessEntityBase 的业务实体类型。</typeparam>
    /// <param name="query">原始 SqlSugar 查询。</param>
    /// <param name="scope">当前用户数据权限计算结果。</param>
    /// <param name="currentUserId">当前登录用户主键。</param>
    /// <returns>附加数据权限过滤条件后的查询。</returns>
    public static ISugarQueryable<T> ApplyDataScope<T>(
        this ISugarQueryable<T> query,
        DataScopeResult scope,
        long currentUserId) where T : BusinessEntityBase, new()
    {
        if (scope.AllData)
        {
            return query;
        }

        var orgIds = scope.OrgIds.ToList();
        if (scope.IncludeSelf && orgIds.Count > 0)
        {
            return query.Where(x => x.CreatorId == currentUserId || orgIds.Contains(x.CreatorOrgId));
        }

        if (scope.IncludeSelf)
        {
            return query.Where(x => x.CreatorId == currentUserId);
        }

        if (orgIds.Count > 0)
        {
            return query.Where(x => orgIds.Contains(x.CreatorOrgId));
        }

        // 没有任何可见范围时使用恒假条件，确保只返回空结果而不是全量数据。
        return query.Where(x => x.Id < 0);
    }

    /// <summary>
    /// 判断已加载的业务实体是否位于当前用户数据范围内：超级管理员/AllData 直接通过；
    /// 否则匹配创建人本人（IncludeSelf）或创建人机构快照（OrgIds）。
    /// </summary>
    /// <param name="scope">当前用户数据权限计算结果。</param>
    /// <param name="entity">已加载的业务实体。</param>
    /// <param name="currentUserId">当前登录用户主键。</param>
    /// <returns>有权限访问返回 true，否则 false。</returns>
    public static bool CanAccess(this DataScopeResult scope, IDataScopedEntity entity, long currentUserId)
    {
        if (scope.AllData)
        {
            return true;
        }

        if (scope.IncludeSelf && entity.CreatorId == currentUserId)
        {
            return true;
        }

        return scope.OrgIds.Contains(entity.CreatorOrgId);
    }
}
