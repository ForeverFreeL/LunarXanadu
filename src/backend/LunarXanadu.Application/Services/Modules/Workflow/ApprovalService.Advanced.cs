// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Modules/Workflow/ApprovalService.Advanced.cs（审批超时、委托代理与字段权限）
// 主要职责：实现审批节点超时提醒/自动通过/自动驳回扫描、审批委托代理维护与任务分配代理、
//           以及审批详情按当前节点字段级权限对申请变量执行隐藏/只读控制。
// ------------------------------------------------------------
using System.Text.Json;
using Microsoft.Extensions.Logging;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;
using SqlSugar;

namespace LunarXanadu.Application.Services.Modules.Workflow;

public partial class ApprovalService
{
    /// <summary>
    /// 将审批任务分配按生效中的委托代理调整：若原审批人在当前时间存在启用且处于有效期内的委托，
    /// 且代理人仍为有效启用用户，则将任务受理人改为代理人并记录委托来源；否则保持原审批人不变。
    /// </summary>
    /// <param name="task">刚构建的待处理任务。</param>
    /// <param name="approverId">原审批人用户主键。</param>
    /// <param name="approverName">原审批人显示姓名。</param>
    /// <param name="now">任务创建时间。</param>
    private async Task ApplyTaskAssignmentAsync(SysApprovalTask task, long approverId, string approverName, DateTime now)
    {
        var delegation = await _db.Queryable<SysApprovalDelegation>()
            .Where(x => !x.IsDeleted && x.Status == 1 && x.DelegatorId == approverId
                && x.StartTime <= now && x.EndTime >= now)
            .OrderBy(x => x.Id, OrderByType.Desc)
            .FirstAsync();
        if (delegation is null || delegation.DelegateeId == approverId) return;
        var delegatee = await _db.Queryable<SysUser>()
            .ClearFilter()
            .Where(x => x.Id == delegation.DelegateeId && !x.IsDeleted && x.Status == 1
                && (x.TenantId == TenantContext.CurrentTenantId || x.IsSuperAdmin))
            .Select(x => new { x.Id, x.Account, x.Name })
            .FirstAsync();
        if (delegatee is null)
        {
            _logger.LogWarning("审批委托代理人不存在或已禁用，保持原审批人 DelegationId={DelegationId} ApproverId={ApproverId}", delegation.Id, approverId);
            return;
        }

        task.DelegateFromId = approverId;
        task.DelegateFromName = approverName;
        task.AssigneeId = delegatee.Id;
        task.AssigneeName = string.IsNullOrWhiteSpace(delegatee.Name) ? delegatee.Account : delegatee.Name;
    }

    /// <summary>
    /// 按节点超时配置填充任务截止时间与超时动作：仅当动作不是 none 且小时数有效时写入截止时间，
    /// 否则保持空值不参与超时扫描。
    /// </summary>
    /// <param name="task">待插入的审批任务。</param>
    /// <param name="timeoutHours">节点超时小时数。</param>
    /// <param name="timeoutAction">节点超时处理动作。</param>
    /// <param name="now">任务创建时间。</param>
    private static void ApplyTaskTimeout(SysApprovalTask task, double? timeoutHours, string? timeoutAction, DateTime now)
    {
        var action = string.IsNullOrWhiteSpace(timeoutAction) ? "none" : timeoutAction.Trim().ToLowerInvariant();
        if (action == "none" || timeoutHours is null || timeoutHours <= 0) return;
        task.Deadline = now.AddHours(timeoutHours.Value);
        task.TimeoutAction = action;
    }

