// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Modules/Workflow/ApprovalService.cs（审批流程应用服务）
// 主要职责：维护审批流程定义（节点 JSON、签核方式 any/all/ratio、审批人/抄送人与条件分支），
// 发起审批实例并按申请变量路由节点、生成待办任务，处理通过/驳回/转交/加签/撤回与条件跳过，
// 提供我的申请、我的待办、审批详情与审批记录查询，并通过站内消息与实时通知推送审批进展。
// ------------------------------------------------------------
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Application.Services.Framework.SystemManagement;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Modules.Workflow;

/// <summary>
/// 审批流程应用服务：统一管理审批流程定义与运行中的审批实例。
/// 流程节点保存在 NodesJson 中，支持 any（任一人通过）、all（全部通过）、ratio（达到通过比例）三种会签方式，
/// 并可通过条件表达式按实例 VariablesJson 决定节点是否执行或跳过；实例启动、审批处理与撤回使用事务保证
/// 实例状态、任务和审批记录的一致性，事务提交后再发送站内消息与实时通知。
/// </summary>
public partial class ApprovalService
{
    /// <summary>
    /// 流程节点与申请变量 JSON 序列化选项：使用 Web 默认命名（camelCase）并忽略属性名大小写，
    /// 兼容前端提交的历史/不同大小写节点配置，并在规范化后统一序列化保存。
    /// </summary>
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    /// <summary>
    /// 审批节点条件允许使用的运算符白名单：eq/ne 相等与不等，gt/gte/lt/lte 数值比较，
    /// contains 文本包含或数组包含，in 数组成员判断；用于在保存流程与校验实例时拒绝非法运算符。
    /// </summary>
    private static readonly HashSet<string> ConditionOperators = ["eq", "ne", "gt", "gte", "lt", "lte", "contains", "in"];

