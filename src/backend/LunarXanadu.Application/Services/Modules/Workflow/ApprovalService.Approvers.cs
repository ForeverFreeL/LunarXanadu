// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Modules/Workflow/ApprovalService.Approvers.cs（审批人解析扩展）
// 主要职责：实现部门主管、发起人上级、表单变量审批人、发起人自选审批人等审批节点审批人解析，
//           以及发起人自选审批人参数规范化与启动前校验、兜底审批人查询等辅助能力。
// ------------------------------------------------------------
using System.Text.Json;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Modules.Workflow;

public partial class ApprovalService
{
    /// <summary>
    /// 规范化发起人自选审批人映射并序列化为 JSON：键去除首尾空白并去重忽略大小写，
    /// 每个节点审批人主键仅保留正数并去重，限制最多 100 个节点键与每节点 200 人；为空时返回 null。
    /// </summary>
    /// <param name="selected">请求中的节点审批人映射。</param>
    /// <returns>规范化后的 JSON 字符串或 null。</returns>
    private static string? NormalizeSelectedApprovers(Dictionary<string, List<long>>? selected)
    {
        if (selected is null || selected.Count == 0) return null;
        if (selected.Count > 100) throw new BusinessException("自选审批人节点数量不能超过 100");
        var normalized = new Dictionary<string, List<long>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (rawKey, rawIds) in selected)
        {
            var key = (rawKey ?? string.Empty).Trim();
            if (key.Length == 0) continue;
            var ids = (rawIds ?? []).Where(x => x > 0).Distinct().ToList();
            if (ids.Count > 200) throw new BusinessException($"自选审批人节点「{key}」人数不能超过 200");
            normalized[key] = ids;
        }

