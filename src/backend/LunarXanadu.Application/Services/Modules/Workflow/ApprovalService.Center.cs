// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Modules/Workflow/ApprovalService.Center.cs（审批发起中心与任务分页）
// 主要职责：实现发起流程中心聚合查询、抄送记录落库与“抄送我的”分页、已办任务分页、审批统计卡片，
//           以及流程/实例/任务列表的分类名称、发起部门、当前步骤与优先级等扩展展示字段填充。
// ------------------------------------------------------------
using Microsoft.Extensions.Logging;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;
using SqlSugar;

namespace LunarXanadu.Application.Services.Modules.Workflow;

public partial class ApprovalService
{
    /// <summary>
    /// 发起流程中心查询：基于当前用户可见的已发布启用流程，按关键字、分类与表单类型过滤，
    /// 返回流程总数、已发布数、按表单类型统计与流程卡片列表（含分类名称与绑定表单名称）。
    /// </summary>
    /// <param name="query">查询条件。</param>
    /// <returns>发起流程中心聚合数据。</returns>
    public async Task<ApprovalStartCenterDto> GetStartCenterAsync(ApprovalStartCenterQuery query)
    {
        var flows = await GetEnabledFlowsAsync();
        var keyword = query.Keyword?.Trim();
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            flows = flows.Where(x => x.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                || x.Code.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                || (x.Description?.Contains(keyword, StringComparison.OrdinalIgnoreCase) ?? false)).ToList();
        }

