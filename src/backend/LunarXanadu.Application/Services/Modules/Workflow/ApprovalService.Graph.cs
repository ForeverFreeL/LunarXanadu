// ------------------------------------------------------------
// 文件说明：审批服务图形化流程与申请变量实现（ApprovalService.Graph.cs）
// 主要职责：补充 ApprovalService 的图形化流程能力——流程保存时解析校验 graph_json 与 variable_defs_json、
//           图流程启动与审批推进（开始/审批/条件网关/并行网关/结束、审批人解析、抄送、完成回调）、
//           手动发起变量严格校验与历史线性流程变量派生，保持历史 nodes_json 流程完全兼容。
// ------------------------------------------------------------
using System.Globalization;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using SqlSugar;
using LunarXanadu.Application.Services.Framework.SystemManagement;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Modules.Workflow;

/// <summary>
/// 审批服务图形化流程部分：与主文件共同组成审批流程定义、实例流转与变量校验的完整实现。
/// 图流程以 graph_json 为准执行，历史线性流程继续使用 nodes_json 顺序引擎，二者通过流程是否存在图拓扑自动分流。
/// </summary>
public partial class ApprovalService
{
    /// <summary>变量标识格式：字母开头，后续仅字母、数字、下划线，总长 1-32 位。</summary>
    private static readonly Regex VariableKeyPattern = new("^[a-zA-Z][a-zA-Z0-9_]{0,31}$", RegexOptions.Compiled);

    /// <summary>图节点与连线标识格式：字母开头，后续允许字母、数字、下划线、短横线，最长 64 位。</summary>
    private static readonly Regex GraphElementIdPattern = new("^[A-Za-z][A-Za-z0-9_-]{0,63}$", RegexOptions.Compiled);

    /// <summary>接口标识格式：用于菜单绑定的表名/列名与回调相对路径校验的通用安全字符判断。</summary>
    private static readonly Regex IdentifierPattern = new("^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.Compiled);

    /// <summary>允许的申请变量类型：文本、数字、布尔、多值。</summary>
    private static readonly HashSet<string> VariableTypes = ["string", "number", "boolean", "list"];

    /// <summary>允许的图节点类型：开始、审批、条件网关、并行网关、结束。</summary>
    private static readonly HashSet<string> GraphNodeTypes = ["start", "approval", "condition", "parallel", "end"];

    /// <summary>允许的审批人类型：指定成员、指定角色、发起人本人。</summary>
    private static readonly HashSet<string> GraphAssigneeTypes = ["member", "role", "initiator", "dept_leader", "initiator_superior", "form_variable", "initiator_select"];

    /// <summary>允许的待办提醒渠道：站内信、短信、邮件。</summary>
    private static readonly HashSet<string> GraphNotifyChannels = ["site", "sms", "email"];

    /// <summary>允许的回调 HTTP 方法。</summary>
    private static readonly HashSet<string> GraphCallbackMethods = ["GET", "POST", "PUT", "DELETE"];

    /// <summary>
    /// 审批完成回调专用 HTTP 客户端：静态复用连接池，超时 8 秒；回调为事务提交后的尽力而为动作，失败仅记录告警。
    /// </summary>
    private static readonly HttpClient GraphCallbackHttpClient = new() { Timeout = TimeSpan.FromSeconds(8) };

    /// <summary>
    /// 流程定义保存准备结果：包含规范化后的节点 JSON、图拓扑 JSON 与申请变量定义 JSON。
    /// </summary>
    private sealed class PreparedFlowDefinition
    {
        /// <summary>规范化后的兼容节点 JSON（图流程由审批节点摘要生成，线性流程为原节点数组）。</summary>
        public string NodesJson { get; init; } = "[]";
        /// <summary>规范化后的图拓扑 JSON；历史线性流程为 null。</summary>
        public string? GraphJson { get; init; }
        /// <summary>规范化后的申请变量定义 JSON 数组。</summary>
        public string VariableDefsJson { get; init; } = "[]";
    }

    /// <summary>
    /// 图流程推进上下文：收集一次事务内新激活的审批节点、抄送目标与需要执行的回调节点，供事务提交后发送通知与回调。
    /// </summary>
    private sealed class GraphRunContext
    {
        /// <summary>本次推进新激活（创建了待办任务）的审批节点列表。</summary>
        public List<GraphNodeModel> ActivatedNodes { get; } = [];
        /// <summary>本次推进需要发送抄送消息的节点及已解析抄送用户集合。</summary>
        public List<(GraphNodeModel Node, List<long> UserIds)> CcNodes { get; } = [];
        /// <summary>审批通过且配置启用回调的节点列表。</summary>
        public List<GraphNodeModel> Callbacks { get; } = [];
        /// <summary>是否由无活跃分支自动完成实例。</summary>
        public bool AutoCompleted { get; set; }
    }

    /// <summary>
    /// 判断流程是否配置了有效图形拓扑：空、空白、{}、[] 与 null 均视为历史线性流程。
    /// </summary>
    /// <param name="graphJson">流程定义保存的图拓扑 JSON 文本。</param>
    /// <returns>存在图拓扑返回 true，否则 false。</returns>
    private static bool HasGraph(string? graphJson) => !IsEmptyGraphJson(graphJson);

    /// <summary>
    /// 判断图拓扑文本是否为空配置：空白字符串、{}、[] 与 null 均按未配置处理。
    /// </summary>
    /// <param name="graphJson">图拓扑 JSON 文本。</param>
    /// <returns>为空配置返回 true。</returns>
    private static bool IsEmptyGraphJson(string? graphJson)
    {
        if (string.IsNullOrWhiteSpace(graphJson)) return true;
        var trimmed = graphJson.Trim();
        return trimmed is "{}" or "[]" or "null" or "\"\"";
    }

    /// <summary>
    /// 准备流程定义保存内容：统一解析规范化申请变量定义，按请求是否提供图拓扑选择图校验或历史线性节点校验，
    /// 图流程同时生成兼容 nodes_json 供流程列表展示，线性流程保留原节点规范化结果。
    /// 更新时 graphJson 为 null 视为保留既有图配置；显式传入空字符串/{} 则清空图配置回退线性流程。
    /// </summary>
    /// <param name="nodesJson">请求提交的节点 JSON。</param>
    /// <param name="graphJson">请求提交的图拓扑 JSON，可为空（保留既有）。</param>
    /// <param name="variableDefsJson">请求提交的申请变量定义 JSON，可为空（保留既有或空定义）。</param>
    /// <param name="existingGraphJson">既有流程的图拓扑 JSON。</param>
    /// <param name="existingVariableDefsJson">既有流程的申请变量定义 JSON。</param>
    /// <param name="validateUsers">是否校验成员用户存在且启用。</param>
    /// <returns>规范化后的流程定义保存内容。</returns>
    private async Task<PreparedFlowDefinition> PrepareFlowDefinitionAsync(
        string nodesJson,
        string? graphJson,
        string? variableDefsJson,
        string? existingGraphJson,
        string? existingVariableDefsJson,
        bool validateUsers)
    {
        var defs = variableDefsJson is not null
            ? ParseAndNormalizeVariableDefs(variableDefsJson)
            : !string.IsNullOrWhiteSpace(existingVariableDefsJson)
                ? ParseStoredVariableDefsOrThrow(existingVariableDefsJson)
                : [];
        ApprovalGraphModel? graph = null;
        if (graphJson is not null)
        {
            graph = IsEmptyGraphJson(graphJson)
                ? null
                : await ParseAndValidateGraphAsync(graphJson, defs, validateUsers);
        }
        else if (!IsEmptyGraphJson(existingGraphJson))
        {
            graph = await ParseAndValidateGraphAsync(existingGraphJson!, defs, validateUsers);
        }

        var normalizedVariables = JsonSerializer.Serialize(defs, JsonOptions);
        if (graph is not null)
        {
            return new PreparedFlowDefinition
            {
                NodesJson = BuildLegacyNodesJsonFromGraph(graph),
                GraphJson = JsonSerializer.Serialize(graph, JsonOptions),
                VariableDefsJson = normalizedVariables
            };
        }

        var nodes = await ParseAndValidateNodesAsync(nodesJson, validateUsers);
        return new PreparedFlowDefinition
        {
            NodesJson = JsonSerializer.Serialize(nodes, JsonOptions),
            GraphJson = null,
            VariableDefsJson = normalizedVariables
        };
    }

    /// <summary>
    /// 解析并规范化申请变量定义 JSON：空值返回空列表；最多 50 个变量；标识符合格式且忽略大小写唯一；
    /// 显示名称必填不超过 64 字符；类型仅 string/number/boolean/list；选项仅 string/list 可配置且最多 50 项；
    /// 默认值空字符串/空数组/null 视为未设置，其他值按类型与选项严格校验。
    /// </summary>
    /// <param name="json">申请变量定义 JSON 数组文本。</param>
    /// <returns>规范化后的变量定义列表。</returns>
    private static List<ApprovalVariableDefModel> ParseAndNormalizeVariableDefs(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        List<ApprovalVariableDefModel>? defs;
        try
        {
            defs = JsonSerializer.Deserialize<List<ApprovalVariableDefModel>>(json, JsonOptions);
        }
        catch (JsonException)
        {
            throw new BusinessException("申请变量定义 JSON 格式不正确");
        }

        if (defs is null) return [];
        if (defs.Count > 50) throw new BusinessException("申请变量数量不能超过 50");
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var def in defs)
        {
            def.Key = (def.Key ?? string.Empty).Trim();
            if (!VariableKeyPattern.IsMatch(def.Key)) throw new BusinessException($"变量标识 {def.Key} 格式不正确，需以字母开头，仅含字母、数字、下划线，最长 32 位");
            if (!keys.Add(def.Key)) throw new BusinessException($"变量标识 {def.Key} 重复");
            def.Label = (def.Label ?? string.Empty).Trim();
            if (def.Label.Length == 0) throw new BusinessException($"变量 {def.Key} 的显示名称不能为空");
            if (def.Label.Length > 64) throw new BusinessException($"变量 {def.Key} 的显示名称不能超过 64 个字符");
            def.Type = (def.Type ?? "string").Trim().ToLowerInvariant();
            if (!VariableTypes.Contains(def.Type)) throw new BusinessException($"变量 {def.Key} 的类型不支持：{def.Type}");
            def.Options = (def.Options ?? []).Select(x => (x ?? string.Empty).Trim()).Where(x => x.Length > 0).Distinct().ToList();
            if (def.Options.Count > 50) throw new BusinessException($"变量 {def.Key} 的可选值不能超过 50 个");
            if (def.Options.Count > 0 && def.Type is not ("string" or "list"))
                throw new BusinessException($"变量 {def.Key} 的类型 {def.Type} 不支持配置可选值");
            if (def.DefaultValue is null || IsEmptyVariableValue(def.DefaultValue.Value))
            {
                def.DefaultValue = null;
            }
            else
            {
                ValidateVariableValue(def, def.DefaultValue.Value, "默认值");
            }
        }

        return defs;
    }