    /// <summary>
    /// 扫描超时审批任务：仅处理审批中实例的待办任务；提醒动作写入 timeout_remind 记录并发送一次站内提醒；
    /// 自动通过/自动驳回动作复用统一任务处理链路以系统操作人完成流转，单个任务失败记录告警不阻断其他任务。
    /// </summary>
    /// <returns>本次处理（提醒或自动处理）的任务数量。</returns>
    public async Task<int> ScanTimeoutTasksAsync()
    {
        var now = DateTime.Now;
        var tasks = await _db.Queryable<SysApprovalTask>()
            .Where(x => !x.IsDeleted && x.Status == 0 && x.Deadline != null && x.Deadline <= now
                && x.TimeoutAction != null && x.TimeoutAction != "")
            .OrderBy(x => x.Deadline)
            .Take(200)
            .ToListAsync();
        var processed = 0;
        foreach (var task in tasks)
        {
            try
            {
                var instance = await _db.Queryable<SysApprovalInstance>()
                    .Where(x => x.Id == task.InstanceId && !x.IsDeleted)
                    .FirstAsync();
                // 仅处理仍在审批中（未暂停、未结束）的实例，避免对终态或暂停实例产生额外操作。
                if (instance is null || instance.Status != 0) continue;
                var action = (task.TimeoutAction ?? string.Empty).Trim().ToLowerInvariant();
                if (action == "remind")
                {
                    if (task.TimeoutRemindedAt.HasValue) continue;
                    task.TimeoutRemindedAt = now;
                    task.UpdateBy = "system";
                    task.UpdateTime = now;
                    await _db.Updateable(task).ExecuteCommandAsync();
                    await _db.Insertable(new SysApprovalRecord
                    {
                        InstanceId = instance.Id,
                        NodeIndex = task.NodeIndex,
                        NodeId = task.NodeId,
                        NodeName = task.NodeName,
                        OperatorId = 0,
                        OperatorName = "系统",
                        Action = "timeout_remind",
                        Comment = "审批任务已超时，系统自动提醒处理",
                        ActionTime = now,
                        CreateBy = "system",
                        CreateTime = now
                    }).ExecuteCommandAsync();
                    await NotifyUserAsync(
                        task.AssigneeId,
                        $"[审批超时提醒] {instance.Title}",
                        $"流程：{instance.FlowName}，节点：{task.NodeName}，请及时处理",
                        instance.Id,
                        "system",
                        now,
                        "approval-todo",
                        instance.BizType,
                        instance.BizId);
                    processed++;
                }
                else if (action is "auto_approve" or "auto_reject")
                {
                    var approved = action == "auto_approve";
                    await HandleTimeoutAsync(task.Id, approved, approved ? "审批超时自动通过" : "审批超时自动驳回");
                    processed++;
                }
            }
            catch (Exception ex)
            {
                // 单个超时任务处理失败不影响其余任务，记录告警供运维排查。
                _logger.LogWarning(ex, "处理审批超时任务失败 TaskId={TaskId} InstanceId={InstanceId}", task.Id, task.InstanceId);
            }
        }

        return processed;
    }

    /// <summary>
    /// 查询当前用户相关的审批委托列表：包含本人设置的委托与委托给本人的记录，按主键倒序返回，
    /// 并计算每条记录当前是否处于启用且有效时间段内。
    /// </summary>
    /// <param name="userId">当前用户主键。</param>
    /// <returns>委托代理 DTO 列表。</returns>
    public async Task<List<ApprovalDelegationDto>> GetMyDelegationsAsync(long userId)
    {
        var list = await _db.Queryable<SysApprovalDelegation>()
            .Where(x => !x.IsDeleted && (x.DelegatorId == userId || x.DelegateeId == userId))
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToListAsync();
        var now = DateTime.Now;
        return list.Select(x => ToDelegationDto(x, now)).ToList();
    }

    /// <summary>
    /// 新增审批委托代理：校验代理人有效、不能委托给自己、结束时间晚于开始时间且晚于当前时间，
    /// 启用状态委托的时间段不得与本人已有启用委托重叠；保存委托人与代理人姓名快照后返回主键。
    /// </summary>
    /// <param name="request">委托配置。</param>
    /// <param name="userId">委托人（当前用户）主键。</param>
    /// <param name="account">操作账号。</param>
    /// <param name="userName">当前用户显示姓名。</param>
    /// <returns>新建委托主键。</returns>
    public async Task<long> CreateDelegationAsync(SaveApprovalDelegationRequest request, long userId, string account, string userName)
    {
        var delegatee = await ValidateDelegationAsync(request, userId, excludeId: null);
        var self = await FindValidUserAsync(userId);
        var now = DateTime.Now;
        var entity = new SysApprovalDelegation
        {
            DelegatorId = userId,
            DelegatorName = string.IsNullOrWhiteSpace(self.Name) ? (string.IsNullOrWhiteSpace(userName) ? account : userName) : self.Name,
            DelegateeId = delegatee.Id,
            DelegateeName = string.IsNullOrWhiteSpace(delegatee.Name) ? delegatee.Account : delegatee.Name,
            StartTime = request.StartTime,
            EndTime = request.EndTime,
            Reason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim(),
            Status = request.Status,
            CreateBy = account,
            CreateTime = now
        };
        return await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
    }