    /// <summary>
    /// SqlSugar 数据库客户端：读写审批流程、实例、任务、记录表及用户/消息表，
    /// 并负责启动实例、处理审批与撤回时的事务提交和回滚。
    /// </summary>
    private readonly ISqlSugarClient _db;
    /// <summary>
    /// 实时通知器：站内消息落库后推送 MessageCreated 事件给目标用户，实现待办、通过、驳回、抄送等即时提醒。
    /// </summary>
    private readonly IRealtimeNotifier _notifier;
    /// <summary>
    /// 业务对象关联服务：审批发起时规范化可选的 biz_type/biz_id 关联字段，并校验当前用户对来源业务单据具有访问权限。
    /// </summary>
    private readonly BizAssociationService _bizAssociationService;
    /// <summary>
    /// 领域事件总线：审批最终通过、驳回或撤回后发布 ApprovalStatusChangedEvent，供业务模块订阅推进单据状态。
    /// </summary>
    private readonly IEventBus _eventBus;
    /// <summary>
    /// 日志记录器：审批通知发送失败或领域事件发布失败时记录告警，不阻断已提交的审批主流程。
    /// </summary>
    private readonly ILogger<ApprovalService> _logger;
    /// <summary>
    /// 当前登录用户上下文：用于启用流程列表按流程分类可见角色过滤，以及审批实例操作权限校验。
    /// </summary>
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：注入数据库客户端、实时通知器、业务对象关联服务、领域事件总线、日志记录器与当前用户上下文，
    /// 分别用于审批数据持久化、审批消息实时推送、来源业务对象访问校验、状态变更事件发布、失败告警记录及流程可见范围过滤。
    /// </summary>
    public ApprovalService(
        ISqlSugarClient db,
        IRealtimeNotifier notifier,
        BizAssociationService bizAssociationService,
        IEventBus eventBus,
        ILogger<ApprovalService> logger,
        ICurrentUser currentUser)
    {
        _db = db;
        _notifier = notifier;
        _bizAssociationService = bizAssociationService;
        _eventBus = eventBus;
        _logger = logger;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 审批流程节点模型：描述单个审批节点的名称、签核方式（any/all/ratio）、比例阈值、
    /// 审批人集合、抄送人集合以及可选的条件表达式；由流程定义 NodesJson 反序列化并在校验时规范化。
    /// </summary>
    private sealed class ApprovalNode
    {
        /// <summary>
        /// 节点显示名称，用于任务、审批记录和通知文案；校验时要求非空且不超过 128 字符。
        /// </summary>
        public string Name { get; set; } = string.Empty;
        /// <summary>
        /// 签核方式：any 任一审批人通过即推进，all 全部审批人通过才推进，ratio 通过人数达到比例阈值即推进。
        /// </summary>
        public string Mode { get; set; } = "any";
        /// <summary>
        /// 比例会签通过阈值（0 到 1，仅 ratio 模式有效，未配置时默认 0.6）；其他模式下会被规范化为 null。
        /// </summary>
        public double? ApproveRatio { get; set; }
        /// <summary>
        /// 审批人用户 ID 列表：去重、去除非正数，至少需要一名有效审批人，节点执行时为每人创建待办任务。
        /// </summary>
        public List<long> Approvers { get; set; } = [];
        /// <summary>
        /// 抄送人用户 ID 列表：去重、去除非正数，节点进入时向非申请人本人发送抄送消息，不生成审批任务。
        /// </summary>
        public List<long> Cc { get; set; } = [];
        /// <summary>
        /// 可选的节点进入条件：满足条件才会创建该节点任务，否则在审批记录中写入跳过记录并继续后续节点。
        /// </summary>
        public ApprovalCondition? Condition { get; set; }
        /// <summary>节点超时小时数（历史线性流程兼容），与 TimeoutAction 配合生效。</summary>
        public double? TimeoutHours { get; set; }
        /// <summary>节点超时处理动作：none/remind/auto_approve/auto_reject。</summary>
        public string? TimeoutAction { get; set; }
        /// <summary>节点字段级权限列表（历史线性流程兼容）。</summary>
        public List<GraphFieldPermissionModel>? FieldPermissions { get; set; }
        /// <summary>是否依次审批：按 Approvers 顺序逐个生成待办任务。</summary>
        public bool Sequential { get; set; }
        /// <summary>无审批人全局策略：auto_approve 自动通过、assign_user 指定兜底审批人。</summary>
        public string? NoApproverPolicy { get; set; }
        /// <summary>无审批人策略为 assign_user 时指定的兜底审批人用户主键。</summary>
        public long? NoApproverUserId { get; set; }
    }

    /// <summary>
    /// 审批节点条件表达式模型：将实例申请变量中的指定字段与期望值按指定运算符比较，
    /// 用于控制条件分支节点是否执行；Value 保存原始 JSON 标量或数组以支持数字、字符串、布尔和 in 列表。
    /// </summary>
    private sealed class ApprovalCondition
    {
        /// <summary>
        /// 要读取的申请变量字段名（来自实例 VariablesJson 的键，匹配时忽略大小写）。
        /// </summary>
        public string Field { get; set; } = string.Empty;
        /// <summary>
        /// 比较运算符，缺省为 eq，仅允许 ConditionOperators 白名单中的值。
        /// </summary>
        public string Operator { get; set; } = "eq";
        /// <summary>
        /// 条件比较目标值：保存为 JsonElement，以保留 JSON 的数字/字符串/布尔/数组类型语义。
        /// </summary>
        public JsonElement? Value { get; set; }
    }

    /// <summary>
    /// 分页查询未删除的审批流程定义，支持按启停状态精确筛选，并用关键字模糊匹配流程名称、编码或说明；
    /// 结果按主键倒序返回审批流程 DTO 分页对象。
    /// </summary>
    public async Task<PageResult<ApprovalFlowDto>> GetFlowsPageAsync(ApprovalFlowQuery query)
    {
        var keyword = query.Keyword?.Trim();
        RefAsync<int> total = 0;
        var list = await _db.Queryable<SysApprovalFlow>()
            .Where(x => !x.IsDeleted)
            .WhereIF(query.Status.HasValue, x => x.Status == query.Status!.Value)
            .WhereIF(query.CategoryId.HasValue, x => x.CategoryId == query.CategoryId!.Value)
            .WhereIF(query.PublishState == 0, x => x.VersionNo == 0)
            .WhereIF(query.PublishState == 1, x => x.VersionNo > 0 && x.HasUnpublishedChanges == 0)
            .WhereIF(query.PublishState == 2, x => x.VersionNo > 0 && x.HasUnpublishedChanges == 1)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x =>
                x.Name.Contains(keyword!) || x.Code.Contains(keyword!) ||
                (x.Description != null && x.Description.Contains(keyword!)))
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);
        var items = list.Select(ToFlowDto).ToList();
        await EnrichFlowDtosAsync(items);
        return new PageResult<ApprovalFlowDto>
        {
            Items = items,
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

    /// <summary>
    /// 查询所有已启用（Status = 1）且未删除的审批流程定义，按主键倒序返回，供申请人选择可发起的流程。
    /// </summary>
    public async Task<List<ApprovalFlowDto>> GetEnabledFlowsAsync()
    {
        var list = await _db.Queryable<SysApprovalFlow>()
            .Where(x => !x.IsDeleted && x.Status == 1 && x.VersionNo > 0)
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToListAsync();
        // 非超级管理员按分类可见角色范围过滤：未分类、分类未限制角色或命中用户角色的流程可见；
        // 分类停用或已删除时仅超级管理员可见，避免已下线业务继续在发起入口暴露。
        if (!_currentUser.IsSuperAdmin)
        {
            var roleCodes = await GetCurrentUserRoleCodesAsync();
            var categoryIds = list.Where(x => x.CategoryId.HasValue).Select(x => x.CategoryId!.Value).Distinct().ToList();
            List<SysApprovalCategory> categories = categoryIds.Count == 0
                ? []
                : await _db.Queryable<SysApprovalCategory>()
                    .Where(x => categoryIds.Contains(x.Id) && !x.IsDeleted)
                    .ToListAsync();
            var categoryMap = categories.ToDictionary(x => x.Id);
            list = list.Where(flow =>
            {
                if (!flow.CategoryId.HasValue) return true;
                if (!categoryMap.TryGetValue(flow.CategoryId.Value, out var category)) return false;
                if (category.Status != 1) return false;
                var scopedRoles = ParseRoleCodes(category.RoleCodesJson);
                return scopedRoles.Count == 0 || scopedRoles.Any(role => roleCodes.Contains(role));
            }).ToList();
        }

        var dtos = list.Select(ToFlowDto).ToList();
        await EnrichFlowDtosAsync(dtos);
        return dtos;
    }

    /// <summary>
    /// 按主键查询未删除的审批流程定义并映射为 DTO；流程不存在或已逻辑删除时抛出 404 业务异常。
    /// </summary>
    public async Task<ApprovalFlowDto> GetFlowAsync(long id)
    {
        var dto = ToFlowDto(await FindFlowAsync(id));
        await EnrichFlowDtosAsync([dto]);
        return dto;
    }

    /// <summary>
    /// 新建审批流程定义：编码去除首尾空白并校验未删除流程中的唯一性；
    /// 解析校验并规范化节点 JSON（含签核方式、比例、审批人/抄送人与条件，且校验用户均为有效启用用户），
    /// 保存名称、编码、说明、规范化节点 JSON 与启停状态，记录创建账号后返回流程主键。
    /// </summary>
    public async Task<long> CreateFlowAsync(SaveApprovalFlowRequest request, string account)
    {
        var code = request.Code.Trim();
        if (await _db.Queryable<SysApprovalFlow>().AnyAsync(x => x.Code == code && !x.IsDeleted))
            throw new BusinessException("流程编码已存在");
        var prepared = await PrepareFlowDefinitionAsync(request.NodesJson, request.GraphJson, request.VariableDefsJson, null, null, validateUsers: true);
        var (categoryId, formType, formId) = await NormalizeFlowMetaAsync(request.CategoryId, request.FormType, request.FormId);
        var now = DateTime.Now;
        var entity = new SysApprovalFlow
        {
            Name = request.Name.Trim(),
            Code = code,
            Description = request.Description?.Trim(),
            NodesJson = prepared.NodesJson,
            GraphJson = prepared.GraphJson,
            VariableDefsJson = prepared.VariableDefsJson,
            Status = request.Status,
            CategoryId = categoryId,
            FormType = formType,
            FormId = formId,
            VersionNo = 0,
            HasUnpublishedChanges = 0,
            CreateBy = account,
            CreateTime = now
        };
        // 显式保存草稿或停用状态仅保存工作副本；启用状态且未要求草稿时自动发布 v1，兼容原有“新建即启用流程”的调用方。
        var autoPublish = !request.SaveAsDraft && request.Status == 1;
        if (!autoPublish)
        {
            entity.Id = await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
            return entity.Id;
        }

        await _db.Ado.BeginTranAsync();
        try
        {
            entity.Id = await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
            await PublishNewVersionCoreAsync(entity, "新建流程自动发布", account, now);
            await _db.Ado.CommitTranAsync();
        }
        catch
        {
            await _db.Ado.RollbackTranAsync();
            throw;
        }

        return entity.Id;
    }

    /// <summary>
    /// 更新指定审批流程定义：确认流程存在并排除自身检查编码唯一性，重新解析校验规范化节点 JSON 后
    /// 覆盖名称、编码、说明、节点配置和启停状态，同时记录修改账号与修改时间。
    /// </summary>
    public async Task UpdateFlowAsync(long id, SaveApprovalFlowRequest request, string account)
    {
        var entity = await FindFlowAsync(id);
        var code = request.Code.Trim();
        if (await _db.Queryable<SysApprovalFlow>().AnyAsync(x => x.Code == code && x.Id != id && !x.IsDeleted))
            throw new BusinessException("流程编码已存在");
        var prepared = await PrepareFlowDefinitionAsync(request.NodesJson, request.GraphJson, request.VariableDefsJson, entity.GraphJson, entity.VariableDefsJson, validateUsers: true);
        var (categoryId, formType, formId) = await NormalizeFlowMetaAsync(request.CategoryId, request.FormType, request.FormId);
        var now = DateTime.Now;
        entity.Name = request.Name.Trim();
        entity.Code = code;
        entity.Description = request.Description?.Trim();
        entity.NodesJson = prepared.NodesJson;
        entity.GraphJson = prepared.GraphJson;
        entity.VariableDefsJson = prepared.VariableDefsJson;
        entity.Status = request.Status;
        entity.CategoryId = categoryId;
        entity.FormType = formType;
        entity.FormId = formId;
        entity.UpdateBy = account;
        entity.UpdateTime = now;
        // 草稿流程在更新为启用且未要求保存草稿时自动发布 v1；已发布流程仅更新工作副本并对比当前版本标记“有更新未发布”。
        if (entity.VersionNo == 0)
        {
            if (!request.SaveAsDraft && request.Status == 1)
            {
                await _db.Ado.BeginTranAsync();
                try
                {
                    await _db.Updateable(entity).ExecuteCommandAsync();
                    await PublishNewVersionCoreAsync(entity, "草稿发布首个版本", account, now);
                    await _db.Ado.CommitTranAsync();
                }
                catch
                {
                    await _db.Ado.RollbackTranAsync();
                    throw;
                }
            }
            else
            {
                entity.HasUnpublishedChanges = 0;
                await _db.Updateable(entity).ExecuteCommandAsync();
            }

            return;
        }

        var currentVersion = await _db.Queryable<SysApprovalFlowVersion>()
            .Where(x => x.FlowId == entity.Id && x.VersionNo == entity.VersionNo && !x.IsDeleted)
            .FirstAsync();
        entity.HasUnpublishedChanges = currentVersion is null || !IsFlowContentEqual(entity, currentVersion) ? 1 : 0;
        await _db.Updateable(entity).ExecuteCommandAsync();
    }

    /// <summary>
    /// 逻辑删除指定审批流程定义：确认流程存在后将未删除记录标记为已删除并记录操作账号与时间，
    /// 不物理删除历史流程，避免影响既有审批实例的追溯。
    /// </summary>
    public async Task DeleteFlowAsync(long id, string account)
    {
        _ = await FindFlowAsync(id);
        if (!DeleteModeContext.UseSoftDelete)
        {
            await _db.Deleteable<SysApprovalFlow>().Where(x => x.Id == id).ExecuteCommandAsync();
            return;
        }
        await _db.Updateable<SysApprovalFlow>()
            .SetColumns(x => new SysApprovalFlow { IsDeleted = true, UpdateBy = account, UpdateTime = DateTime.Now })
            .Where(x => x.Id == id && !x.IsDeleted)
            .ExecuteCommandAsync();
    }

    /// <summary>
    /// 发起审批申请：加载并确认流程处于启用状态，解析校验流程节点，校验并规范化申请变量 JSON 对象；
    /// 可选 bizType/bizId 须成对提供并校验当前用户对来源业务单据具有数据权限，写入实例形成多态业务关联；
    /// 创建状态为审批中（Status = 0）的审批实例，并在事务内写入“发起申请”提交记录、从第 0 个节点开始
    /// 查找首个条件满足的节点并为其创建待办任务，若所有节点条件均不满足则直接置实例为通过（Status = 1）。
    /// 事务提交后，若有待办节点则向审批人发送待办消息并向该节点抄送人发送抄送消息，否则通知申请人自动通过；
    /// 返回审批实例 DTO。事务中任何失败都会回滚实例、记录和任务写入。
    /// </summary>
    public async Task<ApprovalInstanceDto> StartAsync(StartApprovalRequest request, long userId, string account, string userName, bool allowExtraVariables = false)
    {
        var flow = await FindFlowAsync(request.FlowId);
        if (flow.Status != 1) throw new BusinessException("流程已停用，无法发起申请");
        if (flow.VersionNo <= 0) throw new BusinessException("流程尚未发布，请先发布后再发起申请");
        // 发起时固定读取当前已发布版本的快照，后续流程修改或发布不影响在途实例按固定版本执行。
        flow = await LoadFlowSnapshotAsync(flow);
        // 图形化流程（存在 graph_json）交由图引擎按条件网关、并行网关与节点属性执行；历史线性流程继续使用原顺序节点逻辑。
        if (HasGraph(flow.GraphJson))
        {
            // 绑定在线表单的流程允许表单动态字段作为扩展变量参与条件判断，不要求预先全部定义为固定变量。
            return await StartGraphAsync(flow, request, userId, account, userName, allowExtraVariables || flow.FormId.HasValue);
        }
        var nodes = await ParseAndValidateNodesAsync(flow.NodesJson);
        var variablesJson = NormalizeVariablesJson(request.VariablesJson);
        var selectedApproversJson = NormalizeSelectedApprovers(request.SelectedApprovers);
        // 规范化多态业务关联字段：bizType 与 bizId 必须同时提供，并对来源业务单据执行数据权限访问校验，
        // 避免把审批实例挂接到当前用户无权访问的业务数据上形成越权引用。
        var (bizType, bizId) = _bizAssociationService.NormalizeOptionalLink(request.BizType, request.BizId);
        if (bizType is not null && bizId.HasValue)
        {
            await _bizAssociationService.EnsureAccessAsync(bizType, bizId);
        }

        var now = DateTime.Now;
        var instance = new SysApprovalInstance
        {
            FlowId = flow.Id,
            FlowName = flow.Name,
            FlowVersionNo = flow.VersionNo,
            Title = request.Title.Trim(),
            Content = request.Content?.Trim(),
            VariablesJson = variablesJson,
            SelectedApproversJson = selectedApproversJson,
            Status = 0,
            Priority = request.Priority,
            CurrentNode = 0,
            ApplicantId = userId,
            ApplicantName = string.IsNullOrWhiteSpace(userName) ? account : userName,
            BizType = bizType,
            BizId = bizId,
            CreateBy = account,
            CreateTime = now
        };
        var pendingNodeIndex = -1;
        await _db.Ado.BeginTranAsync();
        try
        {
            instance.Id = await _db.Insertable(instance).ExecuteReturnBigIdentityAsync();
            await _db.Insertable(new SysApprovalRecord
            {
                InstanceId = instance.Id,
                NodeIndex = 0,
                NodeName = "发起申请",
                OperatorId = userId,
                OperatorName = instance.ApplicantName,
                Action = "submit",
                Comment = instance.Content,
                ActionTime = now,
                CreateBy = account,
                CreateTime = now
            }).ExecuteCommandAsync();
            pendingNodeIndex = await FindNextExecutableNodeAsync(instance, 0, nodes, account, now);
            if (pendingNodeIndex >= 0)
            {
                // 命中可执行节点：实例停留在该节点，后续由审批人处理对应任务。
                instance.CurrentNode = pendingNodeIndex;
                instance.UpdateBy = account;
                instance.UpdateTime = now;
                await _db.Updateable(instance).ExecuteCommandAsync();
            }
            else
            {
                // 全部节点条件均不满足时自动通过，无需生成审批任务。
                instance.Status = 1;
                instance.UpdateBy = account;
                instance.UpdateTime = now;
                await _db.Updateable(instance).ExecuteCommandAsync();
            }

            await _db.Ado.CommitTranAsync();
        }
        catch
        {
            await _db.Ado.RollbackTranAsync();
            throw;
        }

        // 通知在事务提交后发送，避免事务回滚后仍向用户推送不存在的待办或结果消息。
        if (pendingNodeIndex >= 0)
        {
            await NotifyPendingAsync(instance.Id, "approval-todo", $"[审批待办] {instance.Title}", $"流程：{flow.Name}，申请人：{instance.ApplicantName}", instance.BizType, instance.BizId);
            await NotifyCcAsync(instance, nodes[pendingNodeIndex], pendingNodeIndex, account, now);
        }
        else
        {
            await NotifyUserAsync(instance.ApplicantId, $"[审批通过] {instance.Title}", $"流程：{flow.Name}，无满足条件的审批节点，自动通过", instance.Id, account, now, "approval", instance.BizType, instance.BizId);
            // 无待办节点时实例在发起后即自动通过，发布状态变更事件通知订阅方推进业务状态。
            await TryPublishStatusChangedAsync(instance, userId, instance.ApplicantName, now);
        }

        return ToInstanceDto(instance);
    }

    /// <summary>
    /// 分页查询指定申请人发起的未删除审批实例，支持按实例状态精确筛选，并用关键字模糊匹配标题或流程名称；
    /// 结果按主键倒序返回审批实例 DTO 分页对象。
    /// </summary>
    public async Task<PageResult<ApprovalInstanceDto>> GetMyInstancesAsync(long userId, ApprovalInstanceQuery query)
    {
        var keyword = query.Keyword?.Trim();
        RefAsync<int> total = 0;
        var list = await _db.Queryable<SysApprovalInstance>()
            .Where(x => !x.IsDeleted && x.ApplicantId == userId)
            .WhereIF(query.Status.HasValue, x => x.Status == query.Status!.Value)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x =>
                x.Title.Contains(keyword!) || x.FlowName.Contains(keyword!))
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);
        var items = list.Select(ToInstanceDto).ToList();
        await FillInstanceExtrasAsync(items);
        return new PageResult<ApprovalInstanceDto>
        {
            Items = items,
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

    /// <summary>
    /// 分页查询当前用户待处理的审批任务（未删除、AssigneeId 为当前用户且 Status = 0），
    /// 支持按审批实例标题或流程名称关键字过滤：先查出命中的实例 ID 再过滤任务，无命中时直接返回空页；
    /// 结果按任务主键倒序分页，并批量补充实例标题、流程名、申请人和实例状态后返回任务 DTO 分页对象。
    /// </summary>
    public async Task<PageResult<ApprovalTaskDto>> GetMyPendingTasksAsync(long userId, ApprovalInstanceQuery query)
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
                    Items = [], Total = 0, PageIndex = query.NormalizedPageIndex, PageSize = query.NormalizedPageSize
                };
            }
        }

        RefAsync<int> total = 0;
        var tasks = await _db.Queryable<SysApprovalTask>()
            .Where(x => !x.IsDeleted && x.AssigneeId == userId && x.Status == 0)
            .WhereIF(matchedInstanceIds is not null, x => matchedInstanceIds!.Contains(x.InstanceId))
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
    /// 查询审批实例详情：加载未删除实例（不存在时 404），并做访问控制——超级管理员、申请人本人，
    /// 或在该实例上存在任意未删除任务（不限于待办）的审批/相关人员可查看，否则返回 403 无权查看；
    /// 通过后按节点序号与任务主键排序加载任务，按动作时间与记录主键排序加载审批记录，组装实例、任务和记录详情。
    /// </summary>
    public async Task<ApprovalDetailDto> GetDetailAsync(long id, long userId, bool isSuperAdmin)
    {
        var instance = await _db.Queryable<SysApprovalInstance>()
            .Where(x => x.Id == id && !x.IsDeleted)
            .FirstAsync() ?? throw new BusinessException("审批申请不存在", 404);
        // 非管理员且非申请人时，必须是该实例的参与审批人才允许查看，防止越权读取审批内容。
        if (!isSuperAdmin && instance.ApplicantId != userId)
        {
            var hasTask = await _db.Queryable<SysApprovalTask>()
                .AnyAsync(x => x.InstanceId == id && x.AssigneeId == userId && !x.IsDeleted);
            if (!hasTask)
            {
                // 抄送接收人同样可查看被抄送实例详情，便于从“抄送我的”进入追溯。
                var hasCc = await _db.Queryable<SysApprovalCc>()
                    .AnyAsync(x => x.InstanceId == id && x.CcUserId == userId && !x.IsDeleted);
                if (!hasCc) throw new BusinessException("无权查看该审批申请", 403);
            }
        }

        var tasks = await _db.Queryable<SysApprovalTask>()
            .Where(x => x.InstanceId == id && !x.IsDeleted)
            .OrderBy(x => x.NodeIndex)
            .OrderBy(x => x.Id)
            .ToListAsync();
        var records = await _db.Queryable<SysApprovalRecord>()
            .Where(x => x.InstanceId == id && !x.IsDeleted)
            .OrderBy(x => x.ActionTime)
            .OrderBy(x => x.Id)
            .ToListAsync();
        // 非申请人/超管的审批参与人按当前节点字段级权限脱敏申请变量，隐藏字段不返回、只读字段附带权限标记。
        var instanceDto = ToInstanceDto(instance);
        var fieldPermissions = await ResolveViewerFieldPermissionsAsync(instance, userId, isSuperAdmin, tasks);
        instanceDto.VariablesJson = fieldPermissions.VariablesJson;
        await FillInstanceExtrasAsync([instanceDto]);
        return new ApprovalDetailDto
        {
            Instance = instanceDto,
            Tasks = await ToTaskDtosAsync(tasks),
            Records = records.Select(ToRecordDto).ToList(),
            Comments = await LoadCommentDtosAsync(id),
            FieldPermissions = fieldPermissions.Permissions
        };
    }

    /// <summary>
    /// 审批人处理待办任务：校验任务存在且属于当前用户、任务状态为待处理、所属实例仍在审批中，
    /// 并重新解析流程节点校验任务节点序号合法（不重复校验用户状态）。随后在事务内：
    /// 将任务标记为通过（1）或驳回（2）、写入意见/处理时间/操作人，并追加 approve 或 reject 审批记录；
    /// 计算当前节点进度后，驳回时——any/all 模式立即驳回，ratio 模式仅在“已通过人数 + 剩余待办人数”仍小于
    /// 所需通过人数时提前驳回，否则保留节点等待其他审批人；通过时——any 模式立即推进，ratio 模式达到所需
    /// 通过人数才推进，all 模式全部待办处理完才推进；节点推进时自动关闭同节点其余待办（排除当前任务），
    /// 从下一节点开始查找并进入下一个条件满足的节点，若无后续可执行节点则整单通过（Status = 1）。
    /// 事务提交后按最终结果向申请人发送通过/驳回通知，或向新节点审批人发送待办通知并抄送新节点抄送人；
    /// 最后以超级管理员视角返回最新审批详情。事务中异常会整体回滚任务、记录与实例状态变更。
    /// </summary>
    public Task<ApprovalDetailDto> HandleAsync(long taskId, long userId, string account, string userName, HandleApprovalRequest request)
        => HandleInternalAsync(taskId, userId, account, userName, request, systemActor: false);

    /// <summary>
    /// 系统超时自动处理入口：由定时扫描器在任务超过截止时间且节点配置自动通过/自动驳回时调用，
    /// 跳过任务归属当前用户校验，以系统操作人（OperatorId=0）写入审批记录并推进流程。
    /// </summary>
    /// <param name="taskId">超时待处理任务主键。</param>
    /// <param name="approved">是否自动通过（true 通过，false 驳回）。</param>
    /// <param name="comment">系统自动处理说明。</param>
    /// <returns>最新审批详情。</returns>
    public Task<ApprovalDetailDto> HandleTimeoutAsync(long taskId, bool approved, string comment)
        => HandleInternalAsync(taskId, 0, "system", "系统超时处理", new HandleApprovalRequest { Approved = approved, Comment = comment }, systemActor: true);

    /// <summary>
    /// 审批任务处理核心实现：统一承载人工审批与系统超时自动处理；人工处理校验任务归属，
    /// 系统处理允许越过分属校验并以操作人 0 记录留痕，其余实例状态、版本快照与流转规则完全一致。
    /// </summary>
    /// <param name="taskId">审批任务主键。</param>
    /// <param name="userId">操作人用户主键；系统处理时为 0。</param>
    /// <param name="account">操作账号；系统处理时为 system。</param>
    /// <param name="userName">操作人显示姓名。</param>
    /// <param name="request">处理结果。</param>
    /// <param name="systemActor">是否系统超时自动处理。</param>
    /// <returns>最新审批详情。</returns>
    private async Task<ApprovalDetailDto> HandleInternalAsync(long taskId, long userId, string account, string userName, HandleApprovalRequest request, bool systemActor)
    {
        var task = await _db.Queryable<SysApprovalTask>()
            .Where(x => x.Id == taskId && !x.IsDeleted)
            .FirstAsync() ?? throw new BusinessException("审批任务不存在", 404);
        if (!systemActor && task.AssigneeId != userId) throw new BusinessException("只能处理自己的审批任务", 403);
        if (task.Status != 0) throw new BusinessException("审批任务已处理");
        var instance = await _db.Queryable<SysApprovalInstance>()
            .Where(x => x.Id == task.InstanceId && !x.IsDeleted)
            .FirstAsync() ?? throw new BusinessException("审批申请不存在", 404);
        if (instance.Status == 4) throw new BusinessException("审批申请已暂停，请恢复后再处理");
        if (instance.Status != 0) throw new BusinessException("审批申请已结束");
        // 处理任务时按实例发起时固定的流程版本快照读取定义，避免流程发布新版本影响在途审批。
        var flow = await FindFlowForInstanceAsync(instance);
        var operatorId = systemActor ? 0L : userId;
        var operatorName = systemActor ? "系统超时处理" : (string.IsNullOrWhiteSpace(userName) ? account : userName);
        // 图形化流程按任务节点标识定位图节点并按节点审批模式推进；历史线性流程继续按 node_index 顺序推进。
        if (HasGraph(flow.GraphJson))
        {
            return await HandleGraphTaskAsync(task, instance, flow, operatorId, account, operatorName, request);
        }
        var nodes = await ParseAndValidateNodesAsync(flow.NodesJson, validateUsers: false);
        if (task.NodeIndex < 0 || task.NodeIndex >= nodes.Count) throw new BusinessException("审批流程节点配置异常");
        var node = nodes[task.NodeIndex];
        var now = DateTime.Now;
        var comment = request.Comment?.Trim();
        var nextNodeIndex = -1;
        var finalStatus = 0;
        var sequentialWaiting = false;

        await _db.Ado.BeginTranAsync();
        try
        {
            task.Status = request.Approved ? 1 : 2;
            task.Comment = comment;
            task.HandleTime = now;
            task.UpdateBy = account;
            task.UpdateTime = now;
            await _db.Updateable(task).ExecuteCommandAsync();
            await _db.Insertable(new SysApprovalRecord
            {
                InstanceId = instance.Id,
                NodeIndex = task.NodeIndex,
                NodeName = task.NodeName,
                OperatorId = operatorId,
                OperatorName = operatorName,
                Action = request.Approved ? "approve" : "reject",
                Comment = comment,
                ActionTime = now,
                CreateBy = account,
                CreateTime = now
            }).ExecuteCommandAsync();

            if (request.Approved && node.Sequential)
            {
                // 依次审批：当前审批人通过后按顺序为下一位审批人生成待办，保持节点等待。
                var approvedCount = await _db.Queryable<SysApprovalTask>()
                    .Where(x => x.InstanceId == instance.Id && x.NodeIndex == task.NodeIndex && x.Status == 1 && !x.IsDeleted)
                    .CountAsync();
                if (approvedCount < node.Approvers.Count)
                {
                    var nextApproverId = node.Approvers[approvedCount];
                    var nextUser = await FindValidUserOptionAsync(nextApproverId);
                    if (nextUser.HasValue)
                    {
                        var nextSequentialTask = new SysApprovalTask
                        {
                            InstanceId = instance.Id,
                            NodeIndex = task.NodeIndex,
                            NodeName = task.NodeName,
                            AssigneeId = nextUser.Value.Id,
                            AssigneeName = nextUser.Value.Name,
                            Status = 0,
                            Mode = node.Mode,
                            CreateBy = account,
                            CreateTime = now
                        };
                        await ApplyTaskAssignmentAsync(nextSequentialTask, nextUser.Value.Id, nextUser.Value.Name, now);
                        ApplyTaskTimeout(nextSequentialTask, node.TimeoutHours, node.TimeoutAction, now);
                        await _db.Insertable(nextSequentialTask).ExecuteCommandAsync();
                        sequentialWaiting = true;
                    }
                }
            }

            var nodeProgress = await GetNodeProgressAsync(instance.Id, task.NodeIndex, node);
            if (!request.Approved)
            {
                var rejectNow = true;
                if (node.Mode == "ratio")
                {
                    // 比例会签下需判断剩余待办即使全部通过是否仍达不到阈值，达不到才提前终止整单。
                    rejectNow = nodeProgress.Approved + nodeProgress.Pending < nodeProgress.Required;
                }

                if (rejectNow)
                {
                    await ClosePendingTasksAsync(instance.Id, null, account, now);
                    instance.Status = 2;
                    instance.UpdateBy = account;
                    instance.UpdateTime = now;
                    await _db.Updateable(instance).ExecuteCommandAsync();
                    finalStatus = 2;
                }
            }
            else if (!sequentialWaiting)
            {
                // 签核推进策略：any 一票通过，ratio 达到所需票数，all（默认分支）需全部待办处理完毕。
                var advance = node.Mode switch
                {
                    "any" => true,
                    "ratio" => nodeProgress.Approved >= nodeProgress.Required,
                    _ => nodeProgress.Pending == 0
                };
                if (advance)
                {
                    // 节点推进后关闭同节点其余待办，但排除当前已处理任务以免覆盖其审批结论。
                    await ClosePendingTasksAsync(instance.Id, task.NodeIndex, account, now, task.Id);
                    nextNodeIndex = await FindNextExecutableNodeAsync(
                        instance, task.NodeIndex + 1, nodes, account, now);
                    if (nextNodeIndex >= 0)
                    {
                        instance.CurrentNode = nextNodeIndex;
                        instance.UpdateBy = account;
                        instance.UpdateTime = now;
                        await _db.Updateable(instance).ExecuteCommandAsync();
                    }
                    else
                    {
                        instance.Status = 1;
                        instance.UpdateBy = account;
                        instance.UpdateTime = now;
                        await _db.Updateable(instance).ExecuteCommandAsync();
                        finalStatus = 1;
                    }
                }
            }

            await _db.Ado.CommitTranAsync();
        }
        catch
        {
            await _db.Ado.RollbackTranAsync();
            throw;
        }

        if (finalStatus == 1)
        {
            await NotifyUserAsync(instance.ApplicantId, $"[审批通过] {instance.Title}", $"流程：{instance.FlowName}，审批人：{operatorName}", instance.Id, account, now, "approval", instance.BizType, instance.BizId);
        }
        else if (finalStatus == 2)
        {
            await NotifyUserAsync(instance.ApplicantId, $"[审批驳回] {instance.Title}", $"流程：{instance.FlowName}，审批人：{operatorName}，意见：{comment ?? "无"}", instance.Id, account, now, "approval", instance.BizType, instance.BizId);
        }
        else if (nextNodeIndex >= 0)
        {
            var nextNode = nodes[nextNodeIndex];
            await NotifyPendingAsync(instance.Id, "approval-todo", $"[审批待办] {instance.Title}", $"流程：{instance.FlowName}，当前节点：{nextNode.Name}", instance.BizType, instance.BizId);
            await NotifyCcAsync(instance, nextNode, nextNodeIndex, account, now);
        }
        else if (sequentialWaiting)
        {
            await NotifyPendingAsync(instance.Id, "approval-todo", $"[审批待办] {instance.Title}", $"流程：{instance.FlowName}，当前节点：{task.NodeName}", instance.BizType, instance.BizId);
        }

        if (finalStatus is 1 or 2)
        {
            // 审批通过或驳回已提交后发布状态变更领域事件，发布失败仅告警不影响审批结果返回。
            await TryPublishStatusChangedAsync(instance, operatorId, operatorName, now);
        }

        return await GetDetailAsync(instance.Id, userId == 0 ? instance.ApplicantId : userId, true);
    }

    /// <summary>
    /// 将当前用户待处理的审批任务转交给其他有效用户：校验任务属于当前用户且待处理、所属实例仍在审批中，
    /// 拒绝转交给自己或已是同实例同节点待办审批人的目标用户，并校验目标用户未删除且启用；
    /// 成功后把任务受理人改为目标用户，写入 transfer 审批记录（附可选说明），并推送待办消息给目标用户。
    /// 原任务 ID 与节点进度不变，仅变更处理人。
    /// </summary>
    public async Task TransferAsync(long taskId, long userId, string account, string userName, TransferTaskRequest request)
    {
        var task = await FindPendingOwnTaskAsync(taskId, userId);
        if (request.UserId == userId) throw new BusinessException("不能转交给自己");
        var instance = await FindActiveInstanceAsync(task.InstanceId);
        var target = await FindValidUserAsync(request.UserId);
        // 避免同一节点同一目标用户出现重复待办任务，干扰签核统计。
        var exists = await _db.Queryable<SysApprovalTask>()
            .AnyAsync(x => x.InstanceId == task.InstanceId && x.NodeIndex == task.NodeIndex && x.AssigneeId == request.UserId && x.Status == 0 && !x.IsDeleted);
        if (exists) throw new BusinessException("目标用户已是当前节点的待办审批人");
        var now = DateTime.Now;
        var operatorName = string.IsNullOrWhiteSpace(userName) ? account : userName;
        task.AssigneeId = target.Id;
        task.AssigneeName = string.IsNullOrWhiteSpace(target.Name) ? target.Account : target.Name;
        task.UpdateBy = account;
        task.UpdateTime = now;
        await _db.Updateable(task).ExecuteCommandAsync();
        await _db.Insertable(new SysApprovalRecord
        {
            InstanceId = instance.Id,
            NodeIndex = task.NodeIndex,
            NodeName = task.NodeName,
            OperatorId = userId,
            OperatorName = operatorName,
            Action = "transfer",
            Comment = $"转交给 {task.AssigneeName}" + (string.IsNullOrWhiteSpace(request.Comment) ? string.Empty : $"：{request.Comment.Trim()}"),
            ActionTime = now,
            CreateBy = account,
            CreateTime = now
        }).ExecuteCommandAsync();
        await NotifyUserAsync(task.AssigneeId, $"[审批待办] {instance.Title}", $"流程：{instance.FlowName}，节点：{task.NodeName}（由 {operatorName} 转交）", instance.Id, account, now, "approval-todo", instance.BizType, instance.BizId);
    }

    /// <summary>
    /// 为当前用户待处理的审批任务加签：校验任务归属与待办状态、所属实例仍在审批中，
    /// 拒绝给自己加签或重复添加同节点已在待办的目标用户，并校验目标用户有效；
    /// 与转交不同，加签会保留原任务不变，在同一节点为被加签人新建一条待办任务（沿用节点 Mode 与名称），
    /// 写入 add_sign 审批记录（附可选说明），并向被加签人推送待办消息。
    /// </summary>
    public async Task AddSignAsync(long taskId, long userId, string account, string userName, TransferTaskRequest request)
    {
        var task = await FindPendingOwnTaskAsync(taskId, userId);
        if (request.UserId == userId) throw new BusinessException("不能给自己加签");
        var instance = await FindActiveInstanceAsync(task.InstanceId);
        var target = await FindValidUserAsync(request.UserId);
        var exists = await _db.Queryable<SysApprovalTask>()
            .AnyAsync(x => x.InstanceId == task.InstanceId && x.NodeIndex == task.NodeIndex && x.AssigneeId == request.UserId && x.Status == 0 && !x.IsDeleted);
        if (exists) throw new BusinessException("目标用户已是当前节点的待办审批人");
        var now = DateTime.Now;
        var operatorName = string.IsNullOrWhiteSpace(userName) ? account : userName;
        var targetName = string.IsNullOrWhiteSpace(target.Name) ? target.Account : target.Name;
        var newTask = new SysApprovalTask
        {
            InstanceId = task.InstanceId,
            NodeIndex = task.NodeIndex,
            NodeId = task.NodeId,
            NodeName = task.NodeName,
            AssigneeId = target.Id,
            AssigneeName = targetName,
            Status = 0,
            Mode = task.Mode,
            CreateBy = account,
            CreateTime = now
        };
        await _db.Insertable(newTask).ExecuteCommandAsync();
        await _db.Insertable(new SysApprovalRecord
        {
            InstanceId = instance.Id,
            NodeIndex = task.NodeIndex,
            NodeName = task.NodeName,
            OperatorId = userId,
            OperatorName = operatorName,
            Action = "add_sign",
            Comment = $"加签 {targetName}" + (string.IsNullOrWhiteSpace(request.Comment) ? string.Empty : $"：{request.Comment.Trim()}"),
            ActionTime = now,
            CreateBy = account,
            CreateTime = now
        }).ExecuteCommandAsync();
        await NotifyUserAsync(target.Id, $"[审批待办] {instance.Title}", $"流程：{instance.FlowName}，节点：{task.NodeName}（{operatorName} 加签）", instance.Id, account, now, "approval-todo", instance.BizType, instance.BizId);
    }

    /// <summary>
    /// 申请人撤回审批申请：校验实例未删除、申请人为当前用户且实例仍处于审批中（Status = 0）；
    /// 在事务内关闭该实例全部待办任务、将实例状态置为已撤回（Status = 3）并记录更新审计，
    /// 同时追加一条 withdraw 审批记录（节点名“撤回申请”）；任一步失败整体回滚。
    /// </summary>
    public async Task WithdrawAsync(long id, long userId, string account)
    {
        var instance = await _db.Queryable<SysApprovalInstance>()
            .Where(x => x.Id == id && !x.IsDeleted)
            .FirstAsync() ?? throw new BusinessException("审批申请不存在", 404);
        if (instance.ApplicantId != userId) throw new BusinessException("只能撤回自己的申请", 403);
        if (instance.Status == 4) throw new BusinessException("审批申请已暂停，请恢复后再撤回");
        if (instance.Status != 0) throw new BusinessException("当前状态不可撤回");
        var now = DateTime.Now;
        await _db.Ado.BeginTranAsync();
        try
        {
            await ClosePendingTasksAsync(instance.Id, null, account, now);
            // 图流程撤回时同步取消全部等待中的执行令牌，避免后续节点推进逻辑误判仍有活跃分支。
            await _db.Updateable<SysApprovalToken>()
                .SetColumns(x => new SysApprovalToken { Status = 2, UpdateBy = account, UpdateTime = now })
                .Where(x => x.InstanceId == instance.Id && x.Status != 2 && !x.IsDeleted)
                .ExecuteCommandAsync();
            instance.Status = 3;
            instance.UpdateBy = account;
            instance.UpdateTime = now;
            await _db.Updateable(instance).ExecuteCommandAsync();
            await _db.Insertable(new SysApprovalRecord
            {
                InstanceId = instance.Id,
                NodeIndex = instance.CurrentNode,
                NodeName = "撤回申请",
                OperatorId = userId,
                OperatorName = instance.ApplicantName,
                Action = "withdraw",
                ActionTime = now,
                CreateBy = account,
                CreateTime = now
            }).ExecuteCommandAsync();
            await _db.Ado.CommitTranAsync();
        }
        catch
        {
            await _db.Ado.RollbackTranAsync();
            throw;
        }

        // 撤回事务提交后发布状态变更领域事件，使订阅方同步回滚或关闭关联业务单据状态。
        await TryPublishStatusChangedAsync(instance, userId, instance.ApplicantName, now);
    }

    /// <summary>
    /// 发布审批状态变更领域事件：仅在审批实例进入最终状态（通过/驳回/撤回）后调用，
    /// 事件携带实例、流程、业务关联与操作人信息；发布或订阅方异常统一记录告警并吞掉，避免影响已提交的审批主流程。
    /// </summary>
    private async Task TryPublishStatusChangedAsync(SysApprovalInstance instance, long operatorId, string operatorName, DateTime occurredAt)
    {
        try
        {
            await _eventBus.PublishAsync(new ApprovalStatusChangedEvent
            {
                InstanceId = instance.Id,
                FlowId = instance.FlowId,
                FlowName = instance.FlowName,
                Title = instance.Title,
                Status = instance.Status,
                BizType = instance.BizType,
                BizId = instance.BizId,
                ApplicantId = instance.ApplicantId,
                OperatorId = operatorId,
                OperatorName = operatorName,
                OccurredAt = occurredAt
            });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "发布审批状态变更事件失败 InstanceId={InstanceId} Status={Status}", instance.Id, instance.Status);
        }
    }

    /// <summary>
    /// 查找当前用户本人待处理的审批任务：按主键加载未删除任务（不存在 404），
    /// 校验受理人必须是当前用户（否则 403）且任务状态为 0 待处理（否则提示已处理）；通过后返回任务实体。
    /// </summary>
    private async Task<SysApprovalTask> FindPendingOwnTaskAsync(long taskId, long userId)
    {
        var task = await _db.Queryable<SysApprovalTask>()
            .Where(x => x.Id == taskId && !x.IsDeleted)
            .FirstAsync() ?? throw new BusinessException("审批任务不存在", 404);
        if (task.AssigneeId != userId) throw new BusinessException("只能操作自己的审批任务", 403);
        if (task.Status != 0) throw new BusinessException("审批任务已处理");
        return task;
    }

    /// <summary>
    /// 查找仍在审批中的审批实例：按主键加载未删除实例（不存在 404），
    /// 要求实例状态为 0（审批中），已通过、已驳回或已撤回时抛出“审批申请已结束”业务异常。
    /// </summary>
    private async Task<SysApprovalInstance> FindActiveInstanceAsync(long instanceId)
    {
        var instance = await _db.Queryable<SysApprovalInstance>()
            .Where(x => x.Id == instanceId && !x.IsDeleted)
            .FirstAsync() ?? throw new BusinessException("审批申请不存在", 404);
        if (instance.Status == 4) throw new BusinessException("审批申请已暂停，请先恢复");
        if (instance.Status != 0) throw new BusinessException("审批申请已结束");
        return instance;
    }

    /// <summary>
    /// 查找有效的目标用户：要求用户 ID 对应记录未删除且处于启用状态（Status = 1），
    /// 不存在或已禁用时抛出不带 HTTP 状态码的业务异常，供转交、加签等操作校验受理人。
    /// </summary>
    private async Task<SysUser> FindValidUserAsync(long userId)
    {
        var user = await _db.Queryable<SysUser>()
            .ClearFilter()
            .Where(x => x.Id == userId && !x.IsDeleted && x.Status == 1
                && (x.TenantId == TenantContext.CurrentTenantId || x.IsSuperAdmin))
            .FirstAsync();
        if (user is null) throw new BusinessException("目标用户不存在或已被禁用");
        return user;
    }

    /// <summary>
    /// 统计当前实例指定节点的处理进度：加载该节点未删除且未被关闭（Status 不等于 3）的任务，
    /// 计算总任务数、已通过数（Status = 1）、待处理数（Status = 0），并按节点签核方式计算所需通过人数：
    /// ratio 模式为总任务数乘以通过比例（缺省 0.6）向上取整且至少为 1，all 模式为全部任务数，
    /// any 模式固定为 1。返回总数、已通过数、待处理数和所需通过数四元组。
    /// </summary>
    private async Task<(int Total, int Approved, int Pending, int Required)> GetNodeProgressAsync(long instanceId, int nodeIndex, ApprovalNode node)
    {
        var tasks = await _db.Queryable<SysApprovalTask>()
            .Where(x => x.InstanceId == instanceId && x.NodeIndex == nodeIndex && !x.IsDeleted && x.Status != 3)
            .ToListAsync();
        var total = tasks.Count;
        var approved = tasks.Count(x => x.Status == 1);
        var pending = tasks.Count(x => x.Status == 0);
        // 关闭任务（Status = 3）已计入状态流转结果，不参与节点所需通过人数基数。
        var required = node.Mode == "ratio"
            ? Math.Max(1, (int)Math.Ceiling(total * (node.ApproveRatio ?? 0.6)))
            : node.Mode == "all" ? total : 1;
        return (total, approved, pending, required);
    }

    /// <summary>
    /// 从 startIndex 开始查找首个条件满足的可执行审批节点：解析实例申请变量后按顺序检查每个节点的条件，
    /// 命中时调用 CreateNodeWorkAsync 为该节点生成待办任务并返回其节点索引；
    /// 未命中的节点写入操作人为“系统”的 skip 审批记录（说明条件不满足已跳过）后继续向后查找；
    /// 若后续没有任何可执行节点则返回 -1，用于触发流程自动通过。
    /// </summary>
    private async Task<int> FindNextExecutableNodeAsync(
        SysApprovalInstance instance,
        int startIndex,
        List<ApprovalNode> nodes,
        string account,
        DateTime now)
    {
        var variables = ParseVariables(instance.VariablesJson);
        for (var index = startIndex; index < nodes.Count; index++)
        {
            var node = nodes[index];
            if (IsConditionSatisfied(node.Condition, variables))
            {
                if (await CreateNodeWorkAsync(instance, index, node, account, now))
                {
                    return index;
                }

                // 无审批人且策略为自动通过：记录跳过轨迹后继续查找下一可执行节点。
                await _db.Insertable(new SysApprovalRecord
                {
                    InstanceId = instance.Id,
                    NodeIndex = index,
                    NodeName = node.Name,
                    OperatorId = 0,
                    OperatorName = "系统",
                    Action = "skip",
                    Comment = "未解析到有效审批人，自动通过",
                    ActionTime = now,
                    CreateBy = account,
                    CreateTime = now
                }).ExecuteCommandAsync();
                continue;
            }

            // 条件不满足也记录跳过轨迹，便于审批详情中追溯分支路由过程。
            await _db.Insertable(new SysApprovalRecord
            {
                InstanceId = instance.Id,
                NodeIndex = index,
                NodeName = node.Name,
                OperatorId = 0,
                OperatorName = "系统",
                Action = "skip",
                Comment = "条件不满足，已跳过节点",
                ActionTime = now,
                CreateBy = account,
                CreateTime = now
            }).ExecuteCommandAsync();
        }

        return -1;
    }

    /// <summary>
    /// 为进入的审批节点批量创建待办任务：一次性查询节点审批人与抄送人中未删除的用户信息，
    /// 为每个去重后的有效审批人生成 Status = 0、沿用节点 Mode 的 SysApprovalTask（审批人显示名优先取姓名，
    /// 缺省回退账号）；抄送人只参与通知不生成任务；若没有任何有效审批人则抛出业务异常并触发外层事务回滚。
    /// </summary>
    private async Task<bool> CreateNodeWorkAsync(SysApprovalInstance instance, int nodeIndex, ApprovalNode node, string account, DateTime now)
    {
        var userIds = node.Approvers.Concat(node.Cc).Distinct().ToList();
        var users = await _db.Queryable<SysUser>()
            .ClearFilter()
            .Where(x => userIds.Contains(x.Id) && !x.IsDeleted
                && (x.TenantId == TenantContext.CurrentTenantId || x.IsSuperAdmin))
            .Select(x => new { x.Id, x.Account, x.Name })
            .ToListAsync();
        var userMap = users.ToDictionary(x => x.Id);
        var tasks = new List<SysApprovalTask>();
        // 依次审批首次仅生成首位审批人的待办，后续由审批通过时逐个生成下一位任务。
        var activeApproverIds = node.Sequential ? node.Approvers.Distinct().Take(1).ToList() : node.Approvers.Distinct().ToList();
        foreach (var approverId in activeApproverIds)
        {
            if (!userMap.TryGetValue(approverId, out var user)) continue;
            var approverName = string.IsNullOrWhiteSpace(user.Name) ? user.Account : user.Name;
            var task = new SysApprovalTask
            {
                InstanceId = instance.Id,
                NodeIndex = nodeIndex,
                NodeName = node.Name,
                AssigneeId = approverId,
                AssigneeName = approverName,
                Status = 0,
                Mode = node.Mode,
                CreateBy = account,
                CreateTime = now
            };
            // 命中生效委托时改派代理人并记录委托来源；按节点配置写入超时截止时间与超时动作。
            await ApplyTaskAssignmentAsync(task, approverId, approverName, now);
            ApplyTaskTimeout(task, node.TimeoutHours, node.TimeoutAction, now);
            tasks.Add(task);
        }

        if (tasks.Count == 0)
        {
            // 无审批人策略：指定人处理时生成兜底审批人任务，否则返回 false 由调用方记录跳过并自动通过。
            var policy = string.IsNullOrWhiteSpace(node.NoApproverPolicy) ? "auto_approve" : node.NoApproverPolicy.Trim().ToLowerInvariant();
            if (policy == "assign_user" && node.NoApproverUserId is > 0)
            {
                var fallback = await FindValidUserOptionAsync(node.NoApproverUserId.Value);
                if (fallback.HasValue)
                {
                    var fallbackTask = new SysApprovalTask
                    {
                        InstanceId = instance.Id,
                        NodeIndex = nodeIndex,
                        NodeName = node.Name,
                        AssigneeId = fallback.Value.Id,
                        AssigneeName = fallback.Value.Name,
                        Status = 0,
                        Mode = node.Mode,
                        CreateBy = account,
                        CreateTime = now
                    };
                    await ApplyTaskAssignmentAsync(fallbackTask, fallback.Value.Id, fallback.Value.Name, now);
                    ApplyTaskTimeout(fallbackTask, node.TimeoutHours, node.TimeoutAction, now);
                    tasks.Add(fallbackTask);
                }
            }

            if (tasks.Count == 0) return false;
        }

        await _db.Insertable(tasks).ExecuteCommandAsync();
        return true;
    }

    /// <summary>
    /// 向进入节点的抄送人发送审批抄送消息：遍历去重后的抄送人列表，跳过申请人本人，
    /// 通过站内消息与实时通知推送包含流程名、节点名和申请人姓名的抄送提醒。
    /// </summary>
    private async Task NotifyCcAsync(SysApprovalInstance instance, ApprovalNode node, int nodeIndex, string account, DateTime now)
    {
        foreach (var ccId in node.Cc.Distinct())
        {
            if (ccId == instance.ApplicantId) continue;
            await RecordCcAsync(instance, nodeIndex, node.Name, ccId, account, now);
            await NotifyUserAsync(ccId, $"[审批抄送] {instance.Title}", $"流程：{instance.FlowName}，节点：{node.Name}，申请人：{instance.ApplicantName}", instance.Id, account, now, "approval", instance.BizType, instance.BizId);
        }
    }

    /// <summary>
    /// 批量关闭待处理的审批任务：把指定实例下未删除且 Status = 0 的任务置为已关闭（Status = 3），
    /// 写入统一关闭说明、处理时间和操作审计；可通过 nodeIndex 仅关闭某节点任务（节点流转时使用），
    /// 并通过 exceptTaskId 排除当前刚由审批人处理完的任务，避免覆盖其审批结论。
    /// </summary>
    private async Task ClosePendingTasksAsync(long instanceId, int? nodeIndex, string account, DateTime now, long? exceptTaskId = null)
    {
        await _db.Updateable<SysApprovalTask>()
            .SetColumns(x => new SysApprovalTask
            {
                Status = 3,
                Comment = "流程已流转，任务自动关闭",
                HandleTime = now,
                UpdateBy = account,
                UpdateTime = now
            })
            .Where(x => x.InstanceId == instanceId && x.Status == 0 && !x.IsDeleted)
            .WhereIF(nodeIndex.HasValue, x => x.NodeIndex == nodeIndex!.Value)
            .WhereIF(exceptTaskId.HasValue, x => x.Id != exceptTaskId!.Value)
            .ExecuteCommandAsync();
    }

    /// <summary>
    /// 向指定实例当前所有待办任务的受理人发送待办通知：查询该实例未删除且 Status = 0 的任务，
    /// 按受理人去重后逐一调用 NotifyUserAsync，消息来源类型使用传入的 sourceType（如 approval-todo），
    /// 操作账号固定记为 system；可选传入审批实例关联的 bizType/bizId，使待办消息继承业务对象关联。
    /// </summary>
    private async Task NotifyPendingAsync(long instanceId, string sourceType, string title, string content, string? bizType = null, long? bizId = null)
    {
        try
        {
            var tasks = await _db.Queryable<SysApprovalTask>()
                .Where(x => x.InstanceId == instanceId && x.Status == 0 && !x.IsDeleted)
                .ToListAsync();
            foreach (var assigneeId in tasks.Select(x => x.AssigneeId).Distinct())
            {
                await NotifyUserAsync(assigneeId, title, content, instanceId, "system", DateTime.Now, sourceType, bizType, bizId);
            }
        }
        catch (Exception ex)
        {
            // 待办提醒为尽力而为的辅助动作，查询或推送失败不影响已提交的审批流转。
            _logger.LogWarning(ex, "发送审批待办通知失败 InstanceId={InstanceId}", instanceId);
        }
    }

    /// <summary>
    /// 向有效用户发送审批站内消息并实时推送：跳过非正数接收人以及不存在、已删除或禁用用户；
    /// 将标题截断至 128 字符、内容截断至 2000 字符后写入 SysMessage（Type = 1 未读消息，
    /// SourceType 默认 approval，SourceId 关联审批实例或任务来源）；审批实例带业务关联时同步写入
    /// biz_type/biz_id 使消息可通过业务对象聚合查询；落库成功后调用实时通知器推送
    /// MessageCreatedEvent（发送方显示“审批中心”），推送结果不返回给调用方。
    /// </summary>
    private async Task NotifyUserAsync(
        long receiverId,
        string title,
        string content,
        long sourceId,
        string account,
        DateTime now,
        string sourceType = "approval",
        string? bizType = null,
        long? bizId = null)
    {
        if (receiverId <= 0) return;
        try
        {
            var exists = await _db.Queryable<SysUser>()
                .ClearFilter()
                .AnyAsync(x => x.Id == receiverId && !x.IsDeleted && x.Status == 1
                    && (x.TenantId == TenantContext.CurrentTenantId || x.IsSuperAdmin));
            if (!exists) return;
            var message = new SysMessage
            {
                // 数据库字段长度受限，发送前按上限截断，避免长标题或长审批意见导致消息落库失败。
                Title = title.Length > 128 ? title[..128] : title,
                Content = content.Length > 2000 ? content[..2000] : content,
                Type = 1,
                ReceiverId = receiverId,
                IsRead = false,
                SourceType = sourceType,
                SourceId = sourceId,
                BizType = bizType,
                BizId = bizId,
                CreateBy = account,
                CreateTime = now
            };
            message.Id = await _db.Insertable(message).ExecuteReturnBigIdentityAsync();
            await _notifier.NotifyMessageCreatedAsync(message.ReceiverId, new MessageCreatedEvent
            {
                Title = message.Title,
                Content = message.Content,
                Type = message.Type,
                SenderName = "审批中心",
                CreateTime = message.CreateTime
            });
        }
        catch (Exception ex)
        {
            // 消息落库或实时推送失败只记录告警：审批事务已提交，通知异常不得触发调用方误判为审批失败。
            _logger.LogWarning(ex, "发送审批站内消息失败 ReceiverId={ReceiverId} SourceId={SourceId}", receiverId, sourceId);
        }
    }

    /// <summary>
    /// 解析并校验流程节点 JSON：反序列化为 ApprovalNode 列表（格式非法抛业务异常），
    /// 要求 1 到 20 个节点；逐节点规范化节点名（非空且不超过 128）、签核方式（缺省 any，仅 any/all/ratio），
    /// ratio 模式比例缺省 0.6、必须位于 (0, 1] 并保留四位小数，其他模式清空比例；
    /// 审批人和抄送人仅保留正数并去重，审批人至少一名；若配置条件，则规范化条件字段与运算符，
    /// 运算符必须在白名单内、比较值不能为空、in 运算符目标值必须是 JSON 数组；最后当 validateUsers 为 true 时
    /// 一次性校验所有审批人与抄送人都是未删除且启用的有效用户，否则抛业务异常。返回规范化后的节点列表。
    /// </summary>
    private async Task<List<ApprovalNode>> ParseAndValidateNodesAsync(string nodesJson, bool validateUsers = true)
    {
        if (string.IsNullOrWhiteSpace(nodesJson)) throw new BusinessException("流程节点不能为空");
        List<ApprovalNode>? nodes;
        try
        {
            nodes = JsonSerializer.Deserialize<List<ApprovalNode>>(nodesJson, JsonOptions);
        }
        catch (JsonException)
        {
            throw new BusinessException("流程节点 JSON 格式不正确");
        }

        if (nodes is null || nodes.Count == 0) throw new BusinessException("至少需要配置一个审批节点");
        if (nodes.Count > 20) throw new BusinessException("审批节点数量不能超过 20");
        var allUserIds = new HashSet<long>();
        foreach (var node in nodes)
        {
            node.Name = (node.Name ?? string.Empty).Trim();
            if (node.Name.Length == 0) throw new BusinessException("审批节点名称不能为空");
            if (node.Name.Length > 128) throw new BusinessException("审批节点名称长度不能超过 128");
            var mode = (node.Mode ?? "any").Trim().ToLowerInvariant();
            if (mode is not ("any" or "all" or "ratio")) throw new BusinessException($"审批节点 {node.Name} 的签核方式仅支持 any、all 或 ratio");
            node.Mode = mode;
            if (mode == "ratio")
            {
                node.ApproveRatio ??= 0.6;
                if (node.ApproveRatio <= 0 || node.ApproveRatio > 1) throw new BusinessException($"审批节点 {node.Name} 的通过比例必须在 0 到 1 之间");
                node.ApproveRatio = Math.Round(node.ApproveRatio.Value, 4);
            }
            else
            {
                // 非比例节点统一清空比例，避免残留配置影响后续语义。
                node.ApproveRatio = null;
            }

            node.Approvers = (node.Approvers ?? []).Where(x => x > 0).Distinct().ToList();
            node.Cc = (node.Cc ?? []).Where(x => x > 0).Distinct().ToList();
            if (node.Approvers.Count == 0) throw new BusinessException($"审批节点 {node.Name} 至少需要一名审批人");
            node.TimeoutAction = string.IsNullOrWhiteSpace(node.TimeoutAction) ? "none" : node.TimeoutAction.Trim().ToLowerInvariant();
            if (node.TimeoutAction is not ("none" or "remind" or "auto_approve" or "auto_reject"))
                throw new BusinessException($"审批节点 {node.Name} 的超时处理动作仅支持 none、remind、auto_approve 或 auto_reject");
            if (node.TimeoutAction == "none")
            {
                node.TimeoutHours = null;
            }
            else
            {
                if (node.TimeoutHours is null || node.TimeoutHours <= 0 || node.TimeoutHours > 720)
                    throw new BusinessException($"审批节点 {node.Name} 启用超时处理时，超时小时数必须大于 0 且不超过 720");
                node.TimeoutHours = Math.Round(node.TimeoutHours.Value, 4);
            }

            var seenFields = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var normalizedPermissions = new List<GraphFieldPermissionModel>();
            foreach (var item in node.FieldPermissions ?? [])
            {
                var field = (item.Field ?? string.Empty).Trim();
                if (field.Length == 0) continue;
                var access = string.IsNullOrWhiteSpace(item.Access) ? "readonly" : item.Access.Trim().ToLowerInvariant();
                if (access is not ("hidden" or "readonly"))
                    throw new BusinessException($"审批节点 {node.Name} 的字段权限级别仅支持 hidden 或 readonly");
                if (!seenFields.Add(field)) throw new BusinessException($"审批节点 {node.Name} 的字段权限字段「{field}」重复");
                normalizedPermissions.Add(new GraphFieldPermissionModel { Field = field, Access = access });
            }

            node.FieldPermissions = normalizedPermissions;
            if (node.Condition is not null)
            {
                node.Condition.Field = (node.Condition.Field ?? string.Empty).Trim();
                node.Condition.Operator = (node.Condition.Operator ?? "eq").Trim().ToLowerInvariant();
                if (node.Condition.Field.Length == 0) throw new BusinessException($"审批节点 {node.Name} 的条件字段不能为空");
                if (!ConditionOperators.Contains(node.Condition.Operator))
                    throw new BusinessException($"审批节点 {node.Name} 的条件运算符不支持：{node.Condition.Operator}");
                if (node.Condition.Value is null || node.Condition.Value.Value.ValueKind == JsonValueKind.Undefined)
                    throw new BusinessException($"审批节点 {node.Name} 的条件比较值不能为空");
                if (node.Condition.Operator == "in" && node.Condition.Value.Value.ValueKind != JsonValueKind.Array)
                    throw new BusinessException($"审批节点 {node.Name} 的 in 条件比较值必须是数组");
            }

            node.NoApproverPolicy = string.IsNullOrWhiteSpace(node.NoApproverPolicy) ? "auto_approve" : node.NoApproverPolicy.Trim().ToLowerInvariant();
            if (node.NoApproverPolicy is not ("auto_approve" or "assign_user"))
                throw new BusinessException($"审批节点 {node.Name} 的无审批人策略仅支持 auto_approve 或 assign_user");
            if (node.NoApproverPolicy == "assign_user")
            {
                if (node.NoApproverUserId is null || node.NoApproverUserId <= 0)
                    throw new BusinessException($"审批节点 {node.Name} 的无审批人策略为指定人处理时必须选择兜底审批人");
                allUserIds.Add(node.NoApproverUserId.Value);
            }
            else
            {
                node.NoApproverUserId = null;
            }

            foreach (var id in node.Approvers.Concat(node.Cc)) allUserIds.Add(id);
            if (node.NoApproverUserId.HasValue) allUserIds.Add(node.NoApproverUserId.Value);
        }

        // 流程保存时严格校验所有审批人/抄送人有效；审批处理时允许跳过该检查，避免历史用户禁用后阻断在途流程。
        if (validateUsers && allUserIds.Count > 0)
        {
            var validCount = await _db.Queryable<SysUser>()
                .ClearFilter()
                .Where(x => allUserIds.Contains(x.Id) && !x.IsDeleted && x.Status == 1
                    && (x.TenantId == TenantContext.CurrentTenantId || x.IsSuperAdmin))
                .CountAsync();
            if (validCount != allUserIds.Count) throw new BusinessException("流程节点中存在不存在或已禁用的用户");
        }

        return nodes;
    }

    /// <summary>
    /// 规范化申请变量 JSON：空或空白输入返回 null；否则校验必须是合法 JSON 且根节点为对象，
    /// 并按统一 Web 命名选项重新序列化，保证条件求值时变量格式一致；语法错误或非对象抛出业务异常。
    /// </summary>
    private static string? NormalizeVariablesJson(string? variablesJson)
    {
        if (string.IsNullOrWhiteSpace(variablesJson)) return null;
        try
        {
            using var doc = JsonDocument.Parse(variablesJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) throw new BusinessException("申请变量必须是 JSON 对象");
            return JsonSerializer.Serialize(doc.RootElement, JsonOptions);
        }
        catch (JsonException)
        {
            throw new BusinessException("申请变量 JSON 格式不正确");
        }
    }

    /// <summary>
    /// 将申请变量 JSON 解析为忽略大小写的字段字典用于条件判定：空值、非对象或历史损坏 JSON
    /// 都返回空字典（按无变量处理，不抛异常）；对象属性值通过 Clone 脱离 JsonDocument 生命周期后存入字典。
    /// </summary>
    private static Dictionary<string, JsonElement> ParseVariables(string? variablesJson)
    {
        var map = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(variablesJson)) return map;
        try
        {
            using var doc = JsonDocument.Parse(variablesJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return map;
            foreach (var property in doc.RootElement.EnumerateObject()) map[property.Name] = property.Value.Clone();
        }
        catch (JsonException)
        {
            // 历史数据格式异常时按无条件处理。
        }

        return map;
    }

    /// <summary>
    /// 判断节点条件是否满足：未配置条件或字段为空视为无条件直接通过；申请变量中缺少条件字段或未配置比较值时
    /// 返回 false；否则按运算符执行比较——eq/ne 使用 CompareEqual，gt/gte/lt/lte 仅在双方可转十进制时比较数值，
    /// contains 对字符串做忽略大小写包含判断或对数组做成员匹配，in 要求目标值为数组且实际值等于任一元素；
    /// 不支持的运算符返回 false，防止未知条件错误放行。
    /// </summary>
    private static bool IsConditionSatisfied(ApprovalCondition? condition, Dictionary<string, JsonElement> variables)
    {
        if (condition is null || string.IsNullOrWhiteSpace(condition.Field)) return true;
        if (!variables.TryGetValue(condition.Field, out var actual)) return false;
        if (condition.Value is null) return false;
        var expected = condition.Value.Value;
        return condition.Operator switch
        {
            "eq" => CompareEqual(actual, expected),
            "ne" => !CompareEqual(actual, expected),
            "gt" => CompareDecimal(actual, expected, out var a1, out var b1) && a1 > b1,
            "gte" => CompareDecimal(actual, expected, out var a2, out var b2) && a2 >= b2,
            "lt" => CompareDecimal(actual, expected, out var a3, out var b3) && a3 < b3,
            "lte" => CompareDecimal(actual, expected, out var a4, out var b4) && a4 <= b4,
            "contains" => Contains(actual, expected),
            "in" => expected.ValueKind == JsonValueKind.Array && expected.EnumerateArray().Any(item => CompareEqual(actual, item)),
            _ => false
        };
    }

    /// <summary>
    /// 比较两个 JSON 标量是否相等：双方均为数字时按十进制数值比较（避免 1 与 1.0 误判不等）；
    /// 任一方为布尔值时将双方原始文本去掉外层引号后忽略大小写比较（支持 "true"/true 语义匹配）；
    /// 其余情况转为 ScalarText 文本后做区分大小写的相等比较。
    /// </summary>
    private static bool CompareEqual(JsonElement left, JsonElement right)
    {
        if (left.ValueKind == JsonValueKind.Number && right.ValueKind == JsonValueKind.Number)
            return left.GetDecimal() == right.GetDecimal();
        if (left.ValueKind == JsonValueKind.True || left.ValueKind == JsonValueKind.False || right.ValueKind is JsonValueKind.True or JsonValueKind.False)
            return left.GetRawText().Trim('"').Equals(right.GetRawText().Trim('"'), StringComparison.OrdinalIgnoreCase);
        return ScalarText(left) == ScalarText(right);
    }

    /// <summary>
    /// 将两个 JSON 标量都尝试解析为十进制数并输出到 out 参数：两者都成功转换时返回 true，
    /// 任一无法转换时返回 false，供数值比较类运算符在比较前统一校验。
    /// </summary>
    private static bool CompareDecimal(JsonElement left, JsonElement right, out decimal a, out decimal b)
    {
        a = 0; b = 0;
        return TryDecimal(left, out a) && TryDecimal(right, out b);
    }

    /// <summary>
    /// 尝试将 JSON 元素转换为十进制数：JSON 数字直接 TryGetDecimal，字符串则用 decimal.TryParse 解析；
    /// 其他类型或解析失败返回 false 并将输出值置为 0。
    /// </summary>
    private static bool TryDecimal(JsonElement element, out decimal value)
    {
        value = 0;
        if (element.ValueKind == JsonValueKind.Number) return element.TryGetDecimal(out value);
        return element.ValueKind == JsonValueKind.String && decimal.TryParse(element.GetString(), out value);
    }

    /// <summary>
    /// 将 JSON 标量转为统一文本表示：字符串取其内容，数字取原始文本，true/false 输出小写布尔字面量，
    /// 其他类型（如对象、数组、null）返回原始 JSON 文本，供文本比较和包含判断使用。
    /// </summary>
    private static string ScalarText(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.String => element.GetString() ?? string.Empty,
        JsonValueKind.Number => element.GetRawText(),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        _ => element.GetRawText()
    };

    /// <summary>
    /// 判断实际值是否包含期望值：实际值为字符串时，将期望值转为文本后执行忽略大小写的子串包含判断；
    /// 实际值为数组时，判断是否存在任一元素与期望值满足 CompareEqual；其他类型返回 false。
    /// </summary>
    private static bool Contains(JsonElement actual, JsonElement expected)
    {
        if (actual.ValueKind == JsonValueKind.String)
            return actual.GetString()?.Contains(ScalarText(expected), StringComparison.OrdinalIgnoreCase) == true;
        if (actual.ValueKind == JsonValueKind.Array)
            return actual.EnumerateArray().Any(item => CompareEqual(item, expected));
        return false;
    }

    /// <summary>
    /// 按主键查找未删除的审批流程实体，供流程 CRUD 与发起申请复用；不存在或已删除时抛出 404 业务异常。
    /// </summary>
    private async Task<SysApprovalFlow> FindFlowAsync(long id)
        => await _db.Queryable<SysApprovalFlow>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync()
            ?? throw new BusinessException("审批流程不存在", 404);

    /// <summary>
    /// 将审批任务实体列表批量转换为 DTO：先按任务涉及的实例 ID 去重查询审批实例，
    /// 再为每个任务补充实例标题、流程名称、申请人姓名和实例状态；若关联实例缺失则对应字段回退为空字符串或 0。
    /// </summary>
    private async Task<List<ApprovalTaskDto>> ToTaskDtosAsync(List<SysApprovalTask> tasks)
    {
        if (tasks.Count == 0) return [];
        var instanceIds = tasks.Select(x => x.InstanceId).Distinct().ToList();
        var instances = await _db.Queryable<SysApprovalInstance>()
            .Where(x => instanceIds.Contains(x.Id))
            .ToListAsync();
        var map = instances.ToDictionary(x => x.Id);
        var dtos = tasks.Select(t =>
        {
            map.TryGetValue(t.InstanceId, out var ins);
            return new ApprovalTaskDto
            {
                Id = t.Id,
                InstanceId = t.InstanceId,
                NodeIndex = t.NodeIndex,
                NodeName = t.NodeName,
                AssigneeId = t.AssigneeId,
                AssigneeName = t.AssigneeName,
                Status = t.Status,
                Mode = t.Mode,
                Comment = t.Comment,
                HandleTime = t.HandleTime,
                CreateTime = t.CreateTime,
                InstanceTitle = ins?.Title ?? string.Empty,
                FlowName = ins?.FlowName ?? string.Empty,
                ApplicantName = ins?.ApplicantName ?? string.Empty,
                InstanceStatus = ins?.Status ?? 0,
                BizType = ins?.BizType,
                BizId = ins?.BizId,
                Deadline = t.Deadline,
                TimeoutAction = t.TimeoutAction,
                DelegateFromId = t.DelegateFromId,
                DelegateFromName = t.DelegateFromName,
                Priority = ins?.Priority ?? 0
            };
        }).ToList();
        await FillTaskExtrasAsync(dtos, map);
        return dtos;
    }

    /// <summary>
    /// 将审批流程实体映射为对外 DTO，返回名称、编码、说明、节点 JSON、状态和创建/更新时间。
    /// </summary>
    private static ApprovalFlowDto ToFlowDto(SysApprovalFlow x) => new()
    {
        Id = x.Id,
        Name = x.Name,
        Code = x.Code,
        Description = x.Description,
        NodesJson = x.NodesJson,
        GraphJson = string.IsNullOrWhiteSpace(x.GraphJson) ? "{}" : x.GraphJson!,
        VariableDefsJson = ResolveFlowVariableDefsJson(x),
        Status = x.Status,
        CategoryId = x.CategoryId,
        FormType = string.IsNullOrWhiteSpace(x.FormType) ? "blank" : x.FormType,
        FormId = x.FormId,
        VersionNo = x.VersionNo,
        HasUnpublishedChanges = x.HasUnpublishedChanges,
        PublishState = x.VersionNo <= 0 ? 0 : (x.HasUnpublishedChanges == 1 ? 2 : 1),
        CreateBy = x.CreateBy,
        CreateTime = x.CreateTime,
        UpdateTime = x.UpdateTime
    };

    /// <summary>
    /// 将审批实例实体映射为对外 DTO，返回流程信息、申请标题与内容、变量 JSON、状态、当前节点、
    /// 申请人身份及创建/更新时间。
    /// </summary>
    private static ApprovalInstanceDto ToInstanceDto(SysApprovalInstance x) => new()
    {
        Id = x.Id,
        FlowId = x.FlowId,
        FlowName = x.FlowName,
        Title = x.Title,
        Content = x.Content,
        VariablesJson = x.VariablesJson,
        Status = x.Status,
        FlowVersionNo = x.FlowVersionNo,
        CurrentNode = x.CurrentNode,
        ApplicantId = x.ApplicantId,
        ApplicantName = x.ApplicantName,
        CreateTime = x.CreateTime,
        UpdateTime = x.UpdateTime,
        BizType = x.BizType,
        BizId = x.BizId,
        Priority = x.Priority
    };

    /// <summary>
    /// 将审批流转记录实体映射为对外 DTO，返回所属实例、节点、操作人、动作类型（submit/approve/reject/
    /// transfer/add_sign/withdraw/skip 等）、意见和动作时间，用于审批详情时间线展示。
    /// </summary>
    private static ApprovalRecordDto ToRecordDto(SysApprovalRecord x) => new()
    {
        Id = x.Id,
        InstanceId = x.InstanceId,
        NodeIndex = x.NodeIndex,
        NodeName = x.NodeName,
        OperatorId = x.OperatorId,
        OperatorName = x.OperatorName,
        Action = x.Action,
        Comment = x.Comment,
        ActionTime = x.ActionTime
    };
}