    /// <summary>
    /// 读取既有流程存储的申请变量定义：格式异常时记录为空列表并抛出业务异常，避免运行时使用损坏配置。
    /// </summary>
    /// <param name="json">存储的变量定义 JSON。</param>
    /// <returns>规范化变量定义列表。</returns>
    private static List<ApprovalVariableDefModel> ParseStoredVariableDefsOrThrow(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            return ParseAndNormalizeVariableDefs(json);
        }
        catch (BusinessException ex)
        {
            throw new BusinessException($"流程申请变量定义异常：{ex.Message}");
        }
    }

    /// <summary>
    /// 判断变量值是否为空：null/undefined、空白字符串与空数组均视为空值；数字 0、布尔 false 与有内容的数组视为有效值。
    /// </summary>
    /// <param name="value">待判断的 JSON 值。</param>
    /// <returns>为空返回 true。</returns>
    private static bool IsEmptyVariableValue(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Undefined or JsonValueKind.Null => true,
        JsonValueKind.String => string.IsNullOrWhiteSpace(value.GetString()),
        JsonValueKind.Array => !value.EnumerateArray().Any(),
        _ => false
    };

    /// <summary>
    /// 按变量定义校验取值类型与可选范围：string 需为字符串并匹配选项；number 需为 JSON 数字；
    /// boolean 需为 true/false；list 需为字符串数组且每项匹配选项。校验失败抛出业务异常。
    /// </summary>
    /// <param name="def">变量定义。</param>
    /// <param name="value">待校验值。</param>
    /// <param name="valueName">错误提示中的取值名称（默认值或申请值）。</param>
    private static void ValidateVariableValue(ApprovalVariableDefModel def, JsonElement value, string valueName)
    {
        switch (def.Type)
        {
            case "string":
                if (value.ValueKind != JsonValueKind.String)
                    throw new BusinessException($"变量「{def.Label}」{valueName}必须是文本");
                var text = value.GetString() ?? string.Empty;
                if (def.Options.Count > 0 && !def.Options.Contains(text, StringComparer.Ordinal))
                    throw new BusinessException($"变量「{def.Label}」{valueName}不在可选值范围内");
                break;
            case "number":
                if (value.ValueKind != JsonValueKind.Number || !value.TryGetDecimal(out _))
                    throw new BusinessException($"变量「{def.Label}」{valueName}必须是数字");
                break;
            case "boolean":
                if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    throw new BusinessException($"变量「{def.Label}」{valueName}必须是布尔值");
                break;
            case "list":
                if (value.ValueKind != JsonValueKind.Array)
                    throw new BusinessException($"变量「{def.Label}」{valueName}必须是多值数组");
                foreach (var item in value.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.String)
                        throw new BusinessException($"变量「{def.Label}」{valueName}的每一项必须是文本");
                    var itemText = item.GetString() ?? string.Empty;
                    if (def.Options.Count > 0 && !def.Options.Contains(itemText, StringComparer.Ordinal))
                        throw new BusinessException($"变量「{def.Label}」{valueName}包含不在可选范围内的值：{itemText}");
                }
                break;
            default:
                throw new BusinessException($"变量「{def.Label}」类型不支持");
        }
    }

    /// <summary>
    /// 解析并校验手动发起的申请变量：只允许变量定义清单内的键（允许表单自动发起扩展字段时保留额外键），
    /// 缺失必填且无默认值时报错，缺失可选且配置默认值时回填默认值，值按类型与选项严格校验，空值视为未填写并省略。
    /// 流程未配置变量定义时不做约束，保持历史流程兼容。
    /// </summary>
    /// <param name="defs">流程申请变量定义列表。</param>
    /// <param name="variablesJson">请求提交的申请变量 JSON。</param>
    /// <param name="allowExtra">是否允许定义清单之外的字段（单据自动发起时为 true）。</param>
    /// <returns>规范化后的申请变量 JSON 对象；无任何字段时返回 "{}"。</returns>
    private static string NormalizeAndValidateStartVariables(List<ApprovalVariableDefModel> defs, string? variablesJson, bool allowExtra)
    {
        if (defs.Count == 0) return NormalizeVariablesJson(variablesJson) ?? "{}";
        var raw = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(variablesJson))
        {
            try
            {
                using var doc = JsonDocument.Parse(variablesJson);
                if (doc.RootElement.ValueKind != JsonValueKind.Object) throw new BusinessException("申请变量必须是 JSON 对象");
                foreach (var property in doc.RootElement.EnumerateObject()) raw[property.Name] = property.Value.Clone();
            }
            catch (JsonException)
            {
                throw new BusinessException("申请变量 JSON 格式不正确");
            }
        }

        var result = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        if (allowExtra)
        {
            foreach (var entry in raw)
            {
                if (!IsEmptyVariableValue(entry.Value)) result[entry.Key] = entry.Value.Clone();
            }
        }

        var defKeys = defs.Select(x => x.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!allowExtra)
        {
            foreach (var key in raw.Keys)
            {
                if (!defKeys.Contains(key))
                    throw new BusinessException($"变量 {key} 未在流程变量定义中");
            }
        }

        foreach (var def in defs)
        {
            if (raw.TryGetValue(def.Key, out var rawValue) && !IsEmptyVariableValue(rawValue))
            {
                ValidateVariableValue(def, rawValue, "取值");
                result[def.Key] = rawValue.Clone();
                continue;
            }

            if (def.DefaultValue is not null)
            {
                ValidateVariableValue(def, def.DefaultValue.Value, "默认值");
                result[def.Key] = def.DefaultValue.Value.Clone();
                continue;
            }

            if (def.Required) throw new BusinessException($"请填写「{def.Label}」");
        }

        return JsonSerializer.Serialize(result, JsonOptions);
    }

    /// <summary>
    /// 解析并校验图形化流程拓扑：校验节点与连线的唯一标识、类型、数量与端点引用，校验唯一开始节点与至少一个结束节点；
    /// 逐节点规范化审批模式、审批人类型与范围、驳回规则、提醒渠道、抄送与回调；校验条件网关出边条件与所有边条件字段必须在申请变量定义中；
    /// 校验从开始节点可到达结束节点。返回规范化后的图模型。
    /// </summary>
    /// <param name="graphJson">图拓扑 JSON 文本。</param>
    /// <param name="defs">流程申请变量定义列表（用于条件字段与运算符类型校验）。</param>
    /// <param name="validateUsers">是否校验成员用户存在且启用。</param>
    /// <returns>规范化后的图流程模型。</returns>
    private async Task<ApprovalGraphModel> ParseAndValidateGraphAsync(string graphJson, List<ApprovalVariableDefModel> defs, bool validateUsers)
    {
        ApprovalGraphModel? graph;
        try
        {
            graph = JsonSerializer.Deserialize<ApprovalGraphModel>(graphJson, JsonOptions);
        }
        catch (JsonException)
        {
            throw new BusinessException("流程图形 JSON 格式不正确");
        }

        if (graph is null || graph.Nodes is null || graph.Nodes.Count == 0)
            throw new BusinessException("流程图至少需要一个开始节点和一个结束节点");
        if (graph.Nodes.Count > 80) throw new BusinessException("流程节点数量不能超过 80");
        if (graph.Edges is null) graph.Edges = [];

        var nodeIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var allUserIds = new HashSet<long>();
        var startCount = 0;
        var endCount = 0;
        foreach (var node in graph.Nodes)
        {
            node.Id = (node.Id ?? string.Empty).Trim();
            if (!GraphElementIdPattern.IsMatch(node.Id)) throw new BusinessException($"节点标识 {node.Id} 格式不正确");
            if (!nodeIds.Add(node.Id)) throw new BusinessException($"节点标识 {node.Id} 重复");
            node.Type = (node.Type ?? string.Empty).Trim().ToLowerInvariant();
            if (!GraphNodeTypes.Contains(node.Type)) throw new BusinessException($"节点类型不支持：{node.Type}");
            node.Props ??= new GraphNodePropsModel();
            node.Name = (node.Name ?? string.Empty).Trim();
            node.Name = node.Type switch
            {
                "start" => node.Name.Length == 0 ? "开始" : node.Name,
                "end" => node.Name.Length == 0 ? "结束" : node.Name,
                "condition" => node.Name.Length == 0 ? "条件网关" : node.Name,
                "parallel" => node.Name.Length == 0 ? "并行网关" : node.Name,
                _ => node.Name
            };
            if (node.Name.Length == 0) throw new BusinessException("审批节点名称不能为空");
            if (node.Name.Length > 128) throw new BusinessException($"节点 {node.Name} 名称不能超过 128 个字符");
            if (node.Props.Remark is { Length: > 500 }) throw new BusinessException($"节点 {node.Name} 的说明不能超过 500 个字符");

            switch (node.Type)
            {
                case "start":
                    startCount++;
                    node.Props.BizType = string.IsNullOrWhiteSpace(node.Props.BizType) ? null : node.Props.BizType.Trim().ToLowerInvariant();
                    if (node.Props.BizType is { Length: > 64 }) throw new BusinessException("开始节点绑定的单据类型长度不能超过 64");
                    if (node.Props.FormId is <= 0) node.Props.FormId = null;
                    if (node.Props.MenuId is <= 0) node.Props.MenuId = null;
                    break;
                case "end":
                    endCount++;
                    node.Props.EndStrategy = string.IsNullOrWhiteSpace(node.Props.EndStrategy) ? "auto" : node.Props.EndStrategy.Trim().ToLowerInvariant();
                    if (node.Props.EndStrategy != "auto") throw new BusinessException("结束策略仅支持自动结束");
                    break;
                case "condition":
                    node.Props.ApproveMode = "single";
                    break;
                case "parallel":
                    node.Props.ParallelStrategy = string.IsNullOrWhiteSpace(node.Props.ParallelStrategy) ? "all" : node.Props.ParallelStrategy.Trim().ToLowerInvariant();
                    if (node.Props.ParallelStrategy != "all") throw new BusinessException("并行策略仅支持全部完成汇聚");
                    if (node.Props.GroupNo is < 0) node.Props.GroupNo = null;
                    break;
                case "approval":
                    NormalizeGraphApprovalProps(node, allUserIds, defs);
                    break;
            }
        }

        if (startCount != 1) throw new BusinessException("流程图必须且只能有一个开始节点");
        if (endCount < 1) throw new BusinessException("流程图至少需要一个结束节点");

        var edgeIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var edgePairs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (graph.Edges.Count > 200) throw new BusinessException("流程连线数量不能超过 200");
        foreach (var edge in graph.Edges)
        {
            edge.Id = (edge.Id ?? string.Empty).Trim();
            if (!GraphElementIdPattern.IsMatch(edge.Id)) throw new BusinessException($"连线标识 {edge.Id} 格式不正确");
            if (!edgeIds.Add(edge.Id)) throw new BusinessException($"连线标识 {edge.Id} 重复");
            edge.Source = (edge.Source ?? string.Empty).Trim();
            edge.Target = (edge.Target ?? string.Empty).Trim();
            if (!nodeIds.Contains(edge.Source) || !nodeIds.Contains(edge.Target))
                throw new BusinessException($"连线 {edge.Id} 的起点或终点节点不存在");
            if (string.Equals(edge.Source, edge.Target, StringComparison.OrdinalIgnoreCase))
                throw new BusinessException($"连线 {edge.Id} 不能连接节点自身");
            if (!edgePairs.Add($"{edge.Source}>{edge.Target}")) throw new BusinessException($"节点 {edge.Source} 到 {edge.Target} 存在重复连线");
            edge.Name = string.IsNullOrWhiteSpace(edge.Name) ? null : edge.Name.Trim();
            if (edge.Name is { Length: > 128 }) throw new BusinessException($"连线 {edge.Id} 名称不能超过 128 个字符");
            if (edge.Condition is not null)
            {
                edge.Condition.Logic = "and";
                edge.Condition.Conditions ??= [];
                foreach (var rule in edge.Condition.Conditions)
                {
                    NormalizeAndValidateEdgeRule(rule, edge.Id, defs);
                }
            }
        }

        if (graph.Edges.Count == 0) throw new BusinessException("流程图至少需要一条连线");
        foreach (var node in graph.Nodes.Where(x => x.Type == "condition"))
        {
            var outEdges = graph.Edges.Where(x => string.Equals(x.Source, node.Id, StringComparison.OrdinalIgnoreCase)).ToList();
            if (outEdges.Count == 0) throw new BusinessException($"条件网关 {node.Name} 至少需要一条出边");
            var defaultCount = outEdges.Count(x => x.Condition is null || x.Condition.Conditions.Count == 0);
            if (defaultCount > 1) throw new BusinessException($"条件网关 {node.Name} 最多只能有一条无条件默认出边");
        }

        foreach (var node in graph.Nodes.Where(x => x.Type is "approval" or "start"))
        {
            var outEdges = graph.Edges.Where(x => string.Equals(x.Source, node.Id, StringComparison.OrdinalIgnoreCase)).ToList();
            if (outEdges.Count == 0) throw new BusinessException($"节点 {node.Name} 至少需要一条出边");
        }

        // 从开始节点检查可达性，至少能到达一个结束节点，避免画出永远走不到结束的断头流程。
        var startNode = graph.Nodes.First(x => x.Type == "start");
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { startNode.Id };
        var pending = new Queue<string>();
        pending.Enqueue(startNode.Id);
        var reachEnd = false;
        while (pending.Count > 0)
        {
            var current = pending.Dequeue();
            var currentNode = graph.Nodes.First(x => string.Equals(x.Id, current, StringComparison.OrdinalIgnoreCase));
            if (currentNode.Type == "end") reachEnd = true;
            foreach (var edge in graph.Edges.Where(x => string.Equals(x.Source, current, StringComparison.OrdinalIgnoreCase)))
            {
                if (visited.Add(edge.Target)) pending.Enqueue(edge.Target);
            }
        }

        if (!reachEnd) throw new BusinessException("流程图缺少从开始到结束的完整路径");

        if (validateUsers && allUserIds.Count > 0)
        {
            // 允许跨租户引用平台超级管理员账号：清除租户过滤后仅保留当前租户用户与超级管理员，避免租户内发起人解析不到跨租户超管。
            var validCount = await _db.Queryable<SysUser>()
                .ClearFilter()
                .Where(x => allUserIds.Contains(x.Id) && !x.IsDeleted && x.Status == 1
                    && (x.TenantId == TenantContext.CurrentTenantId || x.IsSuperAdmin))
                .CountAsync();
            if (validCount != allUserIds.Count) throw new BusinessException("流程节点中存在不存在或已禁用的用户");
        }

        return graph;
    }

    /// <summary>
    /// 规范化单个审批节点的扩展属性：审批模式、比例阈值、审批人类型与范围（成员至少一人或角色至少一个）、
    /// 驳回规则（仅支持终止流程）、待办提醒渠道、抄送配置与审批完成回调配置。
    /// </summary>
    /// <param name="node">审批节点模型。</param>
    /// <param name="allUserIds">收集节点涉及的成员用户主键，供统一有效性校验。</param>
    /// <param name="defs">流程申请变量定义，用于校验字段级权限字段是否存在。</param>
    private static void NormalizeGraphApprovalProps(GraphNodeModel node, HashSet<long> allUserIds, List<ApprovalVariableDefModel> defs)
    {
        var props = node.Props;
        props.ApproveMode = string.IsNullOrWhiteSpace(props.ApproveMode) ? "single" : props.ApproveMode.Trim().ToLowerInvariant();
        if (props.ApproveMode is not ("single" or "any" or "all" or "ratio"))
            throw new BusinessException($"审批节点 {node.Name} 的审批模式不支持：{props.ApproveMode}");
        if (props.ApproveMode == "ratio")
        {
            props.ApproveRatio ??= 0.6;
            if (props.ApproveRatio <= 0 || props.ApproveRatio > 1)
                throw new BusinessException($"审批节点 {node.Name} 的通过比例必须在 0 到 1 之间");
            props.ApproveRatio = Math.Round(props.ApproveRatio.Value, 4);
        }
        else
        {
            props.ApproveRatio = null;
        }

        props.AssigneeType = string.IsNullOrWhiteSpace(props.AssigneeType) ? "member" : props.AssigneeType.Trim().ToLowerInvariant();
        if (!GraphAssigneeTypes.Contains(props.AssigneeType))
            throw new BusinessException($"审批节点 {node.Name} 的审批人类型不支持：{props.AssigneeType}");
        props.AssigneeIds = (props.AssigneeIds ?? []).Where(x => x > 0).Distinct().ToList();
        props.RoleCodes = (props.RoleCodes ?? []).Select(x => (x ?? string.Empty).Trim()).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (props.RoleCodes.Any(x => x.Length > 64)) throw new BusinessException($"审批节点 {node.Name} 的角色编码长度不能超过 64");
        if (props.AssigneeType == "member" && props.AssigneeIds.Count == 0)
            throw new BusinessException($"审批节点 {node.Name} 至少需要选择一名审批成员");
        if (props.AssigneeType == "role" && props.RoleCodes.Count == 0)
            throw new BusinessException($"审批节点 {node.Name} 至少需要选择一个审批角色");
        if (props.AssigneeType == "form_variable")
        {
            props.AssigneeVariable = (props.AssigneeVariable ?? string.Empty).Trim();
            if (props.AssigneeVariable.Length == 0)
                throw new BusinessException($"审批节点 {node.Name} 的审批人类型为表单变量时必须选择审批人变量");
            if (defs.Count > 0 && !defs.Any(x => string.Equals(x.Key, props.AssigneeVariable, StringComparison.OrdinalIgnoreCase)))
                throw new BusinessException($"审批节点 {node.Name} 的审批人变量「{props.AssigneeVariable}」未在申请变量中定义");
        }
        else
        {
            props.AssigneeVariable = null;
        }

        // 依次审批与无审批人策略：默认自动通过，指定人处理时必须配置有效兜底审批人并纳入用户有效性校验。
        props.Sequential = props.Sequential == true;
        props.NoApproverPolicy = string.IsNullOrWhiteSpace(props.NoApproverPolicy) ? "auto_approve" : props.NoApproverPolicy.Trim().ToLowerInvariant();
        if (props.NoApproverPolicy is not ("auto_approve" or "assign_user"))
            throw new BusinessException($"审批节点 {node.Name} 的无审批人策略仅支持 auto_approve 或 assign_user");
        if (props.NoApproverPolicy == "assign_user")
        {
            if (props.NoApproverUserId is null || props.NoApproverUserId <= 0)
                throw new BusinessException($"审批节点 {node.Name} 的无审批人策略为指定人处理时必须选择兜底审批人");
            allUserIds.Add(props.NoApproverUserId.Value);
        }
        else
        {
            props.NoApproverUserId = null;
        }

        props.RejectRule = string.IsNullOrWhiteSpace(props.RejectRule) ? "terminate" : props.RejectRule.Trim().ToLowerInvariant();
        if (props.RejectRule != "terminate") throw new BusinessException($"审批节点 {node.Name} 的驳回规则仅支持终止流程");

        props.NotifyChannels = (props.NotifyChannels ?? ["site"]).Select(x => (x ?? string.Empty).Trim().ToLowerInvariant()).Where(x => x.Length > 0).Distinct().ToList();
        if (props.NotifyChannels.Count == 0) props.NotifyChannels.Add("site");
        if (props.NotifyChannels.Any(x => !GraphNotifyChannels.Contains(x)))
            throw new BusinessException($"审批节点 {node.Name} 的待办提醒渠道仅支持站内信、短信、邮件");

        props.CcType = string.IsNullOrWhiteSpace(props.CcType) ? "member" : props.CcType.Trim().ToLowerInvariant();
        if (props.CcType is not ("member" or "role")) throw new BusinessException($"审批节点 {node.Name} 的抄送人类型不支持：{props.CcType}");
        props.CcIds = (props.CcIds ?? []).Where(x => x > 0).Distinct().ToList();
        props.CcRoles = (props.CcRoles ?? []).Select(x => (x ?? string.Empty).Trim()).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        foreach (var id in props.AssigneeIds.Concat(props.CcIds)) allUserIds.Add(id);

        // 超时处理配置：未启用动作时清空小时数；启用动作必须配置 0 到 720 之间的超时小时数。
        props.TimeoutAction = string.IsNullOrWhiteSpace(props.TimeoutAction) ? "none" : props.TimeoutAction.Trim().ToLowerInvariant();
        if (props.TimeoutAction is not ("none" or "remind" or "auto_approve" or "auto_reject"))
            throw new BusinessException($"审批节点 {node.Name} 的超时处理动作仅支持 none、remind、auto_approve 或 auto_reject");
        if (props.TimeoutAction == "none")
        {
            props.TimeoutHours = null;
        }
        else
        {
            if (props.TimeoutHours is null || props.TimeoutHours <= 0 || props.TimeoutHours > 720)
                throw new BusinessException($"审批节点 {node.Name} 启用超时处理时，超时小时数必须大于 0 且不超过 720");
            props.TimeoutHours = Math.Round(props.TimeoutHours.Value, 4);
        }

        // 字段级权限：字段必须在流程申请变量中定义且同一节点不重复配置，级别仅支持 hidden 与 readonly。
        var normalizedPermissions = new List<GraphFieldPermissionModel>();
        var seenPermissionFields = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in props.FieldPermissions ?? [])
        {
            var field = (item.Field ?? string.Empty).Trim();
            if (field.Length == 0) continue;
            var access = string.IsNullOrWhiteSpace(item.Access) ? "readonly" : item.Access.Trim().ToLowerInvariant();
            if (access is not ("hidden" or "readonly"))
                throw new BusinessException($"审批节点 {node.Name} 的字段权限级别仅支持 hidden 或 readonly");
            if (defs.Count > 0)
            {
                var def = defs.FirstOrDefault(x => string.Equals(x.Key, field, StringComparison.OrdinalIgnoreCase))
                    ?? throw new BusinessException($"审批节点 {node.Name} 的字段权限字段「{field}」未在申请变量中定义");
                field = def.Key;
            }

            if (!seenPermissionFields.Add(field))
                throw new BusinessException($"审批节点 {node.Name} 的字段权限字段「{field}」重复");
            normalizedPermissions.Add(new GraphFieldPermissionModel { Field = field, Access = access });
        }

        props.FieldPermissions = normalizedPermissions;

        if (props.Callback is not null)
        {
            var cb = props.Callback;
            cb.Method = string.IsNullOrWhiteSpace(cb.Method) ? "POST" : cb.Method.Trim().ToUpperInvariant();
            if (cb.Enabled)
            {
                if (!GraphCallbackMethods.Contains(cb.Method))
                    throw new BusinessException($"审批节点 {node.Name} 的回调请求方法仅支持 GET/POST/PUT/DELETE");
                cb.Url = (cb.Url ?? string.Empty).Trim();
                if (cb.Url.Length == 0) throw new BusinessException($"审批节点 {node.Name} 启用回调时接口地址不能为空");
                if (cb.Url.Length > 500) throw new BusinessException($"审批节点 {node.Name} 的回调接口地址不能超过 500 个字符");
                if (!cb.Url.StartsWith('/') && !cb.Url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !cb.Url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                    throw new BusinessException($"审批节点 {node.Name} 的回调接口地址需以 / 或 http(s):// 开头");
                if (cb.Headers is { Length: > 2000 }) throw new BusinessException($"审批节点 {node.Name} 的回调请求头不能超过 2000 个字符");
                if (cb.Body is { Length: > 4000 }) throw new BusinessException($"审批节点 {node.Name} 的回调请求体不能超过 4000 个字符");
            }
        }
    }

    /// <summary>
    /// 规范化并校验单条边条件：字段必填且必须在申请变量定义中，运算符在白名单内且与变量类型匹配，
    /// 比较值不可为空，in 运算符的目标值必须是数组。校验失败抛出业务异常。
    /// </summary>
    /// <param name="rule">边条件规则。</param>
    /// <param name="edgeId">所属连线标识（错误提示用）。</param>
    /// <param name="defs">流程申请变量定义列表。</param>
    private static void NormalizeAndValidateEdgeRule(ApprovalConditionRuleModel rule, string edgeId, List<ApprovalVariableDefModel> defs)
    {
        rule.Field = (rule.Field ?? string.Empty).Trim();
        rule.Operator = string.IsNullOrWhiteSpace(rule.Operator) ? "eq" : rule.Operator.Trim().ToLowerInvariant();
        if (rule.Field.Length == 0) throw new BusinessException($"连线 {edgeId} 的条件字段不能为空");
        if (!ApprovalConditionEvaluator.Operators.Contains(rule.Operator))
            throw new BusinessException($"连线 {edgeId} 的条件运算符不支持：{rule.Operator}");
        if (rule.Value is null || rule.Value.Value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
            throw new BusinessException($"连线 {edgeId} 的条件比较值不能为空");
        if (rule.Operator == "in" && rule.Value.Value.ValueKind != JsonValueKind.Array)
            throw new BusinessException($"连线 {edgeId} 的 in 条件比较值必须是数组");
        var def = defs.FirstOrDefault(x => string.Equals(x.Key, rule.Field, StringComparison.OrdinalIgnoreCase))
            ?? throw new BusinessException($"连线 {edgeId} 的条件字段「{rule.Field}」未在申请变量中定义");
        rule.Field = def.Key;
        var allowed = def.Type switch
        {
            "number" => new[] { "eq", "ne", "gt", "gte", "lt", "lte", "in" },
            "boolean" => new[] { "eq", "ne" },
            "list" => new[] { "eq", "ne", "contains", "in" },
            _ => new[] { "eq", "ne", "contains", "in" }
        };
        if (!allowed.Contains(rule.Operator))
            throw new BusinessException($"连线 {edgeId} 的字段「{def.Label}」类型 {def.Type} 不支持运算符 {rule.Operator}");
        if (rule.Operator is "gt" or "gte" or "lt" or "lte" && rule.Value.Value.ValueKind != JsonValueKind.Number)
            throw new BusinessException($"连线 {edgeId} 的数值比较条件值必须是数字");
    }

    /// <summary>
    /// 由图形化流程生成兼容历史接口的 nodes_json：仅提取审批节点，按图节点顺序输出名称、签核模式与成员列表，
    /// 供流程列表展示标签以及历史读取方兼容使用；图流程运行时仍以 graph_json 为准。
    /// </summary>
    /// <param name="graph">规范化后的图模型。</param>
    /// <returns>兼容节点 JSON 字符串。</returns>
    private static string BuildLegacyNodesJsonFromGraph(ApprovalGraphModel graph)
    {
        var nodes = new List<ApprovalNode>();
        foreach (var node in graph.Nodes.Where(x => x.Type == "approval"))
        {
            var mode = MapGraphApproveMode(node.Props.ApproveMode);
            nodes.Add(new ApprovalNode
            {
                Name = node.Name,
                Mode = mode,
                ApproveRatio = mode == "ratio" ? node.Props.ApproveRatio ?? 0.6 : null,
                Approvers = (node.Props.AssigneeIds ?? []).Where(x => x > 0).Distinct().ToList(),
                Cc = (node.Props.CcIds ?? []).Where(x => x > 0).Distinct().ToList(),
                Condition = null
            });
        }

        return JsonSerializer.Serialize(nodes, JsonOptions);
    }

    /// <summary>
    /// 将图审批模式映射为兼容任务/节点模式：single 与 any 均映射为 any（任一通过即推进），all 与 ratio 保持不变。
    /// </summary>
    /// <param name="mode">图审批模式。</param>
    /// <returns>任务/节点使用的签核方式字符串。</returns>
    private static string MapGraphApproveMode(string? mode) => (mode ?? "single").Trim().ToLowerInvariant() switch
    {
        "all" => "all",
        "ratio" => "ratio",
        _ => "any"
    };

    /// <summary>
    /// 计算流程 DTO 返回的申请变量定义 JSON：已存储定义优先规范化返回；
    /// 历史无变量定义且非图流程时，根据节点条件字段推导只读兼容定义（required=false，类型按比较值推断）。
    /// </summary>
    /// <param name="flow">流程实体。</param>
    /// <returns>申请变量定义 JSON 数组字符串。</returns>
    private static string ResolveFlowVariableDefsJson(SysApprovalFlow flow)
    {
        if (!string.IsNullOrWhiteSpace(flow.VariableDefsJson))
        {
            try
            {
                return JsonSerializer.Serialize(ParseAndNormalizeVariableDefs(flow.VariableDefsJson), JsonOptions);
            }
            catch (BusinessException)
            {
                // 历史异常数据按无定义处理，由保存流程时重新规范化，避免详情接口整体报错。
                return "[]";
            }
        }

        if (HasGraph(flow.GraphJson)) return "[]";
        List<ApprovalNode>? nodes;
        try
        {
            nodes = JsonSerializer.Deserialize<List<ApprovalNode>>(flow.NodesJson, JsonOptions);
        }
        catch (JsonException)
        {
            nodes = null;
        }

        var result = new List<ApprovalVariableDefModel>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var node in nodes ?? [])
        {
            if (node?.Condition is null || string.IsNullOrWhiteSpace(node.Condition.Field)) continue;
            var field = node.Condition.Field.Trim();
            if (!seen.Add(field)) continue;
            var type = node.Condition.Value?.ValueKind switch
            {
                JsonValueKind.Number => "number",
                JsonValueKind.True or JsonValueKind.False => "boolean",
                JsonValueKind.Array => "list",
                _ => "string"
            };
            result.Add(new ApprovalVariableDefModel
            {
                Key = field,
                Label = field,
                Type = type,
                Required = false,
                Options = []
            });
        }

        return JsonSerializer.Serialize(result, JsonOptions);
    }

    /// <summary>
    /// 图形化流程发起入口：解析校验图拓扑与申请变量（未知键、必填、类型、选项严格校验；单据自动发起允许扩展字段与默认值回填），
    /// 在事务内创建实例、提交记录并从开始节点出边推进图流程，事务提交后发送待办/抄送/结果通知并执行完成回调。
    /// </summary>
    /// <param name="flow">流程实体（已确认启用）。</param>
    /// <param name="request">发起请求。</param>
    /// <param name="userId">申请人用户主键。</param>
    /// <param name="account">申请人账号。</param>
    /// <param name="userName">申请人显示姓名。</param>
    /// <param name="allowExtraVariables">是否允许申请变量包含定义清单之外的字段（系统自动发起场景为 true）。</param>
    /// <returns>新建的审批实例 DTO。</returns>
    private async Task<ApprovalInstanceDto> StartGraphAsync(SysApprovalFlow flow, StartApprovalRequest request, long userId, string account, string userName, bool allowExtraVariables = false)
    {
        var defs = ParseStoredVariableDefsOrThrow(flow.VariableDefsJson);
        var graph = await ParseAndValidateGraphAsync(flow.GraphJson!, defs, validateUsers: false);
        // 发起人自选审批人：校验自选节点均已选择且所选用户为当前租户有效启用用户。
        var selectedApproversJson = await ValidateInitiatorSelectedApproversAsync(graph, request.SelectedApprovers);
        var (bizType, bizId) = _bizAssociationService.NormalizeOptionalLink(request.BizType, request.BizId);
        if (bizType is not null && bizId.HasValue)
        {
            await _bizAssociationService.EnsureAccessAsync(bizType, bizId);
        }

        var allowExtra = allowExtraVariables || !string.IsNullOrWhiteSpace(bizType);
        var variablesJson = NormalizeAndValidateStartVariables(defs, request.VariablesJson, allowExtra);
        var variables = ParseVariables(variablesJson);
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
        var ctx = new GraphRunContext();
        var startNode = graph.Nodes.First(x => x.Type == "start");
        await _db.Ado.BeginTranAsync();
        try
        {
            instance.Id = await _db.Insertable(instance).ExecuteReturnBigIdentityAsync();
            await _db.Insertable(new SysApprovalRecord
            {
                InstanceId = instance.Id,
                NodeIndex = 0,
                NodeId = startNode.Id,
                NodeName = "发起申请",
                OperatorId = userId,
                OperatorName = instance.ApplicantName,
                Action = "submit",
                Comment = instance.Content,
                ActionTime = now,
                CreateBy = account,
                CreateTime = now
            }).ExecuteCommandAsync();
            var startEdges = EvaluateGraphEdges(graph.Edges.Where(x => string.Equals(x.Source, startNode.Id, StringComparison.OrdinalIgnoreCase)).ToList(), variables);
            await RunGraphAsync(instance, graph, variables, startEdges.Select(x => (x.Target, (string?)x.Id)).ToList(), account, now, ctx);
            await EnsureGraphInstanceCompletionAsync(instance, account, now, ctx);
            instance.UpdateBy = account;
            instance.UpdateTime = now;
            await _db.Updateable(instance).ExecuteCommandAsync();
            await _db.Ado.CommitTranAsync();
        }
        catch
        {
            await _db.Ado.RollbackTranAsync();
            throw;
        }

        if (instance.Status == 1)
        {
            await NotifyUserAsync(instance.ApplicantId, $"[审批通过] {instance.Title}", $"流程：{flow.Name}，审批完成，无待处理节点", instance.Id, account, now, "approval", instance.BizType, instance.BizId);
            await TryPublishStatusChangedAsync(instance, userId, instance.ApplicantName, now);
        }
        else
        {
            if (ctx.ActivatedNodes.Count > 0)
            {
                await NotifyPendingAsync(instance.Id, "approval-todo", $"[审批待办] {instance.Title}", $"流程：{flow.Name}，申请人：{instance.ApplicantName}", instance.BizType, instance.BizId);
            }

            await NotifyGraphCcAsync(instance, ctx, account, now);
        }

        await ExecuteGraphCallbacksAsync(ctx, instance, variables, account, now);
        return ToInstanceDto(instance);
    }

    /// <summary>
    /// 图形化流程任务处理入口：按任务 node_id 定位审批节点，驳回直接终止整单并关闭全部待办与令牌；
    /// 通过时按审批模式（single/any 一人通过、all 全部通过、ratio 达到比例）判断节点推进，
    /// 推进后沿出边执行图路由，直至结束或进入下一审批节点；事务提交后发送通知、抄送、回调与状态变更事件。
    /// </summary>
    /// <param name="task">当前审批任务。</param>
    /// <param name="instance">所属审批实例。</param>
    /// <param name="flow">流程定义实体。</param>
    /// <param name="userId">操作人用户主键。</param>
    /// <param name="account">操作人账号。</param>
    /// <param name="userName">操作人显示姓名。</param>
    /// <param name="request">处理结果。</param>
    /// <returns>最新审批详情。</returns>
    private async Task<ApprovalDetailDto> HandleGraphTaskAsync(SysApprovalTask task, SysApprovalInstance instance, SysApprovalFlow flow, long userId, string account, string userName, HandleApprovalRequest request)
    {
        var defs = ParseStoredVariableDefsOrThrow(flow.VariableDefsJson);
        var graph = await ParseAndValidateGraphAsync(flow.GraphJson!, defs, validateUsers: false);
        var node = graph.Nodes.FirstOrDefault(x => string.Equals(x.Id, task.NodeId, StringComparison.OrdinalIgnoreCase))
            ?? throw new BusinessException("审批流程节点配置异常");
        if (node.Type != "approval") throw new BusinessException("审批流程节点配置异常");
        var variables = ParseVariables(instance.VariablesJson);
        var now = DateTime.Now;
        var operatorName = string.IsNullOrWhiteSpace(userName) ? account : userName;
        var comment = request.Comment?.Trim();
        var ctx = new GraphRunContext();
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
                NodeId = node.Id,
                NodeName = task.NodeName,
                OperatorId = userId,
                OperatorName = operatorName,
                Action = request.Approved ? "approve" : "reject",
                Comment = comment,
                ActionTime = now,
                CreateBy = account,
                CreateTime = now
            }).ExecuteCommandAsync();

            if (request.Approved && node.Props.Sequential)
            {
                // 依次审批：当前审批人通过后，按审批人顺序取出下一位生成待办，不关闭节点也不推进图。
                var sequentialAssignees = await ResolveGraphAssigneesAsync(node, instance);
                var approvedCount = await _db.Queryable<SysApprovalTask>()
                    .Where(x => x.InstanceId == instance.Id && x.NodeId == node.Id && x.Status == 1 && !x.IsDeleted)
                    .CountAsync();
                if (approvedCount < sequentialAssignees.Count)
                {
                    var nextAssignee = sequentialAssignees[approvedCount];
                    var nextSequentialTask = new SysApprovalTask
                    {
                        InstanceId = instance.Id,
                        NodeIndex = task.NodeIndex,
                        NodeId = node.Id,
                        NodeName = node.Name,
                        AssigneeId = nextAssignee.Id,
                        AssigneeName = nextAssignee.Name,
                        Status = 0,
                        Mode = MapGraphApproveMode(node.Props.ApproveMode),
                        CreateBy = account,
                        CreateTime = now
                    };
                    await ApplyTaskAssignmentAsync(nextSequentialTask, nextAssignee.Id, nextAssignee.Name, now);
                    ApplyTaskTimeout(nextSequentialTask, node.Props.TimeoutHours, node.Props.TimeoutAction, now);
                    await _db.Insertable(nextSequentialTask).ExecuteCommandAsync();
                    ctx.ActivatedNodes.Add(node);
                    sequentialWaiting = true;
                }
            }

            if (!request.Approved)
            {
                // 驳回规则为终止流程：关闭所有待办任务与执行令牌并整单驳回。
                await ClosePendingTasksAsync(instance.Id, null, account, now, task.Id);
                await _db.Updateable<SysApprovalToken>()
                    .SetColumns(x => new SysApprovalToken { Status = 2, UpdateBy = account, UpdateTime = now })
                    .Where(x => x.InstanceId == instance.Id && x.Status != 2 && !x.IsDeleted)
                    .ExecuteCommandAsync();
                instance.Status = 2;
            }
            else if (!sequentialWaiting)
            {
                var progress = await GetGraphNodeProgressAsync(instance.Id, node.Id, node);
                var mode = MapGraphApproveMode(node.Props.ApproveMode);
                var advance = mode switch
                {
                    "ratio" => progress.Approved >= progress.Required,
                    "all" => progress.Pending == 0,
                    _ => true
                };
                if (advance)
                {
                    await ClosePendingTasksAsync(instance.Id, task.NodeIndex, account, now, task.Id);
                    await _db.Updateable<SysApprovalToken>()
                        .SetColumns(x => new SysApprovalToken { Status = 2, UpdateBy = account, UpdateTime = now })
                        .Where(x => x.InstanceId == instance.Id && x.NodeId == node.Id && x.Status == 1 && !x.IsDeleted)
                        .ExecuteCommandAsync();
                    if (node.Props.Callback?.Enabled == true) ctx.Callbacks.Add(node);
                    var outEdges = EvaluateGraphEdges(
                        graph.Edges.Where(x => string.Equals(x.Source, node.Id, StringComparison.OrdinalIgnoreCase)).ToList(),
                        variables);
                    await RunGraphAsync(instance, graph, variables, outEdges.Select(x => (x.Target, (string?)x.Id)).ToList(), account, now, ctx);
                    await EnsureGraphInstanceCompletionAsync(instance, account, now, ctx);
                }
            }

            instance.UpdateBy = account;
            instance.UpdateTime = now;
            await _db.Updateable(instance).ExecuteCommandAsync();
            await _db.Ado.CommitTranAsync();
            finalStatus = instance.Status;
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
        else
        {
            if (ctx.ActivatedNodes.Count > 0)
            {
                await NotifyPendingAsync(instance.Id, "approval-todo", $"[审批待办] {instance.Title}", $"流程：{instance.FlowName}，审批人：{operatorName}", instance.BizType, instance.BizId);
            }

            await NotifyGraphCcAsync(instance, ctx, account, now);
        }

        await ExecuteGraphCallbacksAsync(ctx, instance, variables, account, now);
        if (finalStatus is 1 or 2)
        {
            await TryPublishStatusChangedAsync(instance, userId, operatorName, now);
        }

        return await GetDetailAsync(instance.Id, userId, true);
    }

    /// <summary>
    /// 沿图拓扑推进流程：从入口集合逐节点执行路由——开始节点沿出边前进，条件网关按条件命中或默认边选择分支并记录未命中跳过，
    /// 并行网关依据入边到达令牌判断分叉与汇聚，审批节点解析审批人生成待办并停留等待，结束节点终止当前分支。
    /// 每次进入审批节点创建待办任务与等待令牌并记录待通知节点，供事务提交后统一发送消息。
    /// </summary>
    /// <param name="instance">审批实例。</param>
    /// <param name="graph">规范化图模型。</param>
    /// <param name="variables">申请变量字典。</param>
    /// <param name="entries">起始进入的节点与来源连线集合。</param>
    /// <param name="account">操作账号。</param>
    /// <param name="now">操作时间。</param>
    /// <param name="ctx">推进上下文。</param>
    private async Task RunGraphAsync(
        SysApprovalInstance instance,
        ApprovalGraphModel graph,
        Dictionary<string, JsonElement> variables,
        List<(string NodeId, string? FromEdge)> entries,
        string account,
        DateTime now,
        GraphRunContext ctx)
    {
        var nodesById = graph.Nodes.ToDictionary(x => x.Id, StringComparer.OrdinalIgnoreCase);
        var outEdges = graph.Edges.GroupBy(x => x.Source, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);
        var inEdges = graph.Edges.GroupBy(x => x.Target, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<(string NodeId, string? FromEdge)>(entries);
        var steps = 0;
        while (queue.Count > 0)
        {
            if (++steps > 800) throw new BusinessException("流程存在循环或跳转过多，无法推进");
            var (nodeId, fromEdge) = queue.Dequeue();
            if (!nodesById.TryGetValue(nodeId, out var node)) continue;
            var outs = outEdges.TryGetValue(node.Id, out var outList) ? outList : [];
            var ins = inEdges.TryGetValue(node.Id, out var inList) ? inList : [];
            var legacyIndex = graph.Nodes.FindIndex(x => string.Equals(x.Id, node.Id, StringComparison.OrdinalIgnoreCase));
            if (legacyIndex < 0) legacyIndex = 0;
            switch (node.Type)
            {
                case "start":
                    foreach (var edge in EvaluateGraphEdges(outs, variables)) queue.Enqueue((edge.Target, edge.Id));
                    break;
                case "end":
                    // 分支到达结束节点：不生成令牌，待所有分支无活跃令牌时由完成检测统一置为通过。
                    break;
                case "condition":
                {
                    var selected = SelectGraphConditionEdge(outs, variables);
                    if (selected is null)
                    {
                        await InsertGraphSkipRecordAsync(instance, node, legacyIndex, "条件不满足，未命中任何分支", account, now);
                    }
                    else
                    {
                        queue.Enqueue((selected.Target, selected.Id));
                    }

                    break;
                }
                case "parallel":
                {
                    if (ins.Count > 1)
                    {
                        // 汇聚：按入边分别记录到达令牌，所有入边到达后合并为单一流转并继续出边。
                        var edgeKey = fromEdge ?? string.Empty;
                        var existing = await _db.Queryable<SysApprovalToken>()
                            .Where(x => x.InstanceId == instance.Id && x.NodeId == node.Id && x.Status == 0 && !x.IsDeleted)
                            .ToListAsync();
                        if (!existing.Any(x => string.Equals(x.FromEdge ?? string.Empty, edgeKey, StringComparison.OrdinalIgnoreCase)))
                        {
                            await _db.Insertable(new SysApprovalToken
                            {
                                InstanceId = instance.Id,
                                NodeId = node.Id,
                                FromEdge = edgeKey,
                                Status = 0,
                                NodeName = node.Name,
                                CreateBy = account,
                                CreateTime = now
                            }).ExecuteCommandAsync();
                            existing.Add(new SysApprovalToken { FromEdge = edgeKey });
                        }

                        var arrived = existing.Select(x => x.FromEdge ?? string.Empty).ToHashSet(StringComparer.OrdinalIgnoreCase);
                        if (ins.All(e => arrived.Contains(e.Id)))
                        {
                            await _db.Updateable<SysApprovalToken>()
                                .SetColumns(x => new SysApprovalToken { Status = 2, UpdateBy = account, UpdateTime = now })
                                .Where(x => x.InstanceId == instance.Id && x.NodeId == node.Id && x.Status == 0 && !x.IsDeleted)
                                .ExecuteCommandAsync();
                            foreach (var edge in EvaluateGraphEdges(outs, variables)) queue.Enqueue((edge.Target, edge.Id));
                        }
                    }
                    else
                    {
                        // 分叉或单进单出：沿全部满足条件的出边并行推进。
                        foreach (var edge in EvaluateGraphEdges(outs, variables)) queue.Enqueue((edge.Target, edge.Id));
                    }

                    break;
                }
                case "approval":
                {
                    var assignees = await ResolveGraphAssigneesAsync(node, instance);
                    if (assignees.Count == 0)
                    {
                        // 无审批人全局策略：assign_user 使用配置兜底审批人，否则自动通过并记录跳过轨迹。
                        var policy = string.IsNullOrWhiteSpace(node.Props.NoApproverPolicy) ? "auto_approve" : node.Props.NoApproverPolicy.Trim().ToLowerInvariant();
                        if (policy == "assign_user" && node.Props.NoApproverUserId is > 0)
                        {
                            var fallback = await FindValidUserOptionAsync(node.Props.NoApproverUserId.Value);
                            if (fallback.HasValue) assignees = [fallback.Value];
                        }

                        if (assignees.Count == 0)
                        {
                            await InsertGraphSkipRecordAsync(instance, node, legacyIndex, "未解析到有效审批人，自动通过", account, now);
                            foreach (var edge in EvaluateGraphEdges(outs, variables)) queue.Enqueue((edge.Target, edge.Id));
                            break;
                        }
                    }

                    var mode = MapGraphApproveMode(node.Props.ApproveMode);
                    // 依次审批节点首次仅生成首位审批人的待办，后续由处理逻辑逐人推进。
                    var activeAssignees = node.Props.Sequential ? assignees.Take(1).ToList() : assignees;
                    foreach (var assignee in activeAssignees)
                    {
                        var task = new SysApprovalTask
                        {
                            InstanceId = instance.Id,
                            NodeIndex = legacyIndex,
                            NodeId = node.Id,
                            NodeName = node.Name,
                            AssigneeId = assignee.Id,
                            AssigneeName = assignee.Name,
                            Status = 0,
                            Mode = mode,
                            CreateBy = account,
                            CreateTime = now
                        };
                        // 命中生效委托时改派代理人并记录委托来源；按节点配置写入超时截止时间与超时动作。
                        await ApplyTaskAssignmentAsync(task, assignee.Id, assignee.Name, now);
                        ApplyTaskTimeout(task, node.Props.TimeoutHours, node.Props.TimeoutAction, now);
                        await _db.Insertable(task).ExecuteCommandAsync();
                    }

                    await _db.Insertable(new SysApprovalToken
                    {
                        InstanceId = instance.Id,
                        NodeId = node.Id,
                        FromEdge = fromEdge,
                        Status = 1,
                        NodeName = node.Name,
                        CreateBy = account,
                        CreateTime = now
                    }).ExecuteCommandAsync();
                    instance.CurrentNode = legacyIndex;
                    ctx.ActivatedNodes.Add(node);
                    var ccIds = await ResolveGraphCcUsersAsync(node, instance);
                    if (ccIds.Count > 0) ctx.CcNodes.Add((node, ccIds));
                    break;
                }
            }
        }
    }

    /// <summary>
    /// 检查图流程是否已无任何活跃或等待令牌：若全部分支均结束且实例仍在审批中，则将实例置为已通过（Status = 1）。
    /// </summary>
    /// <param name="instance">审批实例。</param>
    /// <param name="account">操作账号。</param>
    /// <param name="now">操作时间。</param>
    /// <param name="ctx">推进上下文。</param>
    private async Task EnsureGraphInstanceCompletionAsync(SysApprovalInstance instance, string account, DateTime now, GraphRunContext ctx)
    {
        if (instance.Status != 0) return;
        var activeCount = await _db.Queryable<SysApprovalToken>()
            .Where(x => x.InstanceId == instance.Id && (x.Status == 0 || x.Status == 1) && !x.IsDeleted)
            .CountAsync();
        if (activeCount == 0)
        {
            instance.Status = 1;
            instance.UpdateBy = account;
            instance.UpdateTime = now;
            ctx.AutoCompleted = true;
        }
    }

    /// <summary>
    /// 判断连线条件是否满足：无条件边直接通过；有条件边要求全部规则均满足（AND）。
    /// </summary>
    /// <param name="condition">边条件模型。</param>
    /// <param name="variables">申请变量字典。</param>
    /// <returns>满足返回 true。</returns>
    private static bool IsGraphEdgeConditionSatisfied(GraphEdgeConditionModel? condition, Dictionary<string, JsonElement> variables)
    {
        if (condition is null || condition.Conditions is null || condition.Conditions.Count == 0) return true;
        return condition.Conditions.All(rule => ApprovalConditionEvaluator.IsSatisfied(rule.Field, rule.Operator, rule.Value, variables));
    }

    /// <summary>
    /// 过滤出当前可走的出边集合：按连线定义顺序返回所有条件满足（或无条件）的出边。
    /// </summary>
    /// <param name="edges">节点的出边列表。</param>
    /// <param name="variables">申请变量字典。</param>
    /// <returns>可流转连线列表。</returns>
    private static List<GraphEdgeModel> EvaluateGraphEdges(List<GraphEdgeModel> edges, Dictionary<string, JsonElement> variables)
        => edges.Where(edge => IsGraphEdgeConditionSatisfied(edge.Condition, variables)).ToList();

    /// <summary>
    /// 条件网关选边：按定义顺序优先命中满足条件的有条件边，全部未命中时回退到第一条无条件默认边；均无则返回 null。
    /// </summary>
    /// <param name="edges">条件网关出边列表。</param>
    /// <param name="variables">申请变量字典。</param>
    /// <returns>命中的连线或 null。</returns>
    private static GraphEdgeModel? SelectGraphConditionEdge(List<GraphEdgeModel> edges, Dictionary<string, JsonElement> variables)
    {
        GraphEdgeModel? defaultEdge = null;
        foreach (var edge in edges)
        {
            var hasCondition = edge.Condition is not null && edge.Condition.Conditions.Count > 0;
            if (!hasCondition)
            {
                defaultEdge ??= edge;
                continue;
            }

            if (IsGraphEdgeConditionSatisfied(edge.Condition, variables)) return edge;
        }

        return defaultEdge;
    }

    /// <summary>
    /// 解析审批节点的审批人：member 取指定成员中未删除且启用的用户；role 取角色编码下启用角色关联的启用用户；
    /// initiator 取发起人本人。返回按用户主键升序的 (用户主键, 显示姓名) 列表。
    /// </summary>
    /// <param name="node">审批节点。</param>
    /// <param name="instance">审批实例（提供发起人）。</param>
    /// <returns>有效审批人列表。</returns>
    private async Task<List<(long Id, string Name)>> ResolveGraphAssigneesAsync(GraphNodeModel node, SysApprovalInstance instance)
    {
        var ids = await ResolveGraphAssigneeIdsAsync(node, instance);
        if (ids.Count == 0) return [];
        // 清除租户过滤以兼容超级管理员跨租户发起审批时“发起人本人”审批人解析，仅允许当前租户用户与超级管理员。
        var users = await _db.Queryable<SysUser>()
            .ClearFilter()
            .Where(x => ids.Contains(x.Id) && !x.IsDeleted && x.Status == 1
                && (x.TenantId == TenantContext.CurrentTenantId || x.IsSuperAdmin))
            .Select(x => new { x.Id, x.Name, x.Account })
            .ToListAsync();
        var userMap = users.ToDictionary(x => x.Id);
        var ordered = new List<(long Id, string Name)>();
        foreach (var id in ids)
        {
            if (!userMap.TryGetValue(id, out var user)) continue;
            ordered.Add((user.Id, string.IsNullOrWhiteSpace(user.Name) ? user.Account : user.Name));
        }

        return ordered;
    }

    /// <summary>
    /// 解析审批节点抄送人用户主键：支持 member 指定成员与 role 角色编码，按用户启用状态过滤并排除申请人本人。
    /// </summary>
    /// <param name="node">审批节点。</param>
    /// <param name="instance">审批实例。</param>
    /// <returns>抄送用户主键列表。</returns>
    private async Task<List<long>> ResolveGraphCcUsersAsync(GraphNodeModel node, SysApprovalInstance instance)
    {
        var ids = await ResolveGraphUserIdsAsync(node.Props.CcType, node.Props.CcIds, node.Props.CcRoles, instance);
        if (ids.Count == 0) return [];
        var valid = await _db.Queryable<SysUser>()
            .ClearFilter()
            .Where(x => ids.Contains(x.Id) && !x.IsDeleted && x.Status == 1
                && (x.TenantId == TenantContext.CurrentTenantId || x.IsSuperAdmin))
            .Select(x => x.Id)
            .ToListAsync();
        return valid.Where(id => id != instance.ApplicantId).Distinct().ToList();
    }

    /// <summary>
    /// 按类型解析用户主键集合：member 直接使用成员主键；role 查询启用角色并取关联用户；initiator 返回发起人。
    /// 角色查询结果为空时审批节点会走无审批人自动通过或跳过逻辑。
    /// </summary>
    /// <param name="type">用户解析类型（member/role/initiator）。</param>
    /// <param name="memberIds">指定成员主键集合。</param>
    /// <param name="roleCodes">指定角色编码集合。</param>
    /// <param name="instance">审批实例。</param>
    /// <returns>用户主键集合。</returns>
    private async Task<HashSet<long>> ResolveGraphUserIdsAsync(string? type, List<long>? memberIds, List<string>? roleCodes, SysApprovalInstance instance)
    {
        var ids = new HashSet<long>();
        var normalized = (type ?? "member").Trim().ToLowerInvariant();
        if (normalized == "initiator")
        {
            ids.Add(instance.ApplicantId);
        }
        else if (normalized == "role")
        {
            var codes = (roleCodes ?? []).Select(x => x.Trim()).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (codes.Count > 0)
            {
                var roleIds = await _db.Queryable<SysRole>()
                    .Where(x => !x.IsDeleted && x.Status == 1 && codes.Contains(x.Code))
                    .Select(x => x.Id)
                    .ToListAsync();
                if (roleIds.Count > 0)
                {
                    var userIds = await _db.Queryable<SysUserRole>()
                        .Where(x => roleIds.Contains(x.RoleId))
                        .Select(x => x.UserId)
                        .ToListAsync();
                    foreach (var id in userIds) ids.Add(id);
                }
            }
        }
        else
        {
            foreach (var id in memberIds ?? [])
            {
                if (id > 0) ids.Add(id);
            }
        }

        return ids;
    }

    /// <summary>
    /// 统计图审批节点处理进度：按实例与 node_id 汇总未删除且未关闭（Status != 3）的任务总数与已通过数，并按审批模式计算所需通过人数。
    /// </summary>
    /// <param name="instanceId">审批实例主键。</param>
    /// <param name="nodeId">图节点标识。</param>
    /// <param name="node">审批节点模型。</param>
    /// <returns>总任务数、已通过数、待处理数与所需通过数。</returns>
    private async Task<(int Total, int Approved, int Pending, int Required)> GetGraphNodeProgressAsync(long instanceId, string nodeId, GraphNodeModel node)
    {
        var tasks = await _db.Queryable<SysApprovalTask>()
            .Where(x => x.InstanceId == instanceId && x.NodeId == nodeId && !x.IsDeleted && x.Status != 3)
            .ToListAsync();
        var total = tasks.Count;
        var approved = tasks.Count(x => x.Status == 1);
        var pending = tasks.Count(x => x.Status == 0);
        var mode = MapGraphApproveMode(node.Props.ApproveMode);
        var required = mode == "ratio"
            ? Math.Max(1, (int)Math.Ceiling(total * (node.Props.ApproveRatio ?? 0.6)))
            : mode == "all" ? total : 1;
        return (total, approved, pending, required);
    }

    /// <summary>
    /// 写入图流程系统跳过记录：记录操作人为“系统”、动作 skip 与原因，便于详情时间线追溯网关/自动跳过。
    /// </summary>
    /// <param name="instance">审批实例。</param>
    /// <param name="node">节点模型。</param>
    /// <param name="nodeIndex">节点兼容下标。</param>
    /// <param name="comment">跳过原因。</param>
    /// <param name="account">操作账号。</param>
    /// <param name="now">操作时间。</param>
    private async Task InsertGraphSkipRecordAsync(SysApprovalInstance instance, GraphNodeModel node, int nodeIndex, string comment, string account, DateTime now)
    {
        await _db.Insertable(new SysApprovalRecord
        {
            InstanceId = instance.Id,
            NodeIndex = nodeIndex,
            NodeId = node.Id,
            NodeName = node.Name,
            OperatorId = 0,
            OperatorName = "系统",
            Action = "skip",
            Comment = comment,
            ActionTime = now,
            CreateBy = account,
            CreateTime = now
        }).ExecuteCommandAsync();
    }

    /// <summary>
    /// 向图流程本次推进新激活节点的抄送人发送抄送站内消息：逐个节点按解析结果发送，跳过申请人本人。
    /// </summary>
    /// <param name="instance">审批实例。</param>
    /// <param name="ctx">推进上下文。</param>
    /// <param name="account">操作账号。</param>
    /// <param name="now">操作时间。</param>
    private async Task NotifyGraphCcAsync(SysApprovalInstance instance, GraphRunContext ctx, string account, DateTime now)
    {
        foreach (var (node, userIds) in ctx.CcNodes)
        {
            foreach (var ccId in userIds.Distinct())
            {
                if (ccId == instance.ApplicantId) continue;
                await RecordCcAsync(instance, instance.CurrentNode, node.Name, ccId, account, now);
                await NotifyUserAsync(ccId, $"[审批抄送] {instance.Title}", $"流程：{instance.FlowName}，节点：{node.Name}，申请人：{instance.ApplicantName}", instance.Id, account, now, "approval", instance.BizType, instance.BizId);
            }
        }
    }

    /// <summary>
    /// 执行审批完成回调：对本次推进中通过且启用回调的节点发送 HTTP 请求，请求头与请求体支持 ${instanceId}、${bizId}、
    /// ${nodeId}、${title} 及申请变量占位符替换；回调失败或地址非法仅记录告警，不影响已提交的审批结果。
    /// </summary>
    /// <param name="ctx">推进上下文。</param>
    /// <param name="instance">审批实例。</param>
    /// <param name="variables">申请变量字典。</param>
    /// <param name="account">操作账号。</param>
    /// <param name="now">操作时间。</param>
    private async Task ExecuteGraphCallbacksAsync(GraphRunContext ctx, SysApprovalInstance instance, Dictionary<string, JsonElement> variables, string account, DateTime now)
    {
        if (ctx.Callbacks.Count == 0) return;
        var baseUrl = Environment.GetEnvironmentVariable("ApprovalCallbackBaseUrl");
        foreach (var node in ctx.Callbacks)
        {
            var cb = node.Props.Callback;
            if (cb?.Enabled != true || string.IsNullOrWhiteSpace(cb.Url)) continue;
            try
            {
                var url = cb.Url.Trim();
                if (url.StartsWith('/'))
                {
                    var root = string.IsNullOrWhiteSpace(baseUrl) ? "http://localhost:5080" : baseUrl.TrimEnd('/');
                    url = root + url;
                }

                if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                {
                    _logger.LogWarning("审批完成回调地址不合法 InstanceId={InstanceId} NodeId={NodeId} Url={Url}", instance.Id, node.Id, cb.Url);
                    continue;
                }

                using var request = new HttpRequestMessage(new HttpMethod(string.IsNullOrWhiteSpace(cb.Method) ? "POST" : cb.Method.ToUpperInvariant()), uri);
                if (!string.IsNullOrWhiteSpace(cb.Headers))
                {
                    foreach (var line in cb.Headers.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                    {
                        var index = line.IndexOf(':');
                        if (index <= 0) continue;
                        var name = line[..index].Trim();
                        var value = ReplaceGraphCallbackVariables(line[(index + 1)..].Trim(), instance, node, variables);
                        if (name.Length > 0) request.Headers.TryAddWithoutValidation(name, value);
                    }
                }

                if (!string.Equals(request.Method.Method, "GET", StringComparison.OrdinalIgnoreCase))
                {
                    request.Content = new StringContent(
                        ReplaceGraphCallbackVariables(cb.Body ?? string.Empty, instance, node, variables),
                        Encoding.UTF8,
                        "application/json");
                }

                using var response = await GraphCallbackHttpClient.SendAsync(request);
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("审批完成回调返回非成功状态 InstanceId={InstanceId} NodeId={NodeId} Status={Status}", instance.Id, node.Id, (int)response.StatusCode);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "审批完成回调执行失败 InstanceId={InstanceId} NodeId={NodeId}", instance.Id, node.Id);
            }
        }
    }

    /// <summary>
    /// 替换回调模板变量：支持内置 ${instanceId}、${bizId}、${bizType}、${nodeId}、${title}、${flowName}、${applicantName}
    /// 与申请变量 ${变量名}，未命中的占位符保持原样。
    /// </summary>
    /// <param name="template">模板文本。</param>
    /// <param name="instance">审批实例。</param>
    /// <param name="node">节点模型。</param>
    /// <param name="variables">申请变量字典。</param>
    /// <returns>替换后的文本。</returns>
    private static string ReplaceGraphCallbackVariables(string template, SysApprovalInstance instance, GraphNodeModel node, Dictionary<string, JsonElement> variables)
    {
        if (string.IsNullOrEmpty(template)) return string.Empty;
        var result = template
            .Replace("${instanceId}", instance.Id.ToString(CultureInfo.InvariantCulture))
            .Replace("${bizId}", instance.BizId?.ToString(CultureInfo.InvariantCulture) ?? string.Empty)
            .Replace("${bizType}", instance.BizType ?? string.Empty)
            .Replace("${nodeId}", node.Id)
            .Replace("${title}", instance.Title)
            .Replace("${flowName}", instance.FlowName)
            .Replace("${applicantName}", instance.ApplicantName);
        foreach (var entry in variables)
        {
            result = result.Replace("${" + entry.Key + "}", ApprovalConditionEvaluator.ScalarText(entry.Value));
        }

        return result;
    }
}
