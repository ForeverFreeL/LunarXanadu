// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Modules/Workflow/ApprovalService.Product.cs（审批流产品化增强）
// 主要职责：实现审批流程版本发布/历史查看/回滚、流程分类与可见角色范围、实例暂停/恢复/取消/删除、
//           申请人催办、审批评论与附件等产品化能力，以及实例固定版本快照加载等公共辅助方法。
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
    /// 规范化并校验流程扩展元数据：表单类型仅允许 blank/custom/business，缺省按 blank 处理；
    /// 分类主键可选，填写时必须是当前租户下未删除的分类。
    /// </summary>
    /// <param name="categoryId">请求中的分类主键。</param>
    /// <param name="formType">请求中的表单类型文本。</param>
    /// <param name="formId">请求中绑定的在线表单主键。</param>
    /// <returns>规范化后的分类主键、表单类型与绑定表单主键。</returns>
    private async Task<(long? CategoryId, string FormType, long? FormId)> NormalizeFlowMetaAsync(long? categoryId, string? formType, long? formId)
    {
        var normalizedFormType = string.IsNullOrWhiteSpace(formType) ? "blank" : formType.Trim().ToLowerInvariant();
        if (normalizedFormType is not ("blank" or "custom" or "business"))
            throw new BusinessException("流程表单类型仅支持 blank、custom 或 business");
        if (categoryId.HasValue)
        {
            if (categoryId.Value <= 0) throw new BusinessException("流程分类主键不合法");
            var exists = await _db.Queryable<SysApprovalCategory>()
                .AnyAsync(x => x.Id == categoryId.Value && !x.IsDeleted);
            if (!exists) throw new BusinessException("所选流程分类不存在或已删除");
        }

        // 流程绑定表单仅对自定义表单类型生效；绑定时校验在线表单存在且未删除，其他表单类型清空绑定。
        long? normalizedFormId = null;
        if (normalizedFormType == "custom" && formId.HasValue)
        {
            if (formId.Value <= 0) throw new BusinessException("绑定表单主键不合法");
            var formExists = await _db.Queryable<SysFormDef>()
                .AnyAsync(x => x.Id == formId.Value && !x.IsDeleted);
            if (!formExists) throw new BusinessException("所选绑定表单不存在或已删除");
            normalizedFormId = formId.Value;
        }

        return (categoryId, normalizedFormType, normalizedFormId);
    }

    /// <summary>
    /// 对比流程工作副本与版本快照的定义内容是否一致：名称、编码、说明、节点 JSON、图拓扑与申请变量定义全部相同视为一致。
    /// 分类、表单类型与启停状态属于运行控制元数据，不计入版本差异，避免仅切换启停导致误报“有更新未发布”。
    /// </summary>
    /// <param name="flow">流程工作副本。</param>
    /// <param name="version">版本快照。</param>
    /// <returns>内容一致返回 true。</returns>
    private static bool IsFlowContentEqual(SysApprovalFlow flow, SysApprovalFlowVersion version)
        => string.Equals(flow.Name ?? string.Empty, version.Name ?? string.Empty, StringComparison.Ordinal)
           && string.Equals(flow.Code ?? string.Empty, version.Code ?? string.Empty, StringComparison.Ordinal)
           && string.Equals(flow.Description ?? string.Empty, version.Description ?? string.Empty, StringComparison.Ordinal)
           && string.Equals(flow.NodesJson ?? string.Empty, version.NodesJson ?? string.Empty, StringComparison.Ordinal)
           && string.Equals(flow.GraphJson ?? string.Empty, version.GraphJson ?? string.Empty, StringComparison.Ordinal)
           && string.Equals(flow.VariableDefsJson ?? string.Empty, version.VariableDefsJson ?? string.Empty, StringComparison.Ordinal);

    /// <summary>
    /// 在事务上下文中生成新的流程发布版本：将旧版本标记为非当前版本，写入当前流程内容快照并设为当前版本，
    /// 同时回写流程的当前版本号与“无未发布修改”标记。调用方负责事务边界。
    /// </summary>
    /// <param name="flow">已持久化的流程实体。</param>
    /// <param name="changeNote">发布说明。</param>
    /// <param name="account">发布操作账号。</param>
    /// <param name="now">发布时间。</param>
    /// <returns>新建的版本快照实体。</returns>
    private async Task<SysApprovalFlowVersion> PublishNewVersionCoreAsync(SysApprovalFlow flow, string? changeNote, string account, DateTime now)
    {
        var latest = await _db.Queryable<SysApprovalFlowVersion>()
            .Where(x => x.FlowId == flow.Id)
            .OrderBy(x => x.VersionNo, OrderByType.Desc)
            .FirstAsync();
        var nextVersionNo = (latest?.VersionNo ?? flow.VersionNo) + 1;
        await _db.Updateable<SysApprovalFlowVersion>()
            .SetColumns(x => new SysApprovalFlowVersion { IsCurrent = 0, UpdateBy = account, UpdateTime = now })
            .Where(x => x.FlowId == flow.Id && x.IsCurrent == 1 && !x.IsDeleted)
            .ExecuteCommandAsync();
        var version = new SysApprovalFlowVersion
        {
            FlowId = flow.Id,
            VersionNo = nextVersionNo,
            Name = flow.Name,
            Code = flow.Code,
            Description = flow.Description,
            NodesJson = flow.NodesJson,
            GraphJson = flow.GraphJson,
            VariableDefsJson = flow.VariableDefsJson,
            ChangeNote = string.IsNullOrWhiteSpace(changeNote) ? null : changeNote.Trim(),
            PublishBy = account,
            PublishTime = now,
            IsCurrent = 1,
            CreateBy = account,
            CreateTime = now
        };
        version.Id = await _db.Insertable(version).ExecuteReturnBigIdentityAsync();
        flow.VersionNo = nextVersionNo;
        flow.HasUnpublishedChanges = 0;
        flow.UpdateBy = account;
        flow.UpdateTime = now;
        await _db.Updateable(flow).ExecuteCommandAsync();
        return version;
    }

    /// <summary>
    /// 将版本快照内容复制到流程实体副本：用于发起与处理审批时按固定版本执行，避免污染原始跟踪实体。
    /// </summary>
    /// <param name="flow">流程基础实体（提供主键与运行控制字段）。</param>
    /// <param name="version">版本快照；为空时返回流程当前定义副本。</param>
    /// <returns>带快照内容或当前定义内容的流程实体。</returns>
    private static SysApprovalFlow CloneFlowWithVersion(SysApprovalFlow flow, SysApprovalFlowVersion? version)
    {
        var clone = new SysApprovalFlow
        {
            Id = flow.Id,
            Name = version?.Name ?? flow.Name,
            Code = version?.Code ?? flow.Code,
            Description = version?.Description ?? flow.Description,
            NodesJson = version?.NodesJson ?? flow.NodesJson,
            GraphJson = version?.GraphJson ?? flow.GraphJson,
            VariableDefsJson = version?.VariableDefsJson ?? flow.VariableDefsJson,
            Status = flow.Status,
            CategoryId = flow.CategoryId,
            FormType = flow.FormType,
            VersionNo = version?.VersionNo ?? flow.VersionNo,
            HasUnpublishedChanges = flow.HasUnpublishedChanges,
            TenantId = flow.TenantId,
            CreateBy = flow.CreateBy,
            CreateTime = flow.CreateTime,
            UpdateBy = flow.UpdateBy,
            UpdateTime = flow.UpdateTime,
            IsDeleted = flow.IsDeleted
        };
        return clone;
    }

    /// <summary>
    /// 按流程当前已发布版本号加载版本快照并返回带快照内容的流程定义：发起审批时固定执行当前发布版本；
    /// 若历史数据缺少对应快照则记录告警并回退使用流程当前定义，保证旧库升级后审批仍可发起。
    /// </summary>
    /// <param name="flow">已确认启用的流程定义。</param>
    /// <returns>带固定版本内容的流程定义。</returns>
    private async Task<SysApprovalFlow> LoadFlowSnapshotAsync(SysApprovalFlow flow)
    {
        if (flow.VersionNo <= 0) return flow;
        var version = await _db.Queryable<SysApprovalFlowVersion>()
            .Where(x => x.FlowId == flow.Id && x.VersionNo == flow.VersionNo && !x.IsDeleted)
            .FirstAsync();
        if (version is null)
        {
            _logger.LogWarning("审批流程缺少发布版本快照，回退使用当前定义 FlowId={FlowId} VersionNo={VersionNo}", flow.Id, flow.VersionNo);
            return flow;
        }

        return CloneFlowWithVersion(flow, version);
    }

    /// <summary>
    /// 加载审批实例执行所需的流程定义：优先读取实例发起时固定的流程版本快照，
    /// 即使流程主记录已被软删除也允许在途实例继续按快照完成流转；历史实例未记录版本号时回退读取流程当前定义。
    /// </summary>
    /// <param name="instance">审批实例。</param>
    /// <returns>用于本次流转的流程定义。</returns>
    private async Task<SysApprovalFlow> FindFlowForInstanceAsync(SysApprovalInstance instance)
    {
        var versionNo = instance.FlowVersionNo;
        SysApprovalFlowVersion? version = null;
        if (versionNo is > 0)
        {
            version = await _db.Queryable<SysApprovalFlowVersion>()
                .Where(x => x.FlowId == instance.FlowId && x.VersionNo == versionNo!.Value && !x.IsDeleted)
                .FirstAsync();
        }

        var flow = await _db.Queryable<SysApprovalFlow>()
            .Where(x => x.Id == instance.FlowId && !x.IsDeleted)
            .FirstAsync();
        if (flow is null)
        {
            if (version is null) throw new BusinessException("审批流程不存在");
            // 流程已删除但版本快照存在时构造执行载体，保证在途实例仍可按原版本完成。
            flow = new SysApprovalFlow
            {
                Id = instance.FlowId,
                Name = version.Name,
                Code = version.Code,
                Description = version.Description,
                NodesJson = version.NodesJson,
                GraphJson = version.GraphJson,
                VariableDefsJson = version.VariableDefsJson,
                Status = 1,
                VersionNo = version.VersionNo
            };
        }

        return CloneFlowWithVersion(flow, version);
    }

    /// <summary>
    /// 解析分类或评论中保存的角色编码 JSON 数组：空值与非法格式均返回空列表，元素去除首尾空白并忽略大小写去重。
    /// </summary>
    /// <param name="json">角色编码 JSON 数组文本。</param>
    /// <returns>规范化后的角色编码列表。</returns>
    private static List<string> ParseRoleCodes(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            var list = JsonSerializer.Deserialize<List<string>>(json, JsonOptions) ?? [];
            return list.Select(x => (x ?? string.Empty).Trim())
                .Where(x => x.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>
    /// 查询当前登录用户拥有的启用角色编码集合：未登录时返回空集合，用于启用流程分类可见范围过滤。
    /// </summary>
    /// <returns>角色编码集合（忽略大小写）。</returns>
    private async Task<HashSet<string>> GetCurrentUserRoleCodesAsync()
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var userId = _currentUser.UserId;
        if (!userId.HasValue || userId.Value <= 0) return result;
        var roleIds = await _db.Queryable<SysUserRole>()
            .Where(x => x.UserId == userId.Value)
            .Select(x => x.RoleId)
            .ToListAsync();
        if (roleIds.Count == 0) return result;
        var codes = await _db.Queryable<SysRole>()
            .Where(x => roleIds.Contains(x.Id) && !x.IsDeleted && x.Status == 1)
            .Select(x => x.Code)
            .ToListAsync();
        foreach (var code in codes)
        {
            if (!string.IsNullOrWhiteSpace(code)) result.Add(code.Trim());
        }

        return result;
    }

    /// <summary>
    /// 发布审批流程当前工作副本：若流程从未发布则生成 v1；若已发布且内容与当前版本不同则生成新版本并设为当前版本；
    /// 若内容与当前版本一致则直接返回当前版本快照，不重复生成版本记录。
    /// </summary>
    /// <param name="id">审批流程主键。</param>
    /// <param name="request">发布请求，包含可选变更说明。</param>
    /// <param name="account">操作账号。</param>
    /// <returns>当前生效版本快照 DTO。</returns>
    public async Task<ApprovalFlowVersionDto> PublishFlowAsync(long id, PublishApprovalFlowRequest? request, string account)
    {
        var flow = await FindFlowAsync(id);
        if (flow.VersionNo > 0)
        {
            var current = await _db.Queryable<SysApprovalFlowVersion>()
                .Where(x => x.FlowId == flow.Id && x.VersionNo == flow.VersionNo && !x.IsDeleted)
                .FirstAsync();
            if (current is not null && IsFlowContentEqual(flow, current))
            {
                // 内容未变化时保持幂等，不生成空版本，直接刷新为无未发布修改状态。
                if (flow.HasUnpublishedChanges != 0)
                {
                    flow.HasUnpublishedChanges = 0;
                    await _db.Updateable(flow).ExecuteCommandAsync();
                }

                return ToFlowVersionDto(current);
            }
        }

        var now = DateTime.Now;
        SysApprovalFlowVersion version;
        await _db.Ado.BeginTranAsync();
        try
        {
            version = await PublishNewVersionCoreAsync(flow, request?.ChangeNote, account, now);
            await _db.Ado.CommitTranAsync();
        }
        catch
        {
            await _db.Ado.RollbackTranAsync();
            throw;
        }

        return ToFlowVersionDto(version);
    }

    /// <summary>
    /// 查询指定流程的全部发布版本历史，按版本号倒序返回，用于发布记录与历史版本查看。
    /// </summary>
    /// <param name="flowId">审批流程主键。</param>
    /// <returns>版本快照列表。</returns>
    public async Task<List<ApprovalFlowVersionDto>> GetFlowVersionsAsync(long flowId)
    {
        _ = await FindFlowAsync(flowId);
        var list = await _db.Queryable<SysApprovalFlowVersion>()
            .Where(x => x.FlowId == flowId && !x.IsDeleted)
            .OrderBy(x => x.VersionNo, OrderByType.Desc)
            .ToListAsync();
        return list.Select(ToFlowVersionDto).ToList();
    }

    /// <summary>
    /// 查询指定流程的某一历史版本详情，不存在时返回 404 业务异常。
    /// </summary>
    /// <param name="flowId">审批流程主键。</param>
    /// <param name="versionNo">版本号。</param>
    /// <returns>版本快照 DTO。</returns>
    public async Task<ApprovalFlowVersionDto> GetFlowVersionAsync(long flowId, int versionNo)
    {
        _ = await FindFlowAsync(flowId);
        var version = await _db.Queryable<SysApprovalFlowVersion>()
            .Where(x => x.FlowId == flowId && x.VersionNo == versionNo && !x.IsDeleted)
            .FirstAsync() ?? throw new BusinessException("流程版本不存在", 404);
        return ToFlowVersionDto(version);
    }

    /// <summary>
    /// 将流程回滚到指定历史版本：校验目标版本存在且历史编码未与其他流程冲突，将目标版本内容复制回流程工作副本，
    /// 并以追加新版本的方式发布（不删除或覆盖任何历史版本）。
    /// </summary>
    /// <param name="id">审批流程主键。</param>
    /// <param name="request">回滚请求，包含目标版本号与可选说明。</param>
    /// <param name="account">操作账号。</param>
    /// <returns>回滚后生成的新版本快照 DTO。</returns>
    public async Task<ApprovalFlowVersionDto> RollbackFlowAsync(long id, RollbackApprovalFlowRequest request, string account)
    {
        var flow = await FindFlowAsync(id);
        var target = await _db.Queryable<SysApprovalFlowVersion>()
            .Where(x => x.FlowId == id && x.VersionNo == request.VersionNo && !x.IsDeleted)
            .FirstAsync() ?? throw new BusinessException("目标历史版本不存在", 404);
        if (!string.Equals(target.Code, flow.Code, StringComparison.Ordinal))
        {
            var codeUsed = await _db.Queryable<SysApprovalFlow>()
                .AnyAsync(x => x.Id != id && x.Code == target.Code && !x.IsDeleted);
            if (codeUsed) throw new BusinessException($"历史版本编码 {target.Code} 已被其他流程占用，无法回滚");
        }

        var now = DateTime.Now;
        var note = string.IsNullOrWhiteSpace(request.ChangeNote)
            ? $"回滚至 v{target.VersionNo}"
            : $"回滚至 v{target.VersionNo}：{request.ChangeNote.Trim()}";
        SysApprovalFlowVersion version;
        await _db.Ado.BeginTranAsync();
        try
        {
            flow.Name = target.Name;
            flow.Code = target.Code;
            flow.Description = target.Description;
            flow.NodesJson = target.NodesJson;
            flow.GraphJson = target.GraphJson;
            flow.VariableDefsJson = target.VariableDefsJson;
            flow.UpdateBy = account;
            flow.UpdateTime = now;
            await _db.Updateable(flow).ExecuteCommandAsync();
            version = await PublishNewVersionCoreAsync(flow, note, account, now);
            await _db.Ado.CommitTranAsync();
        }
        catch
        {
            await _db.Ado.RollbackTranAsync();
            throw;
        }

        return ToFlowVersionDto(version);
    }

    /// <summary>
    /// 将版本快照实体映射为 DTO，空图拓扑统一返回 "{}"，便于前端安全解析。
    /// </summary>
    /// <param name="x">版本快照实体。</param>
    /// <returns>版本快照 DTO。</returns>
    private static ApprovalFlowVersionDto ToFlowVersionDto(SysApprovalFlowVersion x) => new()
    {
        Id = x.Id,
        FlowId = x.FlowId,
        VersionNo = x.VersionNo,
        Name = x.Name,
        Code = x.Code,
        Description = x.Description,
        NodesJson = x.NodesJson,
        GraphJson = string.IsNullOrWhiteSpace(x.GraphJson) ? "{}" : x.GraphJson!,
        VariableDefsJson = string.IsNullOrWhiteSpace(x.VariableDefsJson) ? "[]" : x.VariableDefsJson!,
        ChangeNote = x.ChangeNote,
        PublishBy = x.PublishBy,
        PublishTime = x.PublishTime,
        IsCurrent = x.IsCurrent
    };

    /// <summary>
    /// 查询全部未删除的审批流程分类，按排序号与主键升序返回，供流程管理筛选与设计器选择分类。
    /// </summary>
    /// <returns>分类列表。</returns>
    public async Task<List<ApprovalCategoryDto>> GetCategoriesAsync()
    {
        var list = await _db.Queryable<SysApprovalCategory>()
            .Where(x => !x.IsDeleted)
            .OrderBy(x => x.SortNo)
            .OrderBy(x => x.Id)
            .ToListAsync();
        return list.Select(ToCategoryDto).ToList();
    }

    /// <summary>
    /// 新增审批流程分类：校验名称与编码在未删除分类中唯一，规范化角色编码并保存。
    /// </summary>
    /// <param name="request">分类内容。</param>
    /// <param name="account">操作账号。</param>
    /// <returns>新建分类主键。</returns>
    public async Task<long> CreateCategoryAsync(SaveApprovalCategoryRequest request, string account)
    {
        var name = request.Name.Trim();
        var code = request.Code.Trim();
        if (await _db.Queryable<SysApprovalCategory>().AnyAsync(x => x.Code == code && !x.IsDeleted))
            throw new BusinessException("分类编码已存在");
        if (await _db.Queryable<SysApprovalCategory>().AnyAsync(x => x.Name == name && !x.IsDeleted))
            throw new BusinessException("分类名称已存在");
        var roleCodes = NormalizeCategoryRoleCodes(request.RoleCodes);
        var entity = new SysApprovalCategory
        {
            Name = name,
            Code = code,
            SortNo = request.SortNo,
            Status = request.Status,
            RoleCodesJson = JsonSerializer.Serialize(roleCodes, JsonOptions),
            Remark = request.Remark?.Trim(),
            CreateBy = account,
            CreateTime = DateTime.Now
        };
        return await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
    }

    /// <summary>
    /// 编辑审批流程分类：校验分类存在及名称/编码唯一性后更新名称、编码、排序、状态、可见角色与说明。
    /// </summary>
    /// <param name="id">分类主键。</param>
    /// <param name="request">分类内容。</param>
    /// <param name="account">操作账号。</param>
    public async Task UpdateCategoryAsync(long id, SaveApprovalCategoryRequest request, string account)
    {
        var entity = await _db.Queryable<SysApprovalCategory>()
            .Where(x => x.Id == id && !x.IsDeleted)
            .FirstAsync() ?? throw new BusinessException("流程分类不存在", 404);
        var name = request.Name.Trim();
        var code = request.Code.Trim();
        if (await _db.Queryable<SysApprovalCategory>().AnyAsync(x => x.Id != id && x.Code == code && !x.IsDeleted))
            throw new BusinessException("分类编码已存在");
        if (await _db.Queryable<SysApprovalCategory>().AnyAsync(x => x.Id != id && x.Name == name && !x.IsDeleted))
            throw new BusinessException("分类名称已存在");
        var roleCodes = NormalizeCategoryRoleCodes(request.RoleCodes);
        entity.Name = name;
        entity.Code = code;
        entity.SortNo = request.SortNo;
        entity.Status = request.Status;
        entity.RoleCodesJson = JsonSerializer.Serialize(roleCodes, JsonOptions);
        entity.Remark = request.Remark?.Trim();
        entity.UpdateBy = account;
        entity.UpdateTime = DateTime.Now;
        await _db.Updateable(entity).ExecuteCommandAsync();
    }

    /// <summary>
    /// 删除审批流程分类：分类下仍被未删除流程引用时拒绝删除；否则按当前删除模式执行逻辑删除或物理删除。
    /// </summary>
    /// <param name="id">分类主键。</param>
    /// <param name="account">操作账号。</param>
    public async Task DeleteCategoryAsync(long id, string account)
    {
        _ = await _db.Queryable<SysApprovalCategory>()
            .Where(x => x.Id == id && !x.IsDeleted)
            .FirstAsync() ?? throw new BusinessException("流程分类不存在", 404);
        var inUse = await _db.Queryable<SysApprovalFlow>()
            .AnyAsync(x => x.CategoryId == id && !x.IsDeleted);
        if (inUse) throw new BusinessException("该分类下存在审批流程，无法删除");
        if (!DeleteModeContext.UseSoftDelete)
        {
            await _db.Deleteable<SysApprovalCategory>().Where(x => x.Id == id).ExecuteCommandAsync();
            return;
        }

        await _db.Updateable<SysApprovalCategory>()
            .SetColumns(x => new SysApprovalCategory { IsDeleted = true, UpdateBy = account, UpdateTime = DateTime.Now })
            .Where(x => x.Id == id && !x.IsDeleted)
            .ExecuteCommandAsync();
    }

    /// <summary>
    /// 规范化分类可见角色编码列表：去空白、去重、限制最多 50 个且单个编码不超过 64 字符。
    /// </summary>
    /// <param name="roleCodes">请求中的角色编码列表。</param>
    /// <returns>规范化后的角色编码列表。</returns>
    private static List<string> NormalizeCategoryRoleCodes(List<string>? roleCodes)
    {
        var list = (roleCodes ?? [])
            .Select(x => (x ?? string.Empty).Trim())
            .Where(x => x.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (list.Count > 50) throw new BusinessException("分类可见角色最多配置 50 个");
        if (list.Any(x => x.Length > 64)) throw new BusinessException("角色编码长度不能超过 64");
        return list;
    }

    /// <summary>
    /// 将分类实体映射为 DTO，解析可见角色编码 JSON 为列表。
    /// </summary>
    /// <param name="x">分类实体。</param>
    /// <returns>分类 DTO。</returns>
    private static ApprovalCategoryDto ToCategoryDto(SysApprovalCategory x) => new()
    {
        Id = x.Id,
        Name = x.Name,
        Code = x.Code,
        SortNo = x.SortNo,
        Status = x.Status,
        RoleCodes = ParseRoleCodes(x.RoleCodesJson),
        Remark = x.Remark,
        CreateTime = x.CreateTime,
        UpdateTime = x.UpdateTime
    };

    /// <summary>
    /// 按主键加载未删除的审批实例，不存在时抛出 404 业务异常。
    /// </summary>
    /// <param name="id">审批实例主键。</param>
    /// <returns>审批实例实体。</returns>
    private async Task<SysApprovalInstance> FindInstanceAsync(long id)
        => await _db.Queryable<SysApprovalInstance>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync()
           ?? throw new BusinessException("审批申请不存在", 404);

    /// <summary>
    /// 校验当前用户是否可查看或参与指定审批实例：超级管理员、申请人或在该实例上存在任意未删除任务记录的用户允许访问，
    /// 否则抛出 403 无权查看业务异常。
    /// </summary>
    /// <param name="id">审批实例主键。</param>
    /// <param name="userId">当前用户主键。</param>
    /// <param name="isSuperAdmin">是否超级管理员。</param>
    /// <returns>可访问的审批实例实体。</returns>
    private async Task<SysApprovalInstance> FindAccessibleInstanceAsync(long id, long userId, bool isSuperAdmin)
    {
        var instance = await FindInstanceAsync(id);
        if (isSuperAdmin || instance.ApplicantId == userId) return instance;
        var hasTask = await _db.Queryable<SysApprovalTask>()
            .AnyAsync(x => x.InstanceId == id && x.AssigneeId == userId && !x.IsDeleted);
        if (!hasTask)
        {
            // 抄送接收人同样具备评论与读取权限，保证从“抄送我的”列表可参与沟通。
            var hasCc = await _db.Queryable<SysApprovalCc>()
                .AnyAsync(x => x.InstanceId == id && x.CcUserId == userId && !x.IsDeleted);
            if (!hasCc) throw new BusinessException("无权查看该审批申请", 403);
        }
        return instance;
    }

    /// <summary>
    /// 校验当前用户对审批实例具备申请人级别的管理操作权限：仅申请人本人或超级管理员允许操作，否则返回 403。
    /// </summary>
    /// <param name="instance">审批实例实体。</param>
    /// <param name="userId">当前用户主键。</param>
    /// <param name="isSuperAdmin">是否超级管理员。</param>
    private static void EnsureApplicantOrAdmin(SysApprovalInstance instance, long userId, bool isSuperAdmin)
    {
        if (!isSuperAdmin && instance.ApplicantId != userId)
            throw new BusinessException("只能操作自己的审批申请", 403);
    }

    /// <summary>
    /// 暂停审批申请：仅申请人或超级管理员可暂停审批中（状态 0）的实例，更新为已暂停（状态 4）并写入 pause 审批记录；
    /// 暂停期间审批任务不可处理、转交、加签、撤回与催办，待恢复后继续。
    /// </summary>
    /// <param name="id">审批实例主键。</param>
    /// <param name="userId">当前用户主键。</param>
    /// <param name="userName">当前用户显示姓名。</param>
    /// <param name="account">操作账号。</param>
    /// <param name="isSuperAdmin">是否超级管理员。</param>
    public async Task PauseInstanceAsync(long id, long userId, string userName, string account, bool isSuperAdmin)
    {
        var instance = await FindInstanceAsync(id);
        EnsureApplicantOrAdmin(instance, userId, isSuperAdmin);
        if (instance.Status != 0) throw new BusinessException("当前状态不可暂停");
        var now = DateTime.Now;
        var operatorName = string.IsNullOrWhiteSpace(userName) ? account : userName;
        await _db.Ado.BeginTranAsync();
        try
        {
            instance.Status = 4;
            instance.UpdateBy = account;
            instance.UpdateTime = now;
            await _db.Updateable(instance).ExecuteCommandAsync();
            await _db.Insertable(new SysApprovalRecord
            {
                InstanceId = instance.Id,
                NodeIndex = instance.CurrentNode,
                NodeName = "暂停审批",
                OperatorId = userId,
                OperatorName = operatorName,
                Action = "pause",
                Comment = "申请人暂停审批流程",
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
    /// 恢复已暂停的审批申请：仅申请人或超级管理员可恢复状态为已暂停（4）的实例，恢复为审批中（0）并写入 resume 记录；
    /// 恢复后原有待办任务继续可处理。
    /// </summary>
    /// <param name="id">审批实例主键。</param>
    /// <param name="userId">当前用户主键。</param>
    /// <param name="userName">当前用户显示姓名。</param>
    /// <param name="account">操作账号。</param>
    /// <param name="isSuperAdmin">是否超级管理员。</param>
    public async Task ResumeInstanceAsync(long id, long userId, string userName, string account, bool isSuperAdmin)
    {
        var instance = await FindInstanceAsync(id);
        EnsureApplicantOrAdmin(instance, userId, isSuperAdmin);
        if (instance.Status != 4) throw new BusinessException("仅已暂停的审批申请可恢复");
        var now = DateTime.Now;
        var operatorName = string.IsNullOrWhiteSpace(userName) ? account : userName;
        await _db.Ado.BeginTranAsync();
        try
        {
            instance.Status = 0;
            instance.UpdateBy = account;
            instance.UpdateTime = now;
            await _db.Updateable(instance).ExecuteCommandAsync();
            await _db.Insertable(new SysApprovalRecord
            {
                InstanceId = instance.Id,
                NodeIndex = instance.CurrentNode,
                NodeName = "恢复审批",
                OperatorId = userId,
                OperatorName = operatorName,
                Action = "resume",
                Comment = "申请人恢复审批流程",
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
    /// 取消审批申请：仅申请人或超级管理员可取消审批中（0）或已暂停（4）的实例；事务内关闭所有待办任务与图执行令牌，
    /// 实例置为已取消（5）并写入 cancel 记录，提交后发布审批状态变更事件通知业务侧回滚待生效数据。
    /// </summary>
    /// <param name="id">审批实例主键。</param>
    /// <param name="userId">当前用户主键。</param>
    /// <param name="userName">当前用户显示姓名。</param>
    /// <param name="account">操作账号。</param>
    /// <param name="isSuperAdmin">是否超级管理员。</param>
    public async Task CancelInstanceAsync(long id, long userId, string userName, string account, bool isSuperAdmin)
    {
        var instance = await FindInstanceAsync(id);
        EnsureApplicantOrAdmin(instance, userId, isSuperAdmin);
        if (instance.Status is not (0 or 4)) throw new BusinessException("当前状态不可取消");
        var now = DateTime.Now;
        var operatorName = string.IsNullOrWhiteSpace(userName) ? account : userName;
        await _db.Ado.BeginTranAsync();
        try
        {
            await ClosePendingTasksAsync(instance.Id, null, account, now);
            await _db.Updateable<SysApprovalToken>()
                .SetColumns(x => new SysApprovalToken { Status = 2, UpdateBy = account, UpdateTime = now })
                .Where(x => x.InstanceId == instance.Id && x.Status != 2 && !x.IsDeleted)
                .ExecuteCommandAsync();
            instance.Status = 5;
            instance.UpdateBy = account;
            instance.UpdateTime = now;
            await _db.Updateable(instance).ExecuteCommandAsync();
            await _db.Insertable(new SysApprovalRecord
            {
                InstanceId = instance.Id,
                NodeIndex = instance.CurrentNode,
                NodeName = "取消申请",
                OperatorId = userId,
                OperatorName = operatorName,
                Action = "cancel",
                Comment = "申请人取消审批流程",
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

        await TryPublishStatusChangedAsync(instance, userId, operatorName, now);
    }

    /// <summary>
    /// 删除审批申请：仅申请人或超级管理员可操作；运行中或已暂停的实例会先关闭待办任务与令牌、置为已取消（5）并写取消记录，
    /// 随后将实例标记为软删除，使其从“我的申请”和待办中隐藏并保留操作留痕；已结束实例直接软删除。
    /// </summary>
    /// <param name="id">审批实例主键。</param>
    /// <param name="userId">当前用户主键。</param>
    /// <param name="userName">当前用户显示姓名。</param>
    /// <param name="account">操作账号。</param>
    /// <param name="isSuperAdmin">是否超级管理员。</param>
    public async Task DeleteInstanceAsync(long id, long userId, string userName, string account, bool isSuperAdmin)
    {
        var instance = await FindInstanceAsync(id);
        EnsureApplicantOrAdmin(instance, userId, isSuperAdmin);
        var now = DateTime.Now;
        var operatorName = string.IsNullOrWhiteSpace(userName) ? account : userName;
        var wasCancelled = instance.Status is 0 or 4;
        await _db.Ado.BeginTranAsync();
        try
        {
            if (wasCancelled)
            {
                await ClosePendingTasksAsync(instance.Id, null, account, now);
                await _db.Updateable<SysApprovalToken>()
                    .SetColumns(x => new SysApprovalToken { Status = 2, UpdateBy = account, UpdateTime = now })
                    .Where(x => x.InstanceId == instance.Id && x.Status != 2 && !x.IsDeleted)
                    .ExecuteCommandAsync();
                instance.Status = 5;
                await _db.Insertable(new SysApprovalRecord
                {
                    InstanceId = instance.Id,
                    NodeIndex = instance.CurrentNode,
                    NodeName = "取消申请",
                    OperatorId = userId,
                    OperatorName = operatorName,
                    Action = "cancel",
                    Comment = "删除流程实例前自动取消",
                    ActionTime = now,
                    CreateBy = account,
                    CreateTime = now
                }).ExecuteCommandAsync();
            }

            if (DeleteModeContext.UseSoftDelete)
            {
                instance.IsDeleted = true;
                instance.UpdateBy = account;
                instance.UpdateTime = now;
                await _db.Updateable(instance).ExecuteCommandAsync();
            }
            else
            {
                await _db.Deleteable<SysApprovalInstance>().Where(x => x.Id == id).ExecuteCommandAsync();
            }

            await _db.Ado.CommitTranAsync();
        }
        catch
        {
            await _db.Ado.RollbackTranAsync();
            throw;
        }

        if (wasCancelled) await TryPublishStatusChangedAsync(instance, userId, operatorName, now);
    }

    /// <summary>
    /// 催办审批申请：申请人或超级管理员可对审批中（0）且存在待办任务的实例发起催办；
    /// 同一实例 5 分钟内仅允许催办一次，成功后写入 urge 记录并向当前全部待办人发送站内催办消息与实时通知，返回被催办人数。
    /// </summary>
    /// <param name="id">审批实例主键。</param>
    /// <param name="userId">当前用户主键。</param>
    /// <param name="userName">当前用户显示姓名。</param>
    /// <param name="account">操作账号。</param>
    /// <param name="isSuperAdmin">是否超级管理员。</param>
    /// <returns>收到催办消息的待办人数量。</returns>
    public async Task<int> UrgeAsync(long id, long userId, string userName, string account, bool isSuperAdmin)
    {
        var instance = await FindInstanceAsync(id);
        EnsureApplicantOrAdmin(instance, userId, isSuperAdmin);
        if (instance.Status == 4) throw new BusinessException("审批申请已暂停，请恢复后再催办");
        if (instance.Status != 0) throw new BusinessException("审批申请已结束，无法催办");
        var pendingTasks = await _db.Queryable<SysApprovalTask>()
            .Where(x => x.InstanceId == id && x.Status == 0 && !x.IsDeleted)
            .ToListAsync();
        if (pendingTasks.Count == 0) throw new BusinessException("当前没有待处理的审批任务");
        var now = DateTime.Now;
        var lastUrge = await _db.Queryable<SysApprovalRecord>()
            .Where(x => x.InstanceId == id && x.Action == "urge" && !x.IsDeleted)
            .OrderBy(x => x.ActionTime, OrderByType.Desc)
            .FirstAsync();
        if (lastUrge is not null && (now - lastUrge.ActionTime).TotalMinutes < 5)
            throw new BusinessException("请勿频繁催办，5 分钟内只能催办一次");
        var operatorName = string.IsNullOrWhiteSpace(userName) ? account : userName;
        var nodeNames = string.Join("、", pendingTasks.Select(x => x.NodeName).Distinct());
        await _db.Insertable(new SysApprovalRecord
        {
            InstanceId = instance.Id,
            NodeIndex = instance.CurrentNode,
            NodeName = pendingTasks[0].NodeName,
            OperatorId = userId,
            OperatorName = operatorName,
            Action = "urge",
            Comment = $"催办审批人（{nodeNames}）",
            ActionTime = now,
            CreateBy = account,
            CreateTime = now
        }).ExecuteCommandAsync();
        var assignees = pendingTasks.Select(x => x.AssigneeId).Distinct().ToList();
        foreach (var assigneeId in assignees)
        {
            await NotifyUserAsync(
                assigneeId,
                $"[审批催办] {instance.Title}",
                $"流程：{instance.FlowName}，申请人：{instance.ApplicantName}，催办人：{operatorName}，请及时处理",
                instance.Id,
                account,
                now,
                "approval-todo",
                instance.BizType,
                instance.BizId);
        }

        return assignees.Count;
    }

    /// <summary>
    /// 新增审批评论：校验评论正文非空、实例访问权限与附件文件有效性（最多 10 个且属于当前租户未删除文件），
    /// 保存评论并返回含附件摘要的 DTO。
    /// </summary>
    /// <param name="instanceId">审批实例主键。</param>
    /// <param name="userId">评论人用户主键。</param>
    /// <param name="userName">评论人显示姓名。</param>
    /// <param name="account">操作账号。</param>
    /// <param name="isSuperAdmin">是否超级管理员。</param>
    /// <param name="request">评论内容与附件列表。</param>
    /// <returns>新增的评论 DTO。</returns>
    public async Task<ApprovalCommentDto> AddCommentAsync(long instanceId, long userId, string userName, string account, bool isSuperAdmin, AddApprovalCommentRequest request)
    {
        var instance = await FindAccessibleInstanceAsync(instanceId, userId, isSuperAdmin);
        var content = (request.Content ?? string.Empty).Trim();
        if (content.Length == 0) throw new BusinessException("评论内容不能为空");
        if (content.Length > 2000) throw new BusinessException("评论内容长度不能超过 2000");
        var attachmentIds = (request.AttachmentIds ?? [])
            .Where(x => x > 0)
            .Distinct()
            .ToList();
        if (attachmentIds.Count > 10) throw new BusinessException("评论附件最多上传 10 个");
        var files = new Dictionary<long, SysFile>();
        if (attachmentIds.Count > 0)
        {
            var found = await _db.Queryable<SysFile>()
                .ClearFilter()
                .Where(x => attachmentIds.Contains(x.Id) && !x.IsDeleted && x.TenantId == instance.TenantId)
                .ToListAsync();
            if (found.Count != attachmentIds.Count) throw new BusinessException("评论附件不存在或已删除");
            files = found.ToDictionary(x => x.Id);
        }

        var pendingTask = await _db.Queryable<SysApprovalTask>()
            .Where(x => x.InstanceId == instanceId && x.Status == 0 && !x.IsDeleted)
            .OrderBy(x => x.Id, OrderByType.Desc)
            .FirstAsync();
        var now = DateTime.Now;
        var comment = new SysApprovalComment
        {
            InstanceId = instanceId,
            NodeIndex = instance.CurrentNode,
            NodeName = pendingTask?.NodeName ?? "审批评论",
            UserId = userId,
            UserName = string.IsNullOrWhiteSpace(userName) ? account : userName,
            Content = content,
            AttachmentIdsJson = attachmentIds.Count > 0 ? JsonSerializer.Serialize(attachmentIds, JsonOptions) : null,
            CreateBy = account,
            CreateTime = now
        };
        comment.Id = await _db.Insertable(comment).ExecuteReturnBigIdentityAsync();
        return ToCommentDto(comment, attachmentIds, files);
    }

    /// <summary>
    /// 删除审批评论：仅评论作者本人或超级管理员可删除，按当前删除模式执行逻辑删除或物理删除。
    /// </summary>
    /// <param name="commentId">评论主键。</param>
    /// <param name="userId">当前用户主键。</param>
    /// <param name="account">操作账号。</param>
    /// <param name="isSuperAdmin">是否超级管理员。</param>
    public async Task DeleteCommentAsync(long commentId, long userId, string account, bool isSuperAdmin)
    {
        var comment = await _db.Queryable<SysApprovalComment>()
            .Where(x => x.Id == commentId && !x.IsDeleted)
            .FirstAsync() ?? throw new BusinessException("审批评论不存在", 404);
        if (!isSuperAdmin && comment.UserId != userId) throw new BusinessException("只能删除自己的评论", 403);
        if (!DeleteModeContext.UseSoftDelete)
        {
            await _db.Deleteable<SysApprovalComment>().Where(x => x.Id == commentId).ExecuteCommandAsync();
            return;
        }

        await _db.Updateable<SysApprovalComment>()
            .SetColumns(x => new SysApprovalComment { IsDeleted = true, UpdateBy = account, UpdateTime = DateTime.Now })
            .Where(x => x.Id == commentId && !x.IsDeleted)
            .ExecuteCommandAsync();
    }

    /// <summary>
    /// 加载指定审批实例的全部评论并补充附件名称与大小：评论按创建时间与主键升序排列，
    /// 批量查询附件文件避免逐条查询，缺失或已删除文件仅从附件摘要中忽略，不影响评论正文展示。
    /// </summary>
    /// <param name="instanceId">审批实例主键。</param>
    /// <returns>评论 DTO 列表。</returns>
    private async Task<List<ApprovalCommentDto>> LoadCommentDtosAsync(long instanceId)
    {
        var comments = await _db.Queryable<SysApprovalComment>()
            .Where(x => x.InstanceId == instanceId && !x.IsDeleted)
            .OrderBy(x => x.CreateTime)
            .OrderBy(x => x.Id)
            .ToListAsync();
        if (comments.Count == 0) return [];
        var attachmentMap = comments.ToDictionary(x => x.Id, x => ParseAttachmentIds(x.AttachmentIdsJson));
        var allFileIds = attachmentMap.Values.SelectMany(x => x).Distinct().ToList();
        var files = new Dictionary<long, SysFile>();
        if (allFileIds.Count > 0)
        {
            var list = await _db.Queryable<SysFile>()
                .ClearFilter()
                .Where(x => allFileIds.Contains(x.Id) && !x.IsDeleted)
                .ToListAsync();
            files = list.ToDictionary(x => x.Id);
        }

        return comments.Select(comment => ToCommentDto(comment, attachmentMap[comment.Id], files)).ToList();
    }

    /// <summary>
    /// 解析评论附件主键 JSON 数组：非法 JSON 返回空列表，仅保留正整数并去重。
    /// </summary>
    /// <param name="json">附件主键 JSON 文本。</param>
    /// <returns>附件主键列表。</returns>
    private static List<long> ParseAttachmentIds(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            return (JsonSerializer.Deserialize<List<long>>(json, JsonOptions) ?? [])
                .Where(x => x > 0)
                .Distinct()
                .ToList();
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>
    /// 将评论实体映射为 DTO，并按附件主键顺序组装已解析的附件摘要列表。
    /// </summary>
    /// <param name="comment">评论实体。</param>
    /// <param name="attachmentIds">附件主键列表。</param>
    /// <param name="files">已加载的附件文件字典。</param>
    /// <returns>评论 DTO。</returns>
    private static ApprovalCommentDto ToCommentDto(SysApprovalComment comment, List<long> attachmentIds, Dictionary<long, SysFile> files)
        => new()
        {
            Id = comment.Id,
            InstanceId = comment.InstanceId,
            UserId = comment.UserId,
            UserName = comment.UserName,
            NodeName = comment.NodeName,
            Content = comment.Content,
            AttachmentIds = attachmentIds,
            Attachments = attachmentIds
                .Where(files.ContainsKey)
                .Select(id => new ApprovalCommentAttachmentDto
                {
                    Id = id,
                    Name = files[id].OriginalName,
                    Size = files[id].Size
                })
                .ToList(),
            CreateTime = comment.CreateTime
        };
}
