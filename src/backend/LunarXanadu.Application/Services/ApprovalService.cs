using System.Text.Json;
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

public class ApprovalService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly ISqlSugarClient _db;
    private readonly IRealtimeNotifier _notifier;

    public ApprovalService(ISqlSugarClient db, IRealtimeNotifier notifier)
    {
        _db = db;
        _notifier = notifier;
    }

    private sealed class ApprovalNode
    {
        public string Name { get; set; } = string.Empty;
        public string Mode { get; set; } = "any";
        public List<long> Approvers { get; set; } = [];
        public List<long> Cc { get; set; } = [];
    }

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

    public async Task<List<ApprovalFlowDto>> GetEnabledFlowsAsync()
    {
        var list = await _db.Queryable<SysApprovalFlow>()
            .Where(x => !x.IsDeleted && x.Status == 1)
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToListAsync();
        return list.Select(ToFlowDto).ToList();
    }

    public async Task<ApprovalFlowDto> GetFlowAsync(long id) => ToFlowDto(await FindFlowAsync(id));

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

    public async Task DeleteFlowAsync(long id, string account)
    {
        _ = await FindFlowAsync(id);
        await _db.Updateable<SysApprovalFlow>()
            .SetColumns(x => new SysApprovalFlow { IsDeleted = true, UpdateBy = account, UpdateTime = DateTime.Now })
            .Where(x => x.Id == id && !x.IsDeleted)
            .ExecuteCommandAsync();
    }

    public async Task<ApprovalInstanceDto> StartAsync(StartApprovalRequest request, long userId, string account, string userName)
    {
        var flow = await FindFlowAsync(request.FlowId);
        if (flow.Status != 1) throw new BusinessException("流程已停用，无法发起申请");
        var nodes = await ParseAndValidateNodesAsync(flow.NodesJson);
        var now = DateTime.Now;
        var instance = new SysApprovalInstance
        {
            FlowId = flow.Id,
            FlowName = flow.Name,
            Title = request.Title.Trim(),
            Content = request.Content?.Trim(),
            Status = 0,
            CurrentNode = 0,
            ApplicantId = userId,
            ApplicantName = string.IsNullOrWhiteSpace(userName) ? account : userName,
            CreateBy = account,
            CreateTime = now
        };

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
            await CreateNodeWorkAsync(instance, 0, nodes[0], account, now);
            await _db.Ado.CommitTranAsync();
        }
        catch
        {
            await _db.Ado.RollbackTranAsync();
            throw;
        }

        await NotifyPendingAsync(instance.Id, "approval-todo", $"[审批待办] {instance.Title}", $"流程：{flow.Name}，申请人：{instance.ApplicantName}");
        return ToInstanceDto(instance);
    }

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

            if (!request.Approved)
            {
                await ClosePendingTasksAsync(instance.Id, null, account, now);
                instance.Status = 2;
                instance.UpdateBy = account;
                instance.UpdateTime = now;
                await _db.Updateable(instance).ExecuteCommandAsync();
                finalStatus = 2;
            }
            else
            {
                var advance = true;
                if (node.Mode == "any")
                {
                    await ClosePendingTasksAsync(instance.Id, task.NodeIndex, account, now, task.Id);
                }
                else
                {
                    advance = !await _db.Queryable<SysApprovalTask>()
                        .AnyAsync(x => x.InstanceId == instance.Id && x.NodeIndex == task.NodeIndex && x.Status == 0 && !x.IsDeleted);
                }

                if (advance)
                {
                    nextNodeIndex = task.NodeIndex + 1;
                    if (nextNodeIndex >= nodes.Count)
                    {
                        instance.Status = 1;
                        instance.UpdateTime = now;
                        instance.UpdateBy = account;
                        await _db.Updateable(instance).ExecuteCommandAsync();
                        finalStatus = 1;
                    }
                    else
                    {
                        instance.CurrentNode = nextNodeIndex;
                        instance.UpdateTime = now;
                        instance.UpdateBy = account;
                        await _db.Updateable(instance).ExecuteCommandAsync();
                        await CreateNodeWorkAsync(instance, nextNodeIndex, nodes[nextNodeIndex], account, now);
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
            await NotifyPendingAsync(instance.Id, "approval-todo", $"[审批待办] {instance.Title}", $"流程：{instance.FlowName}，当前节点：{nodes[nextNodeIndex].Name}");
        }

        return await GetDetailAsync(instance.Id, userId, true);
    }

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

        foreach (var ccId in node.Cc.Distinct())
        {
            if (!userMap.TryGetValue(ccId, out var ccUser) || ccId == instance.ApplicantId) continue;
            await NotifyUserAsync(ccId, $"[审批抄送] {instance.Title}", $"流程：{instance.FlowName}，节点：{node.Name}，申请人：{instance.ApplicantName}", instance.Id, account, now);
        }
    }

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

    private async Task NotifyPendingAsync(long instanceId, string sourceType, string title, string content)
    {
        var tasks = await _db.Queryable<SysApprovalTask>()
            .Where(x => x.InstanceId == instanceId && x.Status == 0 && !x.IsDeleted)
            .ToListAsync();
        foreach (var task in tasks)
        {
            await NotifyUserAsync(task.AssigneeId, title, content, instanceId, "system", DateTime.Now, sourceType);
        }
    }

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
            node.Mode = string.Equals(node.Mode, "all", StringComparison.OrdinalIgnoreCase) ? "all" : "any";
            node.Approvers = (node.Approvers ?? []).Where(x => x > 0).Distinct().ToList();
            node.Cc = (node.Cc ?? []).Where(x => x > 0).Distinct().ToList();
            if (node.Approvers.Count == 0) throw new BusinessException($"审批节点 {node.Name} 至少需要一名审批人");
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

    private async Task<SysApprovalFlow> FindFlowAsync(long id)
        => await _db.Queryable<SysApprovalFlow>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync()
            ?? throw new BusinessException("审批流程不存在", 404);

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

    private static ApprovalInstanceDto ToInstanceDto(SysApprovalInstance x) => new()
    {
        Id = x.Id,
        FlowId = x.FlowId,
        FlowName = x.FlowName,
        Title = x.Title,
        Content = x.Content,
        Status = x.Status,
        CurrentNode = x.CurrentNode,
        ApplicantId = x.ApplicantId,
        ApplicantName = x.ApplicantName,
        CreateTime = x.CreateTime,
        UpdateTime = x.UpdateTime
    };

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