        if (query.CategoryId.HasValue)
            flows = flows.Where(x => x.CategoryId == query.CategoryId.Value).ToList();
        var formType = query.FormType?.Trim().ToLowerInvariant();
        if (!string.IsNullOrWhiteSpace(formType))
            flows = flows.Where(x => string.Equals(x.FormType, formType, StringComparison.OrdinalIgnoreCase)).ToList();
        var stats = new[] { "blank", "custom", "business" }
            .Select(type => new ApprovalFormTypeStatDto
            {
                FormType = type,
                Count = flows.Count(x => string.Equals(x.FormType, type, StringComparison.OrdinalIgnoreCase))
            })
            .ToList();
        return new ApprovalStartCenterDto
        {
            Total = flows.Count,
            PublishedCount = flows.Count,
            FormTypeStats = stats,
            Flows = flows
        };
    }

    /// <summary>
    /// 批量补充流程 DTO 的分类名称与绑定表单名称：按分类主键与表单主键一次性查询映射后回填，
    /// 避免前端列表逐条请求基础资料。
    /// </summary>
    /// <param name="dtos">流程 DTO 列表。</param>
    private async Task EnrichFlowDtosAsync(List<ApprovalFlowDto> dtos)
    {
        if (dtos.Count == 0) return;
        var categoryIds = dtos.Where(x => x.CategoryId.HasValue).Select(x => x.CategoryId!.Value).Distinct().ToList();
        var formIds = dtos.Where(x => x.FormId.HasValue).Select(x => x.FormId!.Value).Distinct().ToList();
        var categories = categoryIds.Count == 0
            ? new Dictionary<long, string>()
            : (await _db.Queryable<SysApprovalCategory>().Where(x => categoryIds.Contains(x.Id) && !x.IsDeleted).ToListAsync())
                .ToDictionary(x => x.Id, x => x.Name);
        var forms = formIds.Count == 0
            ? new Dictionary<long, string>()
            : (await _db.Queryable<SysFormDef>().Where(x => formIds.Contains(x.Id) && !x.IsDeleted).ToListAsync())
                .ToDictionary(x => x.Id, x => x.Name);
        foreach (var dto in dtos)
        {
            if (dto.CategoryId.HasValue && categories.TryGetValue(dto.CategoryId.Value, out var categoryName)) dto.CategoryName = categoryName;
            if (dto.FormId.HasValue && forms.TryGetValue(dto.FormId.Value, out var formName)) dto.FormName = formName;
        }
    }

    /// <summary>
    /// 批量补充审批实例扩展展示字段：流程分类名称、申请人所属机构（发起部门）与当前待办步骤名称。
    /// 按流程、用户、机构与待办任务一次性批量查询后在内存关联，减少逐条查询开销。
    /// </summary>
    /// <param name="dtos">审批实例 DTO 列表。</param>
    private async Task FillInstanceExtrasAsync(List<ApprovalInstanceDto> dtos)
    {
        if (dtos.Count == 0) return;
        var flowIds = dtos.Select(x => x.FlowId).Distinct().ToList();
        var flows = await _db.Queryable<SysApprovalFlow>().Where(x => flowIds.Contains(x.Id)).ToListAsync();
        var flowMap = flows.ToDictionary(x => x.Id);
        var categoryIds = flows.Where(x => x.CategoryId.HasValue).Select(x => x.CategoryId!.Value).Distinct().ToList();
        var categories = categoryIds.Count == 0
            ? new Dictionary<long, string>()
            : (await _db.Queryable<SysApprovalCategory>().Where(x => categoryIds.Contains(x.Id) && !x.IsDeleted).ToListAsync())
                .ToDictionary(x => x.Id, x => x.Name);
        var applicantIds = dtos.Select(x => x.ApplicantId).Distinct().ToList();
        var users = await _db.Queryable<SysUser>().ClearFilter()
            .Where(x => applicantIds.Contains(x.Id))
            .Select(x => new { x.Id, x.OrgId })
            .ToListAsync();
        var userMap = users.ToDictionary(x => x.Id, x => x.OrgId);
        var orgIds = users.Where(x => x.OrgId.HasValue).Select(x => x.OrgId!.Value).Distinct().ToList();
        var orgs = orgIds.Count == 0
            ? new Dictionary<long, string>()
            : (await _db.Queryable<SysOrg>().Where(x => orgIds.Contains(x.Id)).ToListAsync())
                .ToDictionary(x => x.Id, x => x.Name);
        var instanceIds = dtos.Select(x => x.Id).Distinct().ToList();
        var pendingTasks = await _db.Queryable<SysApprovalTask>()
            .Where(x => instanceIds.Contains(x.InstanceId) && x.Status == 0 && !x.IsDeleted)
            .Select(x => new { x.InstanceId, x.NodeName })
            .ToListAsync();
        var stepMap = pendingTasks.GroupBy(x => x.InstanceId)
            .ToDictionary(g => g.Key, g => string.Join("、", g.Select(x => x.NodeName).Distinct()));
        foreach (var dto in dtos)
        {
            if (flowMap.TryGetValue(dto.FlowId, out var flow) && flow.CategoryId.HasValue
                && categories.TryGetValue(flow.CategoryId.Value, out var categoryName))
            {
                dto.CategoryName = categoryName;
            }

            if (userMap.TryGetValue(dto.ApplicantId, out var orgId) && orgId.HasValue
                && orgs.TryGetValue(orgId.Value, out var orgName))
            {
                dto.ApplicantOrgName = orgName;
            }

            if (stepMap.TryGetValue(dto.Id, out var step)) dto.CurrentStep = step;
        }
    }

    /// <summary>
    /// 批量补充任务 DTO 扩展展示字段：通过所属实例映射补充流程分类名称与申请人所属机构（发起部门）。
    /// </summary>
    /// <param name="dtos">任务 DTO 列表。</param>
    /// <param name="instanceMap">实例主键到实例实体的映射。</param>
    private async Task FillTaskExtrasAsync(List<ApprovalTaskDto> dtos, Dictionary<long, SysApprovalInstance> instanceMap)
    {
        if (dtos.Count == 0 || instanceMap.Count == 0) return;
        var flowIds = instanceMap.Values.Select(x => x.FlowId).Distinct().ToList();
        var flows = await _db.Queryable<SysApprovalFlow>().Where(x => flowIds.Contains(x.Id)).ToListAsync();
        var flowMap = flows.ToDictionary(x => x.Id);
        var categoryIds = flows.Where(x => x.CategoryId.HasValue).Select(x => x.CategoryId!.Value).Distinct().ToList();
        var categories = categoryIds.Count == 0
            ? new Dictionary<long, string>()
            : (await _db.Queryable<SysApprovalCategory>().Where(x => categoryIds.Contains(x.Id) && !x.IsDeleted).ToListAsync())
                .ToDictionary(x => x.Id, x => x.Name);
        var applicantIds = instanceMap.Values.Select(x => x.ApplicantId).Distinct().ToList();
        var users = await _db.Queryable<SysUser>().ClearFilter()
            .Where(x => applicantIds.Contains(x.Id))
            .Select(x => new { x.Id, x.OrgId })
            .ToListAsync();
        var userMap = users.ToDictionary(x => x.Id, x => x.OrgId);
        var orgIds = users.Where(x => x.OrgId.HasValue).Select(x => x.OrgId!.Value).Distinct().ToList();
        var orgs = orgIds.Count == 0
            ? new Dictionary<long, string>()
            : (await _db.Queryable<SysOrg>().Where(x => orgIds.Contains(x.Id)).ToListAsync())
                .ToDictionary(x => x.Id, x => x.Name);
        foreach (var dto in dtos)
        {
            if (!instanceMap.TryGetValue(dto.InstanceId, out var instance)) continue;
            if (flowMap.TryGetValue(instance.FlowId, out var flow) && flow.CategoryId.HasValue
                && categories.TryGetValue(flow.CategoryId.Value, out var categoryName))
            {
                dto.CategoryName = categoryName;
            }

            if (userMap.TryGetValue(instance.ApplicantId, out var orgId) && orgId.HasValue
                && orgs.TryGetValue(orgId.Value, out var orgName))
            {
                dto.ApplicantOrgName = orgName;
            }

            dto.Priority = instance.Priority;
        }
    }

    /// <summary>
    /// 记录审批抄送：向抄送用户发送消息前写入 sys_approval_cc 以支撑“抄送我的”列表与详情访问权限；
    /// 同一实例同一节点同一抄送用户仅记录一次，写入失败仅记录告警不阻断消息通知与审批流转。
    /// </summary>
    /// <param name="instance">审批实例。</param>
    /// <param name="nodeIndex">抄送来源节点下标。</param>
    /// <param name="nodeName">抄送来源节点名称。</param>
    /// <param name="ccUserId">抄送用户主键。</param>
    /// <param name="account">操作账号。</param>
    /// <param name="now">抄送时间。</param>
    private async Task RecordCcAsync(SysApprovalInstance instance, int nodeIndex, string nodeName, long ccUserId, string account, DateTime now)
    {
        try
        {
            var exists = await _db.Queryable<SysApprovalCc>()
                .AnyAsync(x => !x.IsDeleted && x.InstanceId == instance.Id && x.CcUserId == ccUserId && x.NodeName == nodeName);
            if (exists) return;
            var user = await _db.Queryable<SysUser>().ClearFilter()
                .Where(x => x.Id == ccUserId)
                .Select(x => new { x.Name, x.Account })
                .FirstAsync();
            var userName = user is null ? string.Empty : (string.IsNullOrWhiteSpace(user.Name) ? user.Account : user.Name);
            await _db.Insertable(new SysApprovalCc
            {
                InstanceId = instance.Id,
                NodeIndex = nodeIndex,
                NodeName = nodeName,
                CcUserId = ccUserId,
                CcUserName = userName,
                CreateBy = account,
                CreateTime = now
            }).ExecuteCommandAsync();
        }
        catch (Exception ex)
        {
            // 抄送记录为辅助数据，写入失败只告警，不影响已提交的审批流转与消息发送。
            _logger.LogWarning(ex, "记录审批抄送失败 InstanceId={InstanceId} CcUserId={CcUserId}", instance.Id, ccUserId);
        }
    }

    /// <summary>
    /// 分页查询当前用户已办任务（分配给当前用户且状态为已通过或已驳回的任务），
    /// 支持按实例标题/流程名关键字与任务状态筛选，按处理时间与主键倒序返回并补充实例展示字段。
    /// </summary>
    /// <param name="userId">当前用户主键。</param>
    /// <param name="query">分页与筛选条件。</param>
    /// <returns>已办任务分页结果。</returns>
    public async Task<PageResult<ApprovalTaskDto>> GetMyDoneTasksAsync(long userId, ApprovalInstanceQuery query)
    {
        var keyword = query.Keyword?.Trim();
        List<long>? matchedInstanceIds = null;
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            matchedInstanceIds = await _db.Queryable<SysApprovalInstance>()
                .Where(x => !x.IsDeleted && (x.Title.Contains(keyword!) || x.FlowName.Contains(keyword!)))
                .Select(x => x.Id)
                .ToListAsync();
            if (matchedInstanceIds.Count == 0)
            {
                return new PageResult<ApprovalTaskDto>
                {
                    Items = [],
                    Total = 0,
                    PageIndex = query.NormalizedPageIndex,
                    PageSize = query.NormalizedPageSize
                };
            }
        }

        RefAsync<int> total = 0;
        var tasks = await _db.Queryable<SysApprovalTask>()
            .Where(x => !x.IsDeleted && x.AssigneeId == userId && (x.Status == 1 || x.Status == 2))
            .WhereIF(query.Status.HasValue, x => x.Status == query.Status!.Value)
            .WhereIF(matchedInstanceIds is not null, x => matchedInstanceIds!.Contains(x.InstanceId))
            .OrderBy(x => x.HandleTime, OrderByType.Desc)
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);
        return new PageResult<ApprovalTaskDto>
        {
            Items = await ToTaskDtosAsync(tasks),
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

    /// <summary>
    /// 分页查询当前用户收到的审批抄送记录，支持按所属实例标题/流程名称关键字筛选，
    /// 返回抄送节点、抄送时间与实例当前标题、流程、申请人、状态和优先级。
    /// </summary>
    /// <param name="userId">当前用户主键。</param>
    /// <param name="query">分页与筛选条件。</param>
    /// <returns>抄送记录分页结果。</returns>
    public async Task<PageResult<ApprovalCcDto>> GetMyCcAsync(long userId, ApprovalInstanceQuery query)
    {
        var keyword = query.Keyword?.Trim();
        List<long>? matchedInstanceIds = null;
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            matchedInstanceIds = await _db.Queryable<SysApprovalInstance>()
                .Where(x => !x.IsDeleted && (x.Title.Contains(keyword!) || x.FlowName.Contains(keyword!)))
                .Select(x => x.Id)
                .ToListAsync();
            if (matchedInstanceIds.Count == 0)
            {
                return new PageResult<ApprovalCcDto>
                {
                    Items = [],
                    Total = 0,
                    PageIndex = query.NormalizedPageIndex,
                    PageSize = query.NormalizedPageSize
                };
            }
        }

        RefAsync<int> total = 0;
        var rows = await _db.Queryable<SysApprovalCc>()
            .Where(x => !x.IsDeleted && x.CcUserId == userId)
            .WhereIF(matchedInstanceIds is not null, x => matchedInstanceIds!.Contains(x.InstanceId))
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);
        var instanceIds = rows.Select(x => x.InstanceId).Distinct().ToList();
        var instances = instanceIds.Count == 0
            ? new Dictionary<long, SysApprovalInstance>()
            : (await _db.Queryable<SysApprovalInstance>().Where(x => instanceIds.Contains(x.Id) && !x.IsDeleted).ToListAsync())
                .ToDictionary(x => x.Id);
        var items = rows.Where(x => instances.ContainsKey(x.InstanceId)).Select(row =>
        {
            var instance = instances[row.InstanceId];
            return new ApprovalCcDto
            {
                Id = row.Id,
                InstanceId = row.InstanceId,
                InstanceTitle = instance.Title,
                FlowName = instance.FlowName,
                NodeName = row.NodeName,
                ApplicantName = instance.ApplicantName,
                InstanceStatus = instance.Status,
                Priority = instance.Priority,
                CreateTime = row.CreateTime
            };
        }).ToList();
        return new PageResult<ApprovalCcDto>
        {
            Items = items,
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

    /// <summary>
    /// 查询当前用户审批中心统计卡片数据：我发起的申请总数/进行中/已结束、待办与超时待办数、
    /// 已办任务数与抄送我的实例数，供我发起的、待办任务、已办任务、抄送我的页面顶部统计展示。
    /// </summary>
    /// <param name="userId">当前用户主键。</param>
    /// <returns>审批统计聚合数据。</returns>
    public async Task<ApprovalOverviewStatsDto> GetOverviewStatsAsync(long userId)
    {
        var now = DateTime.Now;
        var startedStatuses = await _db.Queryable<SysApprovalInstance>()
            .Where(x => !x.IsDeleted && x.ApplicantId == userId)
            .Select(x => x.Status)
            .ToListAsync();
        var pendingTasks = await _db.Queryable<SysApprovalTask>()
            .Where(x => !x.IsDeleted && x.AssigneeId == userId && x.Status == 0)
            .Select(x => new { x.Deadline })
            .ToListAsync();
        var doneCount = await _db.Queryable<SysApprovalTask>()
            .CountAsync(x => !x.IsDeleted && x.AssigneeId == userId && (x.Status == 1 || x.Status == 2));
        var ccInstanceIds = await _db.Queryable<SysApprovalCc>()
            .Where(x => !x.IsDeleted && x.CcUserId == userId)
            .Select(x => x.InstanceId)
            .ToListAsync();
        return new ApprovalOverviewStatsDto
        {
            StartedTotal = startedStatuses.Count,
            StartedInProgress = startedStatuses.Count(s => s is 0 or 4),
            StartedEnded = startedStatuses.Count(s => s is 1 or 2 or 3 or 5),
            TodoPending = pendingTasks.Count,
            OverdueTodo = pendingTasks.Count(x => x.Deadline.HasValue && x.Deadline.Value <= now),
            DoneHandled = doneCount,
            CcTotal = ccInstanceIds.Distinct().Count()
        };
    }
}