    /// <summary>
    /// 编辑审批委托代理：仅委托人本人可编辑，校验代理人、时间段与重叠规则后更新委托信息与状态。
    /// </summary>
    /// <param name="id">委托主键。</param>
    /// <param name="request">委托配置。</param>
    /// <param name="userId">当前用户主键。</param>
    /// <param name="account">操作账号。</param>
    public async Task UpdateDelegationAsync(long id, SaveApprovalDelegationRequest request, long userId, string account)
    {
        var entity = await FindOwnDelegationAsync(id, userId);
        var delegatee = await ValidateDelegationAsync(request, userId, excludeId: id);
        entity.DelegateeId = delegatee.Id;
        entity.DelegateeName = string.IsNullOrWhiteSpace(delegatee.Name) ? delegatee.Account : delegatee.Name;
        entity.StartTime = request.StartTime;
        entity.EndTime = request.EndTime;
        entity.Reason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim();
        entity.Status = request.Status;
        entity.UpdateBy = account;
        entity.UpdateTime = DateTime.Now;
        await _db.Updateable(entity).ExecuteCommandAsync();
    }

    /// <summary>
    /// 删除审批委托代理：仅委托人本人可删除，按当前删除模式执行逻辑删除或物理删除。
    /// </summary>
    /// <param name="id">委托主键。</param>
    /// <param name="userId">当前用户主键。</param>
    /// <param name="account">操作账号。</param>
    public async Task DeleteDelegationAsync(long id, long userId, string account)
    {
        var entity = await FindOwnDelegationAsync(id, userId);
        if (!DeleteModeContext.UseSoftDelete)
        {
            await _db.Deleteable<SysApprovalDelegation>().Where(x => x.Id == id).ExecuteCommandAsync();
            return;
        }

        entity.IsDeleted = true;
        entity.UpdateBy = account;
        entity.UpdateTime = DateTime.Now;
        await _db.Updateable(entity).ExecuteCommandAsync();
    }

    /// <summary>
    /// 校验委托配置：代理人有效且非本人、时间范围合法且结束时间晚于当前时间，
    /// 启用委托不得与同一委托人其他启用委托时间段重叠。
    /// </summary>
    /// <param name="request">委托请求。</param>
    /// <param name="userId">委托人主键。</param>
    /// <param name="excludeId">编辑时排除的委托主键。</param>
    /// <returns>校验通过的代理人用户。</returns>
    private async Task<SysUser> ValidateDelegationAsync(SaveApprovalDelegationRequest request, long userId, long? excludeId)
    {
        if (request.DelegateeId == userId) throw new BusinessException("不能将审批委托给自己");
        if (request.StartTime >= request.EndTime) throw new BusinessException("委托结束时间必须晚于开始时间");
        if (request.EndTime <= DateTime.Now) throw new BusinessException("委托结束时间必须晚于当前时间");
        var delegatee = await FindValidUserAsync(request.DelegateeId);
        if (request.Status == 1)
        {
            var overlap = await _db.Queryable<SysApprovalDelegation>()
                .Where(x => !x.IsDeleted && x.Status == 1 && x.DelegatorId == userId
                    && x.StartTime < request.EndTime && x.EndTime > request.StartTime)
                .WhereIF(excludeId.HasValue, x => x.Id != excludeId!.Value)
                .AnyAsync();
            if (overlap) throw new BusinessException("该时间段已存在启用的委托代理");
        }

        return delegatee;
    }

    /// <summary>
    /// 查找当前用户本人设置的委托记录：不存在返回 404，非本人创建返回 403。
    /// </summary>
    /// <param name="id">委托主键。</param>
    /// <param name="userId">当前用户主键。</param>
    /// <returns>委托实体。</returns>
    private async Task<SysApprovalDelegation> FindOwnDelegationAsync(long id, long userId)
    {
        var entity = await _db.Queryable<SysApprovalDelegation>()
            .Where(x => x.Id == id && !x.IsDeleted)
            .FirstAsync() ?? throw new BusinessException("委托记录不存在", 404);
        if (entity.DelegatorId != userId) throw new BusinessException("只能操作自己的委托代理", 403);
        return entity;
    }

