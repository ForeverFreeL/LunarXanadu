// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/ApprovalService.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.Text.Json;
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

/// <summary>
/// ApprovalService：应用服务/处理器（src/backend/LunarXanadu.Application/Services/ApprovalService.cs）
/// </summary>
public class ApprovalService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly HashSet<string> ConditionOperators = ["eq", "ne", "gt", "gte", "lt", "lte", "contains", "in"];

    private readonly ISqlSugarClient _db;
    private readonly IRealtimeNotifier _notifier;

    /// <summary>
    /// 构造函数：初始化 ApprovalService 实例及其依赖
    /// </summary>
    public ApprovalService(ISqlSugarClient db, IRealtimeNotifier notifier)
    {
        _db = db;
        _notifier = notifier;
    }

    /// <summary>
    /// ApprovalNode：类型定义（src/backend/LunarXanadu.Application/Services/ApprovalService.cs）
    /// </summary>
    private sealed class ApprovalNode
    {
        /// <summary>
        /// Name 属性：名称
        /// </summary>
        public string Name { get; set; } = string.Empty;
        /// <summary>
        /// Mode 属性：模式
        /// </summary>
        public string Mode { get; set; } = "any";
        /// <summary>
        /// ApproveRatio 属性：ApproveRatio
        /// </summary>
        public double? ApproveRatio { get; set; }
        /// <summary>
        /// Approvers 属性：Approvers
        /// </summary>
        public List<long> Approvers { get; set; } = [];
        /// <summary>
        /// Cc 属性：Cc
        /// </summary>
        public List<long> Cc { get; set; } = [];
        /// <summary>
        /// Condition 属性：Condition
        /// </summary>
        public ApprovalCondition? Condition { get; set; }
    }

    /// <summary>
    /// ApprovalCondition：类型定义（src/backend/LunarXanadu.Application/Services/ApprovalService.cs）
    /// </summary>
    private sealed class ApprovalCondition
    {
        /// <summary>
        /// Field 属性：字段
        /// </summary>
        public string Field { get; set; } = string.Empty;
        /// <summary>
        /// Operator 属性：Operator
        /// </summary>
        public string Operator { get; set; } = "eq";
        /// <summary>
        /// Value 属性：值
        /// </summary>
        public JsonElement? Value { get; set; }
    }

    /// <summary>
    /// 获取 Flows 分页（ApprovalCondition.GetFlowsPageAsync）
    /// </summary>
    public async Task<PageResult<ApprovalFlowDto>> GetFlowsPageAsync(ApprovalFlowQuery query)
    {
        var keyword = query.Keyword?.Trim();
        RefAsync<int> total = 0;
        var list = await _db.Queryable<SysApprovalFlow>()
            .Where(x => !x.IsDeleted)
            .WhereIF(query.Status.HasValue, x => x.Status == query.Status!.Value)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x =>
                x.Name.Contains(keyword!) || x.Code.Contains(keyword!) ||
                (x.Description != null && x.Description.Contains(keyword!)))
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);
        return new PageResult<ApprovalFlowDto>
        {
            Items = list.Select(ToFlowDto).ToList(),
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

    /// <summary>
    /// 获取已启用 Flows（ApprovalCondition.GetEnabledFlowsAsync）
    /// </summary>
    public async Task<List<ApprovalFlowDto>> GetEnabledFlowsAsync()
    {
        var list = await _db.Queryable<SysApprovalFlow>()
            .Where(x => !x.IsDeleted && x.Status == 1)
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToListAsync();
        return list.Select(ToFlowDto).ToList();
    }

    /// <summary>
    /// 获取流程（ApprovalCondition.GetFlowAsync）
    /// </summary>
    public async Task<ApprovalFlowDto> GetFlowAsync(long id) => ToFlowDto(await FindFlowAsync(id));

    /// <summary>
    /// 创建流程（ApprovalCondition.CreateFlowAsync）
    /// </summary>
    public async Task<long> CreateFlowAsync(SaveApprovalFlowRequest request, string account)
    {
        var code = request.Code.Trim();
        if (await _db.Queryable<SysApprovalFlow>().AnyAsync(x => x.Code == code && !x.IsDeleted))
            throw new BusinessException("流程编码已存在");
        var nodes = await ParseAndValidateNodesAsync(request.NodesJson);
        var entity = new SysApprovalFlow
        {
            Name = request.Name.Trim(),
            Code = code,
            Description = request.Description?.Trim(),
            NodesJson = JsonSerializer.Serialize(nodes, JsonOptions),
            Status = request.Status,
            CreateBy = account,
            CreateTime = DateTime.Now
        };
        entity.Id = await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
        return entity.Id;
    }

    /// <summary>
    /// 更新流程（ApprovalCondition.UpdateFlowAsync）
    /// </summary>
    public async Task UpdateFlowAsync(long id, SaveApprovalFlowRequest request, string account)
    {
        var entity = await FindFlowAsync(id);
        var code = request.Code.Trim();
        if (await _db.Queryable<SysApprovalFlow>().AnyAsync(x => x.Code == code && x.Id != id && !x.IsDeleted))
            throw new BusinessException("流程编码已存在");
        var nodes = await ParseAndValidateNodesAsync(request.NodesJson);
        entity.Name = request.Name.Trim();
        entity.Code = code;
        entity.Description = request.Description?.Trim();
        entity.NodesJson = JsonSerializer.Serialize(nodes, JsonOptions);
        entity.Status = request.Status;
        entity.UpdateBy = account;
        entity.UpdateTime = DateTime.Now;
        await _db.Updateable(entity).ExecuteCommandAsync();
    }

    /// <summary>
    /// 删除流程（ApprovalCondition.DeleteFlowAsync）
    /// </summary>
    public async Task DeleteFlowAsync(long id, string account)
    {
        _ = await FindFlowAsync(id);
        await _db.Updateable<SysApprovalFlow>()
            .SetColumns(x => new SysApprovalFlow { IsDeleted = true, UpdateBy = account, UpdateTime = DateTime.Now })
            .Where(x => x.Id == id && !x.IsDeleted)
            .ExecuteCommandAsync();
    }

    /// <summary>
    /// 启动（ApprovalCondition.StartAsync）
    /// </summary>
    public async Task<ApprovalInstanceDto> StartAsync(StartApprovalRequest request, long userId, string account, string userName)
    {
        var flow = await FindFlowAsync(request.FlowId);
        if (flow.Status != 1) throw new BusinessException("流程已停用，无法发起申请");
        var nodes = await ParseAndValidateNodesAsync(flow.NodesJson);
        var variablesJson = NormalizeVariablesJson(request.VariablesJson);
        var now = DateTime.Now;
        var instance = new SysApprovalInstance
        {
            FlowId = flow.Id,
            FlowName = flow.Name,
            Title = request.Title.Trim(),
            Content = request.Content?.Trim(),
            VariablesJson = variablesJson,
            Status = 0,
            CurrentNode = 0,
            ApplicantId = userId,
            ApplicantName = string.IsNullOrWhiteSpace(userName) ? account : userName,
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
                instance.CurrentNode = pendingNodeIndex;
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
            }

            await _db.Ado.CommitTranAsync();
        }
        catch
        {
            await _db.Ado.RollbackTranAsync();
            throw;
        }

        if (pendingNodeIndex >= 0)
        {
            await NotifyPendingAsync(instance.Id, "approval-todo", $"[审批待办] {instance.Title}", $"流程：{flow.Name}，申请人：{instance.ApplicantName}");
            await NotifyCcAsync(instance, nodes[pendingNodeIndex], account, now);
        }
        else
        {
            await NotifyUserAsync(instance.ApplicantId, $"[审批通过] {instance.Title}", $"流程：{flow.Name}，无满足条件的审批节点，自动通过", instance.Id, account, now);
        }

        return ToInstanceDto(instance);
    }

    /// <summary>
    /// 获取 My Instances（ApprovalCondition.GetMyInstancesAsync）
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
        return new PageResult<ApprovalInstanceDto>
        {
            Items = list.Select(ToInstanceDto).ToList(),
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

    /// <summary>
    /// 获取 My 待处理任务（ApprovalCondition.GetMyPendingTasksAsync）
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
    /// 获取详情数据（ApprovalCondition.GetDetailAsync）
    /// </summary>
    public async Task<ApprovalDetailDto> GetDetailAsync(long id, long userId, bool isSuperAdmin)
    {
        var instance = await _db.Queryable<SysApprovalInstance>()
            .Where(x => x.Id == id && !x.IsDeleted)
            .FirstAsync() ?? throw new BusinessException("审批申请不存在", 404);
        if (!isSuperAdmin && instance.ApplicantId != userId)
        {
            var hasTask = await _db.Queryable<SysApprovalTask>()
                .AnyAsync(x => x.InstanceId == id && x.AssigneeId == userId && !x.IsDeleted);
            if (!hasTask) throw new BusinessException("无权查看该审批申请", 403);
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
        return new ApprovalDetailDto
        {
            Instance = ToInstanceDto(instance),
            Tasks = await ToTaskDtosAsync(tasks),
            Records = records.Select(ToRecordDto).ToList()
        };
    }

    /// <summary>
    /// 处理（ApprovalCondition.HandleAsync）
    /// </summary>
    public async Task<ApprovalDetailDto> HandleAsync(long taskId, long userId, string account, string userName, HandleApprovalRequest request)
    {
        var task = await _db.Queryable<SysApprovalTask>()
            .Where(x => x.Id == taskId && !x.IsDeleted)
            .FirstAsync() ?? throw new BusinessException("审批任务不存在", 404);
        if (task.AssigneeId != userId) throw new BusinessException("只能处理自己的审批任务", 403);
        if (task.Status != 0) throw new BusinessException("审批任务已处理");
        var instance = await _db.Queryable<SysApprovalInstance>()
            .Where(x => x.Id == task.InstanceId && !x.IsDeleted)
            .FirstAsync() ?? throw new BusinessException("审批申请不存在", 404);
        if (instance.Status != 0) throw new BusinessException("审批申请已结束");
        var flow = await _db.Queryable<SysApprovalFlow>()
            .Where(x => x.Id == instance.FlowId && !x.IsDeleted)
            .FirstAsync() ?? throw new BusinessException("审批流程不存在");
        var nodes = await ParseAndValidateNodesAsync(flow.NodesJson, validateUsers: false);
        if (task.NodeIndex < 0 || task.NodeIndex >= nodes.Count) throw new BusinessException("审批流程节点配置异常");
        var node = nodes[task.NodeIndex];
        var now = DateTime.Now;
        var operatorName = string.IsNullOrWhiteSpace(userName) ? account : userName;
        var comment = request.Comment?.Trim();
        var nextNodeIndex = -1;
        var finalStatus = 0;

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
                OperatorId = userId,
                OperatorName = operatorName,
                Action = request.Approved ? "approve" : "reject",
                Comment = comment,
                ActionTime = now,
                CreateBy = account,
                CreateTime = now
            }).ExecuteCommandAsync();

            var nodeProgress = await GetNodeProgressAsync(instance.Id, task.NodeIndex, node);
            if (!request.Approved)
            {
                var rejectNow = true;
                if (node.Mode == "ratio")
                {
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
            else
            {
                var advance = node.Mode switch
                {
                    "any" => true,
                    "ratio" => nodeProgress.Approved >= nodeProgress.Required,
                    _ => nodeProgress.Pending == 0
                };
                if (advance)
                {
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
            await NotifyUserAsync(instance.ApplicantId, $"[审批通过] {instance.Title}", $"流程：{instance.FlowName}，审批人：{operatorName}", instance.Id, account, now);
        }
        else if (finalStatus == 2)
        {
            await NotifyUserAsync(instance.ApplicantId, $"[审批驳回] {instance.Title}", $"流程：{instance.FlowName}，审批人：{operatorName}，意见：{comment ?? "无"}", instance.Id, account, now);
        }
        else if (nextNodeIndex >= 0)
        {
            var nextNode = nodes[nextNodeIndex];
            await NotifyPendingAsync(instance.Id, "approval-todo", $"[审批待办] {instance.Title}", $"流程：{instance.FlowName}，当前节点：{nextNode.Name}");
            await NotifyCcAsync(instance, nextNode, account, now);
        }

        return await GetDetailAsync(instance.Id, userId, true);
    }

    /// <summary>
    /// 处理 TransferAsync 相关业务逻辑（ApprovalCondition.TransferAsync）
    /// </summary>
    public async Task TransferAsync(long taskId, long userId, string account, string userName, TransferTaskRequest request)
    {
        var task = await FindPendingOwnTaskAsync(taskId, userId);
        if (request.UserId == userId) throw new BusinessException("不能转交给自己");
        var instance = await FindActiveInstanceAsync(task.InstanceId);
        var target = await FindValidUserAsync(request.UserId);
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
        await NotifyUserAsync(task.AssigneeId, $"[审批待办] {instance.Title}", $"流程：{instance.FlowName}，节点：{task.NodeName}（由 {operatorName} 转交）", instance.Id, account, now, "approval-todo");
    }

    /// <summary>
    /// 新增签名（ApprovalCondition.AddSignAsync）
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
        await NotifyUserAsync(target.Id, $"[审批待办] {instance.Title}", $"流程：{instance.FlowName}，节点：{task.NodeName}（{operatorName} 加签）", instance.Id, account, now, "approval-todo");
    }

    /// <summary>
    /// 处理 WithdrawAsync 相关业务逻辑（ApprovalCondition.WithdrawAsync）
    /// </summary>
    public async Task WithdrawAsync(long id, long userId, string account)
    {
        var instance = await _db.Queryable<SysApprovalInstance>()
            .Where(x => x.Id == id && !x.IsDeleted)
            .FirstAsync() ?? throw new BusinessException("审批申请不存在", 404);
        if (instance.ApplicantId != userId) throw new BusinessException("只能撤回自己的申请", 403);
        if (instance.Status != 0) throw new BusinessException("当前状态不可撤回");
        var now = DateTime.Now;
        await _db.Ado.BeginTranAsync();
        try
        {
            await ClosePendingTasksAsync(instance.Id, null, account, now);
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
    }

    /// <summary>
    /// 查找待处理 Own 任务（ApprovalCondition.FindPendingOwnTaskAsync）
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
    /// 查找激活状态实例（ApprovalCondition.FindActiveInstanceAsync）
    /// </summary>
    private async Task<SysApprovalInstance> FindActiveInstanceAsync(long instanceId)
    {
        var instance = await _db.Queryable<SysApprovalInstance>()
            .Where(x => x.Id == instanceId && !x.IsDeleted)
            .FirstAsync() ?? throw new BusinessException("审批申请不存在", 404);
        if (instance.Status != 0) throw new BusinessException("审批申请已结束");
        return instance;
    }

    /// <summary>
    /// 查找 Valid 用户（ApprovalCondition.FindValidUserAsync）
    /// </summary>
    private async Task<SysUser> FindValidUserAsync(long userId)
    {
        var user = await _db.Queryable<SysUser>()
            .Where(x => x.Id == userId && !x.IsDeleted && x.Status == 1)
            .FirstAsync();
        if (user is null) throw new BusinessException("目标用户不存在或已被禁用");
        return user;
    }

    private async Task<(int Total, int Approved, int Pending, int Required)> GetNodeProgressAsync(long instanceId, int nodeIndex, ApprovalNode node)
    {
        var tasks = await _db.Queryable<SysApprovalTask>()
            .Where(x => x.InstanceId == instanceId && x.NodeIndex == nodeIndex && !x.IsDeleted && x.Status != 3)
            .ToListAsync();
        var total = tasks.Count;
        var approved = tasks.Count(x => x.Status == 1);
        var pending = tasks.Count(x => x.Status == 0);
        var required = node.Mode == "ratio"
            ? Math.Max(1, (int)Math.Ceiling(total * (node.ApproveRatio ?? 0.6)))
            : node.Mode == "all" ? total : 1;
        return (total, approved, pending, required);
    }

    /// <summary>
    /// 查找 Next Executable 节点（ApprovalCondition.FindNextExecutableNodeAsync）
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
                await CreateNodeWorkAsync(instance, index, node, account, now);
                return index;
            }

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
    /// 创建节点 Work（ApprovalCondition.CreateNodeWorkAsync）
    /// </summary>
    private async Task CreateNodeWorkAsync(SysApprovalInstance instance, int nodeIndex, ApprovalNode node, string account, DateTime now)
    {
        var userIds = node.Approvers.Concat(node.Cc).Distinct().ToList();
        var users = await _db.Queryable<SysUser>()
            .Where(x => userIds.Contains(x.Id) && !x.IsDeleted)
            .Select(x => new { x.Id, x.Account, x.Name })
            .ToListAsync();
        var userMap = users.ToDictionary(x => x.Id);
        var tasks = new List<SysApprovalTask>();
        foreach (var approverId in node.Approvers.Distinct())
        {
            if (!userMap.TryGetValue(approverId, out var user)) continue;
            tasks.Add(new SysApprovalTask
            {
                InstanceId = instance.Id,
                NodeIndex = nodeIndex,
                NodeName = node.Name,
                AssigneeId = approverId,
                AssigneeName = string.IsNullOrWhiteSpace(user.Name) ? user.Account : user.Name,
                Status = 0,
                Mode = node.Mode,
                CreateBy = account,
                CreateTime = now
            });
        }

        if (tasks.Count == 0) throw new BusinessException($"审批节点 {node.Name} 没有有效的审批人");
        await _db.Insertable(tasks).ExecuteCommandAsync();
    }

    /// <summary>
    /// 通知 Cc（ApprovalCondition.NotifyCcAsync）
    /// </summary>
    private async Task NotifyCcAsync(SysApprovalInstance instance, ApprovalNode node, string account, DateTime now)
    {
        foreach (var ccId in node.Cc.Distinct())
        {
            if (ccId == instance.ApplicantId) continue;
            await NotifyUserAsync(ccId, $"[审批抄送] {instance.Title}", $"流程：{instance.FlowName}，节点：{node.Name}，申请人：{instance.ApplicantName}", instance.Id, account, now);
        }
    }

    /// <summary>
    /// 关闭待处理任务（ApprovalCondition.ClosePendingTasksAsync）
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
    /// 通知待处理（ApprovalCondition.NotifyPendingAsync）
    /// </summary>
    private async Task NotifyPendingAsync(long instanceId, string sourceType, string title, string content)
    {
        var tasks = await _db.Queryable<SysApprovalTask>()
            .Where(x => x.InstanceId == instanceId && x.Status == 0 && !x.IsDeleted)
            .ToListAsync();
        foreach (var assigneeId in tasks.Select(x => x.AssigneeId).Distinct())
        {
            await NotifyUserAsync(assigneeId, title, content, instanceId, "system", DateTime.Now, sourceType);
        }
    }

    /// <summary>
    /// 通知用户（ApprovalCondition.NotifyUserAsync）
    /// </summary>
    private async Task NotifyUserAsync(long receiverId, string title, string content, long sourceId, string account, DateTime now, string sourceType = "approval")
    {
        if (receiverId <= 0) return;
        var exists = await _db.Queryable<SysUser>().AnyAsync(x => x.Id == receiverId && !x.IsDeleted && x.Status == 1);
        if (!exists) return;
        var message = new SysMessage
        {
            Title = title.Length > 128 ? title[..128] : title,
            Content = content.Length > 2000 ? content[..2000] : content,
            Type = 1,
            ReceiverId = receiverId,
            IsRead = false,
            SourceType = sourceType,
            SourceId = sourceId,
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

    /// <summary>
    /// 解析 And 校验 Nodes（ApprovalCondition.ParseAndValidateNodesAsync）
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
                node.ApproveRatio = null;
            }

            node.Approvers = (node.Approvers ?? []).Where(x => x > 0).Distinct().ToList();
            node.Cc = (node.Cc ?? []).Where(x => x > 0).Distinct().ToList();
            if (node.Approvers.Count == 0) throw new BusinessException($"审批节点 {node.Name} 至少需要一名审批人");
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

            foreach (var id in node.Approvers.Concat(node.Cc)) allUserIds.Add(id);
        }

        if (validateUsers && allUserIds.Count > 0)
        {
            var validCount = await _db.Queryable<SysUser>()
                .Where(x => allUserIds.Contains(x.Id) && !x.IsDeleted && x.Status == 1)
                .CountAsync();
            if (validCount != allUserIds.Count) throw new BusinessException("流程节点中存在不存在或已禁用的用户");
        }

        return nodes;
    }

    /// <summary>
    /// 规范化 Variables json（ApprovalCondition.NormalizeVariablesJson）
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
    /// 解析 Variables（ApprovalCondition.ParseVariables）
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
    /// 处理 IsConditionSatisfied 相关业务逻辑（ApprovalCondition.IsConditionSatisfied）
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
    /// 比较 Equal（ApprovalCondition.CompareEqual）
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
    /// 比较 Decimal（ApprovalCondition.CompareDecimal）
    /// </summary>
    private static bool CompareDecimal(JsonElement left, JsonElement right, out decimal a, out decimal b)
    {
        a = 0; b = 0;
        return TryDecimal(left, out a) && TryDecimal(right, out b);
    }

    /// <summary>
    /// 尝试 Decimal（ApprovalCondition.TryDecimal）
    /// </summary>
    private static bool TryDecimal(JsonElement element, out decimal value)
    {
        value = 0;
        if (element.ValueKind == JsonValueKind.Number) return element.TryGetDecimal(out value);
        return element.ValueKind == JsonValueKind.String && decimal.TryParse(element.GetString(), out value);
    }

    /// <summary>
    /// 处理 ScalarText 相关业务逻辑（ApprovalCondition.ScalarText）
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
    /// 处理 Contains 相关业务逻辑（ApprovalCondition.Contains）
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
    /// 查找流程（ApprovalCondition.FindFlowAsync）
    /// </summary>
    private async Task<SysApprovalFlow> FindFlowAsync(long id)
        => await _db.Queryable<SysApprovalFlow>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync()
            ?? throw new BusinessException("审批流程不存在", 404);

    /// <summary>
    /// 转任务 Dtos（ApprovalCondition.ToTaskDtosAsync）
    /// </summary>
    private async Task<List<ApprovalTaskDto>> ToTaskDtosAsync(List<SysApprovalTask> tasks)
    {
        if (tasks.Count == 0) return [];
        var instanceIds = tasks.Select(x => x.InstanceId).Distinct().ToList();
        var instances = await _db.Queryable<SysApprovalInstance>()
            .Where(x => instanceIds.Contains(x.Id))
            .ToListAsync();
        var map = instances.ToDictionary(x => x.Id);
        return tasks.Select(t =>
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
                InstanceStatus = ins?.Status ?? 0
            };
        }).ToList();
    }

    /// <summary>
    /// 转流程 DTO（ApprovalCondition.ToFlowDto）
    /// </summary>
    private static ApprovalFlowDto ToFlowDto(SysApprovalFlow x) => new()
    {
        Id = x.Id,
        Name = x.Name,
        Code = x.Code,
        Description = x.Description,
        NodesJson = x.NodesJson,
        Status = x.Status,
        CreateBy = x.CreateBy,
        CreateTime = x.CreateTime,
        UpdateTime = x.UpdateTime
    };

    /// <summary>
    /// 转实例 DTO（ApprovalCondition.ToInstanceDto）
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
        CurrentNode = x.CurrentNode,
        ApplicantId = x.ApplicantId,
        ApplicantName = x.ApplicantName,
        CreateTime = x.CreateTime,
        UpdateTime = x.UpdateTime
    };

    /// <summary>
    /// 转记录 DTO（ApprovalCondition.ToRecordDto）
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
