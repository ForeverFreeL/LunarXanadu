// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/SystemManagement/ApprovalParticipationService.cs
// 主要职责：判断指定用户是否为某业务对象关联审批实例的申请人或审批任务处理人；
//           供表单数据、支付订单等业务对象解析器在数据范围不覆盖时，为审批参与人放行来源单据读取权限，
//           避免非创建机构的审批人无法查看待审业务单据内容。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Framework.SystemManagement;

/// <summary>
/// 审批参与关系查询服务：按业务对象类型与主键查找其关联的未删除审批实例，
/// 判断目标用户是否为任一实例的申请人，或在任一实例上存在未删除审批任务（含历史已处理任务）。
/// 本服务只做参与关系事实判断，不修改数据，也不取代各业务对象解析器自身的数据范围规则。
/// </summary>
public class ApprovalParticipationService
{
    /// <summary>SqlSugar 数据库客户端：查询业务对象关联的审批实例与审批任务记录。</summary>
    private readonly ISqlSugarClient _db;

    /// <summary>注入数据库客户端，用于读取审批实例与审批任务参与记录。</summary>
    public ApprovalParticipationService(ISqlSugarClient db)
    {
        _db = db;
    }

    /// <summary>
    /// 判断指定用户是否参与某业务对象的审批：先查询该业务对象关联的全部未删除审批实例，
    /// 用户为任一实例申请人直接返回 true；否则检查其是否在任一实例上存在未删除任务记录。
    /// 业务对象未关联任何审批时返回 false，查询结果不区分任务状态，保证审批完成后原审批人仍可追溯来源单据。
    /// </summary>
    /// <param name="bizType">业务对象类型标识（小写，如 form_data）。</param>
    /// <param name="bizId">业务对象主键。</param>
    /// <param name="userId">待判断用户主键。</param>
    /// <returns>存在审批申请人或任务处理人参与关系时返回 true，否则返回 false。</returns>
    public async Task<bool> HasParticipationAsync(string bizType, long bizId, long userId)
    {
        var instances = await _db.Queryable<SysApprovalInstance>()
            .Where(x => !x.IsDeleted && x.BizType == bizType && x.BizId == bizId)
            .Select(x => new { x.Id, x.ApplicantId })
            .ToListAsync();
        if (instances.Count == 0)
        {
            return false;
        }

        if (instances.Any(x => x.ApplicantId == userId))
        {
            return true;
        }

        var instanceIds = instances.Select(x => x.Id).ToList();
        return await _db.Queryable<SysApprovalTask>()
            .AnyAsync(x => !x.IsDeleted && instanceIds.Contains(x.InstanceId) && x.AssigneeId == userId);
    }
}
