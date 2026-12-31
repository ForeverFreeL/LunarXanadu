// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/SystemManagement/ApprovalInstanceBizObjectResolver.cs
// 主要职责：实现审批实例（approval_instance）的业务对象解析器：加载未删除审批实例，
//           按申请人本人、审批任务处理人或超级管理员三种参与关系校验访问权限，
//           并返回审批标题、审批状态与创建人快照摘要供关联聚合展示。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Framework.SystemManagement;

/// <summary>
/// 审批实例业务对象解析器：负责 approval_instance 类型来源对象的加载与参与关系访问控制。
/// 审批实例的可见性沿用审批详情口径：超级管理员、申请人本人或在该实例上存在任意未删除任务的处理人可访问；
/// 其余用户访问时抛出 403 业务异常。
/// </summary>
public class ApprovalInstanceBizObjectResolver : IBizObjectResolver
{
    /// <summary>SqlSugar 数据库客户端：读取审批实例与审批任务参与记录。</summary>
    private readonly ISqlSugarClient _db;
    /// <summary>当前登录用户上下文：超级管理员直接放行，不查询任务参与关系。</summary>
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 注入数据库客户端与当前登录用户上下文，用于加载审批实例并校验申请人/审批人参与关系。
    /// </summary>
    public ApprovalInstanceBizObjectResolver(ISqlSugarClient db, ICurrentUser currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    /// <summary>该解析器负责的业务对象类型标识：审批实例。</summary>
    public string BizType => BizAssociationService.ApprovalInstanceBizType;

    /// <summary>
    /// 加载指定审批实例并校验当前用户参与权限：实例不存在或已删除返回 null；
    /// 非超级管理员且既非申请人又无审批任务记录时抛出 403 业务异常；
    /// 通过后返回标题、审批状态与创建人快照摘要。
    /// </summary>
    /// <param name="bizId">审批实例主键。</param>
    /// <param name="userId">当前登录用户主键。</param>
    /// <returns>可访问时返回审批实例摘要，不存在时返回 null。</returns>
    public async Task<BizAssociationDto?> ResolveAccessibleAsync(long bizId, long userId)
    {
        var entity = await _db.Queryable<SysApprovalInstance>()
            .Where(x => x.Id == bizId && !x.IsDeleted)
            .FirstAsync();
        if (entity is null)
        {
            return null;
        }

        if (!_currentUser.IsSuperAdmin && entity.ApplicantId != userId)
        {
            var hasTask = await _db.Queryable<SysApprovalTask>()
                .AnyAsync(x => x.InstanceId == bizId && x.AssigneeId == userId && !x.IsDeleted);
            if (!hasTask)
            {
                throw new BusinessException("无权访问该审批实例", 403);
            }
        }

        return new BizAssociationDto
        {
            BizType = BizType,
            BizId = bizId,
            Title = entity.Title,
            Status = entity.Status,
            StatusText = BizAssociationService.ApprovalStatusText(entity.Status),
            CreateBy = entity.CreateBy,
            CreatorId = entity.CreatorId,
            CreatorOrgId = entity.CreatorOrgId,
            CreateTime = entity.CreateTime
        };
    }
}