        return normalized.Count == 0 ? null : JsonSerializer.Serialize(normalized, JsonOptions);
    }

    /// <summary>
    /// 校验图形流程中发起人自选审批人节点：每个 assigneeType=initiator_select 的审批节点必须提供非空自选人员，
    /// 且所选人员均为当前租户未删除且启用的有效用户；返回规范化后的映射 JSON 供实例保存。
    /// </summary>
    /// <param name="graph">已校验的图流程模型。</param>
    /// <param name="selected">请求中的自选审批人映射。</param>
    /// <returns>规范化后的 JSON 字符串或 null。</returns>
    private async Task<string?> ValidateInitiatorSelectedApproversAsync(ApprovalGraphModel graph, Dictionary<string, List<long>>? selected)
    {
        var normalizedJson = NormalizeSelectedApprovers(selected);
        var map = ParseSelectedApprovers(normalizedJson);
        var allIds = new HashSet<long>();
        foreach (var node in graph.Nodes.Where(x => x.Type == "approval"
            && string.Equals(x.Props.AssigneeType, "initiator_select", StringComparison.OrdinalIgnoreCase)))
        {
            var ids = LookupSelectedApprovers(map, node);
            if (ids.Count == 0) throw new BusinessException($"审批节点 {node.Name} 需要发起人选择审批人");
            foreach (var id in ids) allIds.Add(id);
        }

        if (allIds.Count > 0)
        {
            var validCount = await _db.Queryable<SysUser>().ClearFilter()
                .Where(x => allIds.Contains(x.Id) && !x.IsDeleted && x.Status == 1
                    && (x.TenantId == TenantContext.CurrentTenantId || x.IsSuperAdmin))
                .CountAsync();
            if (validCount != allIds.Count) throw new BusinessException("自选审批人不存在或已被禁用");
        }

        return normalizedJson;
    }

    /// <summary>
    /// 解析已存储的自选审批人映射 JSON 为忽略大小写的字典；空值或格式异常返回空字典。
    /// </summary>
    /// <param name="json">自选审批人 JSON。</param>
    /// <returns>节点键到审批人主键列表的映射。</returns>
    private static Dictionary<string, List<long>> ParseSelectedApprovers(string? json)
    {
        var result = new Dictionary<string, List<long>>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(json)) return result;
        try
        {
            var parsed = JsonSerializer.Deserialize<Dictionary<string, List<long>>>(json, JsonOptions);
            if (parsed is null) return result;
            foreach (var (key, value) in parsed)
            {
                if (string.IsNullOrWhiteSpace(key)) continue;
                result[key.Trim()] = (value ?? []).Where(x => x > 0).Distinct().ToList();
            }
        }
        catch (JsonException)
        {
            // 历史损坏数据按空映射处理，避免详情或流程路由整体报错。
        }

        return result;
    }

    /// <summary>
    /// 按图节点标识或节点名称从自选审批人映射中查找审批人主键列表，优先匹配节点标识。
    /// </summary>
    /// <param name="map">自选审批人映射。</param>
    /// <param name="node">审批节点。</param>
    /// <returns>审批人主键列表。</returns>
    private static List<long> LookupSelectedApprovers(Dictionary<string, List<long>> map, GraphNodeModel node)
    {
        if (map.TryGetValue(node.Id, out var ids)) return ids;
        if (!string.IsNullOrWhiteSpace(node.Name) && map.TryGetValue(node.Name, out var byName)) return byName;
        return [];
    }

    /// <summary>
    /// 解析图形流程审批节点的审批人主键有序列表：支持指定成员、角色、发起人、部门主管、发起人上级、
    /// 表单变量与发起人自选；成员类型保持配置顺序，用于依次审批场景逐个生成待办任务。
    /// </summary>
    /// <param name="node">审批节点。</param>
    /// <param name="instance">审批实例。</param>
    /// <returns>审批人主键有序列表。</returns>
    private async Task<List<long>> ResolveGraphAssigneeIdsAsync(GraphNodeModel node, SysApprovalInstance instance)
    {
        var props = node.Props;
        var type = string.IsNullOrWhiteSpace(props.AssigneeType) ? "member" : props.AssigneeType.Trim().ToLowerInvariant();
        switch (type)
        {
            case "initiator":
                return [instance.ApplicantId];
            case "role":
                return await ResolveRoleUserIdsAsync(props.RoleCodes);
            case "dept_leader":
                return await ResolveLeaderUserIdsAsync(instance.ApplicantId, walkParents: false, excludeApplicant: false);
            case "initiator_superior":
                return await ResolveLeaderUserIdsAsync(instance.ApplicantId, walkParents: true, excludeApplicant: true);
            case "form_variable":
                return await ResolveVariableUserIdsAsync(instance.VariablesJson, props.AssigneeVariable);
            case "initiator_select":
                return LookupSelectedApprovers(ParseSelectedApprovers(instance.SelectedApproversJson), node);
            default:
                return (props.AssigneeIds ?? []).Where(x => x > 0).Distinct().ToList();
        }
    }

    /// <summary>
    /// 解析角色编码对应的启用用户主键列表：按角色编码顺序查询启用角色并汇总关联用户，按用户主键升序去重。
    /// </summary>
    /// <param name="roleCodes">角色编码列表。</param>
    /// <returns>用户主键列表。</returns>
    private async Task<List<long>> ResolveRoleUserIdsAsync(List<string>? roleCodes)
    {
        var codes = (roleCodes ?? []).Select(x => x.Trim()).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (codes.Count == 0) return [];
        var roles = await _db.Queryable<SysRole>()
            .Where(x => !x.IsDeleted && x.Status == 1 && codes.Contains(x.Code))
            .Select(x => x.Id)
            .ToListAsync();
        if (roles.Count == 0) return [];
        var userIds = await _db.Queryable<SysUserRole>()
            .Where(x => roles.Contains(x.RoleId))
            .Select(x => x.UserId)
            .ToListAsync();
        return userIds.Distinct().OrderBy(x => x).ToList();
    }

    /// <summary>
    /// 解析审批人所属机构负责人：从发起人所属机构开始查找负责人文本（账号/姓名/用户主键），
    /// walkParents=true 时沿父机构链向上查找并跳过发起人本人；用于部门主管与发起人上级两种审批人类型。
    /// </summary>
    /// <param name="applicantId">发起人用户主键。</param>
    /// <param name="walkParents">未找到时是否沿父机构链继续查找。</param>
    /// <param name="excludeApplicant">是否排除发起人本人。</param>
    /// <returns>负责人用户主键列表。</returns>
    private async Task<List<long>> ResolveLeaderUserIdsAsync(long applicantId, bool walkParents, bool excludeApplicant)
    {
        var applicant = await _db.Queryable<SysUser>().ClearFilter()
            .Where(x => x.Id == applicantId)
            .Select(x => new { x.OrgId })
            .FirstAsync();
        var orgId = applicant?.OrgId ?? 0;
        var guard = 0;
        while (orgId > 0 && guard++ < 20)
        {
            var org = await _db.Queryable<SysOrg>()
                .Where(x => x.Id == orgId && !x.IsDeleted)
                .FirstAsync();
            if (org is null) break;
            var leaderIds = await ResolveLeaderTextAsync(org.Leader, org.TenantId);
            if (excludeApplicant) leaderIds = leaderIds.Where(x => x != applicantId).ToList();
            if (leaderIds.Count > 0) return leaderIds;
            if (!walkParents) break;
            orgId = org.ParentId;
        }

        return [];
    }

    /// <summary>
    /// 将机构负责人文本解析为用户主键列表：支持多个负责人以逗号/分号/顿号分隔，
    /// 每项可为用户主键数字、登录账号或姓名，仅匹配未删除且启用的用户。
    /// </summary>
    /// <param name="leaderText">机构负责人配置文本。</param>
    /// <param name="tenantId">机构所属租户主键。</param>
    /// <returns>用户主键列表。</returns>
    private async Task<List<long>> ResolveLeaderTextAsync(string? leaderText, long tenantId)
    {
        if (string.IsNullOrWhiteSpace(leaderText)) return [];
        var tokens = leaderText.Split([',', '，', ';', '；', '、', '|'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(x => x.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var result = new List<long>();
        foreach (var token in tokens)
        {
            if (long.TryParse(token, out var id) && id > 0)
            {
                var exists = await _db.Queryable<SysUser>().ClearFilter()
                    .AnyAsync(x => x.Id == id && !x.IsDeleted && x.Status == 1 && (x.TenantId == tenantId || x.IsSuperAdmin));
                if (exists && !result.Contains(id)) result.Add(id);
                continue;
            }

            var users = await _db.Queryable<SysUser>().ClearFilter()
                .Where(x => !x.IsDeleted && x.Status == 1 && (x.TenantId == tenantId || x.IsSuperAdmin)
                    && (x.Account == token || x.Name == token))
                .Select(x => new { x.Id, x.Account })
                .ToListAsync();
            // 账号精确匹配优先于姓名匹配，避免同名用户误选。
            var ordered = users.OrderByDescending(x => string.Equals(x.Account, token, StringComparison.OrdinalIgnoreCase)).ThenBy(x => x.Id);
            foreach (var user in ordered)
            {
                if (!result.Contains(user.Id)) result.Add(user.Id);
            }
        }

        return result;
    }

    /// <summary>
    /// 从申请变量 JSON 中解析用户主键列表：变量值支持数字用户主键、用户主键/账号/姓名文本（逗号等分隔）或数组；
    /// 仅返回当前租户未删除且启用的用户。变量不存在或为空时返回空列表。
    /// </summary>
    /// <param name="variablesJson">实例申请变量 JSON。</param>
    /// <param name="variableKey">变量标识。</param>
    /// <returns>用户主键列表。</returns>
    private async Task<List<long>> ResolveVariableUserIdsAsync(string? variablesJson, string? variableKey)
    {
        var key = (variableKey ?? string.Empty).Trim();
        if (key.Length == 0 || string.IsNullOrWhiteSpace(variablesJson)) return [];
        var variables = ParseVariables(variablesJson);
        if (!variables.TryGetValue(key, out var value)) return [];
        var tokens = new List<string>();
        CollectUserTokens(value, tokens);
        var result = new List<long>();
        foreach (var token in tokens)
        {
            if (long.TryParse(token, out var id) && id > 0)
            {
                if (!result.Contains(id)) result.Add(id);
                continue;
            }

            var users = await _db.Queryable<SysUser>().ClearFilter()
                .Where(x => !x.IsDeleted && x.Status == 1
                    && (x.TenantId == TenantContext.CurrentTenantId || x.IsSuperAdmin)
                    && (x.Account == token || x.Name == token))
                .Select(x => new { x.Id, x.Account })
                .ToListAsync();
            foreach (var user in users.OrderByDescending(x => string.Equals(x.Account, token, StringComparison.OrdinalIgnoreCase)).ThenBy(x => x.Id))
            {
                if (!result.Contains(user.Id)) result.Add(user.Id);
            }
        }

        return result;
    }

    /// <summary>
    /// 递归收集变量值中的用户标识文本：数字取原始文本，字符串按逗号/分号/顿号拆分，数组逐项递归，其他类型忽略。
    /// </summary>
    /// <param name="value">JSON 值。</param>
    /// <param name="tokens">收集结果列表。</param>
    private static void CollectUserTokens(JsonElement value, List<string> tokens)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Number:
                tokens.Add(value.GetRawText());
                break;
            case JsonValueKind.String:
                var text = value.GetString() ?? string.Empty;
                foreach (var item in text.Split([',', '，', ';', '；', '、'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    if (item.Length > 0) tokens.Add(item);
                }
                break;
            case JsonValueKind.Array:
                foreach (var item in value.EnumerateArray()) CollectUserTokens(item, tokens);
                break;
        }
    }

    /// <summary>
    /// 查询指定主键的有效启用用户（当前租户或超级管理员），用于无审批人指定人兜底解析；不存在时返回 null。
    /// </summary>
    /// <param name="userId">用户主键。</param>
    /// <returns>用户主键与显示姓名元组，或 null。</returns>
    private async Task<(long Id, string Name)?> FindValidUserOptionAsync(long userId)
    {
        if (userId <= 0) return null;
        var user = await _db.Queryable<SysUser>().ClearFilter()
            .Where(x => x.Id == userId && !x.IsDeleted && x.Status == 1
                && (x.TenantId == TenantContext.CurrentTenantId || x.IsSuperAdmin))
            .Select(x => new { x.Id, x.Name, x.Account })
            .FirstAsync();
        if (user is null) return null;
        return (user.Id, string.IsNullOrWhiteSpace(user.Name) ? user.Account : user.Name);
    }
}