    /// <summary>
    /// 将委托实体映射为 DTO，并按传入时间计算当前是否处于启用且有效期内的生效状态。
    /// </summary>
    /// <param name="x">委托实体。</param>
    /// <param name="now">当前时间。</param>
    /// <returns>委托 DTO。</returns>
    private static ApprovalDelegationDto ToDelegationDto(SysApprovalDelegation x, DateTime now) => new()
    {
        Id = x.Id,
        DelegatorId = x.DelegatorId,
        DelegatorName = x.DelegatorName,
        DelegateeId = x.DelegateeId,
        DelegateeName = x.DelegateeName,
        StartTime = x.StartTime,
        EndTime = x.EndTime,
        Reason = x.Reason,
        Status = x.Status,
        IsEffective = x.Status == 1 && x.StartTime <= now && x.EndTime >= now,
        CreateTime = x.CreateTime
    };

    /// <summary>
    /// 解析当前查看人在指定审批实例上的字段级权限并返回脱敏后的申请变量 JSON：
    /// 申请人、超级管理员或无任务参与记录的用户不限制；审批参与人取当前待办优先、否则最近一条任务所属节点配置，
    /// 将 hidden 字段从变量 JSON 中移除，return readonly/hidden 权限列表供前端提示。
    /// </summary>
    /// <param name="instance">审批实例。</param>
    /// <param name="viewerId">查看人用户主键。</param>
    /// <param name="isSuperAdmin">是否超级管理员。</param>
    /// <param name="tasks">实例下全部未删除任务。</param>
    /// <returns>脱敏后的变量 JSON 与字段权限列表。</returns>
    private async Task<(string? VariablesJson, List<ApprovalFieldPermissionDto> Permissions)> ResolveViewerFieldPermissionsAsync(
        SysApprovalInstance instance,
        long viewerId,
        bool isSuperAdmin,
        List<SysApprovalTask> tasks)
    {
        if (isSuperAdmin || instance.ApplicantId == viewerId) return (instance.VariablesJson, []);
        var task = tasks.Where(x => x.AssigneeId == viewerId)
            .OrderBy(x => x.Status == 0 ? 0 : 1)
            .ThenByDescending(x => x.Id)
            .FirstOrDefault();
        if (task is null) return (instance.VariablesJson, []);
        var permissions = await ResolveNodeFieldPermissionsAsync(instance, task);
        if (permissions.Count == 0) return (instance.VariablesJson, []);
        var hiddenFields = permissions.Where(x => x.Access == "hidden").Select(x => x.Field).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (hiddenFields.Count == 0 || string.IsNullOrWhiteSpace(instance.VariablesJson)) return (instance.VariablesJson, permissions);
        var variables = ParseVariables(instance.VariablesJson);
        foreach (var hidden in hiddenFields) variables.Remove(hidden);
        var maskedJson = variables.Count == 0 ? "{}" : JsonSerializer.Serialize(variables, JsonOptions);
        return (maskedJson, permissions);
    }

    /// <summary>
    /// 读取任务所属流程节点配置的字段级权限列表：按实例固定版本快照解析流程定义，
    /// 图流程按任务 NodeId 定位节点，历史线性流程按 NodeIndex 定位节点，配置格式异常时返回空列表。
    /// </summary>
    /// <param name="instance">审批实例。</param>
    /// <param name="task">当前查看人对应任务。</param>
    /// <returns>字段权限 DTO 列表。</returns>
    private async Task<List<ApprovalFieldPermissionDto>> ResolveNodeFieldPermissionsAsync(SysApprovalInstance instance, SysApprovalTask task)
    {
        try
        {
            var flow = await FindFlowForInstanceAsync(instance);
            if (HasGraph(flow.GraphJson))
            {
                var graph = JsonSerializer.Deserialize<ApprovalGraphModel>(flow.GraphJson!, JsonOptions);
                var node = graph?.Nodes.FirstOrDefault(x => string.Equals(x.Id, task.NodeId, StringComparison.OrdinalIgnoreCase));
                return (node?.Props.FieldPermissions ?? [])
                    .Select(x => new ApprovalFieldPermissionDto { Field = x.Field, Access = x.Access })
                    .ToList();
            }

            if (string.IsNullOrWhiteSpace(flow.NodesJson)) return [];
            var nodes = JsonSerializer.Deserialize<List<ApprovalNode>>(flow.NodesJson, JsonOptions) ?? [];
            if (task.NodeIndex < 0 || task.NodeIndex >= nodes.Count) return [];
            return (nodes[task.NodeIndex].FieldPermissions ?? [])
                .Select(x => new ApprovalFieldPermissionDto { Field = x.Field, Access = x.Access })
                .ToList();
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "解析审批节点字段权限失败 InstanceId={InstanceId} TaskId={TaskId}", instance.Id, task.Id);
            return [];
        }
    }
}
