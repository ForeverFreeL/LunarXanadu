// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/Monitor/CustomJobHandlerService.cs
// 主要职责：管理管理员在页面配置的自定义任务处理器（sys_job_handler）：提供列表查询、新增、编辑、删除，
//           向定时任务/后台任务合并处理器元数据（字段定义、风险等级、参数示例），并在执行任务时把任务参数
//           按 payload_template 中的 {{字段名}} 占位符渲染为基础执行器的最终参数后委托给内置/插件处理器执行。
// 安全说明：基础执行器只能选择内置或插件处理器，禁止自定义处理器互相嵌套；高风险基础执行器要求高级任务权限。
// ------------------------------------------------------------
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Framework.Monitor;

/// <summary>
/// 自定义任务处理器应用服务：负责 sys_job_handler 的增删改查与运行期解析执行。
/// 自定义处理器通过 “基础执行器 + 参数字段定义 + 参数模板” 三部分配置，使管理员能够零代码扩展任务类型；
/// 风险等级始终继承自基础执行器，不能通过自定义名称降级绕过高级任务权限。
/// </summary>
public class CustomJobHandlerService
{
    /// <summary>自定义处理器编码正则：小写字母开头，仅允许小写字母、数字、下划线和短横线，长度 2-64。</summary>
    private static readonly Regex CodeRegex = new("^[a-z][a-z0-9_-]{1,63}$", RegexOptions.Compiled);
    /// <summary>字段键名正则：字母或下划线开头，仅允许字母、数字和下划线。</summary>
    private static readonly Regex FieldKeyRegex = new("^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.Compiled);
    /// <summary>字段整值占位符正则：整个字符串仅包含 {{字段名}} 时替换为字段原始类型值（数字、布尔、对象等）。</summary>
    private static readonly Regex ExactPlaceholderRegex = new(@"^\s*\{\{\s*([A-Za-z_][A-Za-z0-9_]*)\s*\}\}\s*$", RegexOptions.Compiled);
    /// <summary>字段文本内嵌占位符正则：字符串任意位置出现 {{字段名}} 时替换为字段字符串表示。</summary>
    private static readonly Regex InlinePlaceholderRegex = new(@"\{\{\s*([A-Za-z_][A-Za-z0-9_]*)\s*\}\}", RegexOptions.Compiled);
    /// <summary>允许的参数字段输入类型集合。</summary>
    private static readonly HashSet<string> AllowedFieldTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "string", "textarea", "number", "boolean", "select", "json"
    };
    /// <summary>JSON 序列化选项：camelCase 属性名、忽略大小写读取、保留中文原文，用于字段定义与模板序列化。</summary>
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>SqlSugar 数据库客户端，用于读写 sys_job_handler 表。</summary>
    private readonly ISqlSugarClient _db;
    /// <summary>任务处理器注册表，用于校验基础执行器存在性与继承风险等级。</summary>
    private readonly TaskHandlerRegistry _registry;
    /// <summary>当前登录用户，用于判断自定义处理器定义是否需要高级任务权限。</summary>
    private readonly ICurrentUser _currentUser;
    /// <summary>权限服务，用于校验非超级管理员是否拥有 system:job:advanced 权限。</summary>
    private readonly PermissionService _permissionService;
    /// <summary>结构化日志记录器，记录模板解析失败、基础执行器不可用等告警。</summary>
    private readonly ILogger<CustomJobHandlerService> _logger;

    /// <summary>注入数据库客户端、处理器注册表、当前用户、权限服务与日志记录器。</summary>
    public CustomJobHandlerService(
        ISqlSugarClient db,
        TaskHandlerRegistry registry,
        ICurrentUser currentUser,
        PermissionService permissionService,
        ILogger<CustomJobHandlerService> logger)
    {
        _db = db;
        _registry = registry;
        _currentUser = currentUser;
        _permissionService = permissionService;
        _logger = logger;
    }

    /// <summary>分页/列表查询全部未删除自定义处理器，可按编码、名称、基础执行器与说明关键字过滤，按排序值与主键升序返回。</summary>
    public async Task<List<CustomJobHandlerDto>> GetAllAsync(string? keyword = null)
    {
        var key = keyword?.Trim();
        var list = await _db.Queryable<SysJobHandler>()
            .Where(x => !x.IsDeleted)
            .WhereIF(!string.IsNullOrWhiteSpace(key), x =>
                x.Code.Contains(key!) ||
                x.Name.Contains(key!) ||
                x.BaseHandler.Contains(key!) ||
                (x.Description != null && x.Description.Contains(key!)))
            .OrderBy(x => x.Sort)
            .OrderBy(x => x.Id)
            .ToListAsync();
        return list.Select(ToDto).ToList();
    }

    /// <summary>按主键查询未删除自定义处理器详情；不存在或已删除时抛出 404 业务异常。</summary>
    public async Task<CustomJobHandlerDto> GetAsync(long id) => ToDto(await FindAsync(id));

    /// <summary>
    /// 返回启用且基础执行器可用的自定义处理器元数据列表，用于合并到定时任务与后台任务的处理器下拉；
    /// 基础执行器因插件停用或卸载不可用时跳过该自定义处理器，避免页面选择后无法执行。
    /// </summary>
    public async Task<List<TaskHandlerDto>> GetEnabledHandlersAsync()
    {
        var list = await _db.Queryable<SysJobHandler>()
            .Where(x => !x.IsDeleted && x.Status == 1)
            .OrderBy(x => x.Sort)
            .OrderBy(x => x.Id)
            .ToListAsync();
        var result = new List<TaskHandlerDto>();
        foreach (var entity in list)
        {
            if (!_registry.TryGetMeta(entity.BaseHandler, out var baseMeta))
            {
                _logger.LogWarning("自定义任务处理器基础执行器不可用 Code={Code} Base={Base}", entity.Code, entity.BaseHandler);
                continue;
            }

            result.Add(new TaskHandlerDto
            {
                Name = entity.Code,
                Description = BuildDescription(entity),
                Category = string.IsNullOrWhiteSpace(entity.Category) ? "自定义" : entity.Category.Trim(),
                RiskLevel = baseMeta.RiskLevel,
                PayloadExample = "{}",
                Fields = DeserializeFields(entity.FieldsJson),
                IsCustom = true
            });
        }

        return result;
    }

    /// <summary>
    /// 按编码查询启用自定义处理器的元数据：基础执行器不可用时抛出业务异常说明原因；
    /// 处理器不存在、已停用或已删除时返回 null；风险等级继承基础执行器。
    /// </summary>
    public async Task<TaskHandlerMeta?> GetMetaAsync(string code)
    {
        var entity = await FindEnabledByCodeAsync(code);
        if (entity is null)
        {
            return null;
        }

        if (!_registry.TryGetMeta(entity.BaseHandler, out var baseMeta))
        {
            throw new BusinessException($"自定义处理器 {entity.Code} 的基础执行器不存在或未启用：{entity.BaseHandler}");
        }

        return new TaskHandlerMeta(
            entity.Code,
            BuildDescription(entity),
            string.IsNullOrWhiteSpace(entity.Category) ? "自定义" : entity.Category.Trim(),
            baseMeta.RiskLevel,
            "{}",
            DeserializeFields(entity.FieldsJson).AsReadOnly(),
            false);
    }

    /// <summary>
    /// 新增自定义任务处理器：校验编码格式与冲突（不得与内置/插件或其他自定义处理器重复）、基础执行器存在且允许当前用户使用、
    /// 参数模板为合法 JSON 对象、字段定义合法；校验通过后写入 sys_job_handler 并返回主键。
    /// </summary>
    public async Task<long> CreateAsync(CustomJobHandlerSaveRequest request, string account)
    {
        var code = request.Code?.Trim() ?? string.Empty;
        if (!CodeRegex.IsMatch(code))
        {
            throw new BusinessException("处理器编码需以小写字母开头，仅允许小写字母、数字、下划线和短横线，长度 2-64");
        }

        if (_registry.TryGetMeta(code, out _))
        {
            throw new BusinessException($"处理器编码 {code} 已被内置或插件处理器占用");
        }

        if (await _db.Queryable<SysJobHandler>().AnyAsync(x => x.Code == code && !x.IsDeleted))
        {
            throw new BusinessException($"处理器编码 {code} 已存在");
        }

        var baseMeta = RequireBaseHandler(request.BaseHandler);
        await EnsureRiskAllowedAsync(baseMeta);
        var template = NormalizeTemplate(request.PayloadTemplate);
        var fields = NormalizeFields(request.Fields);
        var now = DateTime.Now;
        var entity = new SysJobHandler
        {
            Code = code,
            Name = RequireName(request.Name),
            Description = NormalizeText(request.Description),
            Category = NormalizeCategory(request.Category),
            BaseHandler = baseMeta.Name,
            PayloadTemplate = template,
            FieldsJson = SerializeFields(fields),
            Status = request.Status == 1 ? 1 : 0,
            Sort = request.Sort,
            Remark = NormalizeText(request.Remark),
            CreateBy = account,
            CreateTime = now
        };
        return await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
    }

    /// <summary>
    /// 编辑自定义任务处理器：编码创建后不可修改；重新校验基础执行器、权限、参数模板与字段定义后覆盖配置，
    /// 记录更新人与更新时间；不改变任务历史记录与主键。
    /// </summary>
    public async Task UpdateAsync(long id, CustomJobHandlerSaveRequest request, string account)
    {
        var entity = await FindAsync(id);
        var requestedCode = request.Code?.Trim() ?? string.Empty;
        if (!string.Equals(entity.Code, requestedCode, StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessException("自定义任务处理器编码创建后不可修改");
        }

        var baseMeta = RequireBaseHandler(request.BaseHandler);
        await EnsureRiskAllowedAsync(baseMeta);
        var template = NormalizeTemplate(request.PayloadTemplate);
        var fields = NormalizeFields(request.Fields);
        entity.Name = RequireName(request.Name);
        entity.Description = NormalizeText(request.Description);
        entity.Category = NormalizeCategory(request.Category);
        entity.BaseHandler = baseMeta.Name;
        entity.PayloadTemplate = template;
        entity.FieldsJson = SerializeFields(fields);
        entity.Status = request.Status == 1 ? 1 : 0;
        entity.Sort = request.Sort;
        entity.Remark = NormalizeText(request.Remark);
        entity.UpdateBy = account;
        entity.UpdateTime = DateTime.Now;
        await _db.Updateable(entity).ExecuteCommandAsync();
    }

    /// <summary>
    /// 删除自定义任务处理器：采用物理删除以便释放唯一编码，便于后续重新创建相同编码的配置；
    /// 历史上已引用该编码的定时任务执行时会因找不到处理器而失败，需用户同步调整任务处理器。
    /// </summary>
    public async Task DeleteAsync(long id)
    {
        _ = await FindAsync(id);
        if (DeleteModeContext.UseSoftDelete)
        {
            await _db.Updateable<SysJobHandler>()
                .SetColumns(x => new SysJobHandler { IsDeleted = true })
                .Where(x => x.Id == id && !x.IsDeleted)
                .ExecuteCommandAsync();
            return;
        }
        await _db.Deleteable<SysJobHandler>().Where(x => x.Id == id).ExecuteCommandAsync();
    }

    /// <summary>
    /// 执行指定编码的自定义任务处理器：读取启用配置并校验基础执行器存在，调用 RenderPayload 渲染参数模板，
    /// 再委托基础执行器执行并返回其执行结果；处理器不存在/停用、基础执行器缺失或模板非法时抛出业务异常。
    /// </summary>
    public async Task<string?> ExecuteAsync(string code, string? payload, CancellationToken cancellationToken = default)
    {
        var entity = await FindEnabledByCodeAsync(code)
            ?? throw new BusinessException($"未找到已启用的任务处理器：{code}");
        var baseHandler = _registry.Resolve(entity.BaseHandler)
            ?? throw new BusinessException($"自定义处理器 {entity.Code} 的基础执行器不存在：{entity.BaseHandler}");
        var renderedPayload = RenderPayload(entity.PayloadTemplate, payload);
        return await baseHandler.ExecuteAsync(renderedPayload, cancellationToken);
    }

    /// <summary>
    /// 渲染自定义处理器参数模板：模板为空时原样返回任务参数；模板为 JSON 对象时解析任务参数 JSON 对象并递归替换
    /// {{字段名}} 占位符——字符串恰为占位符时替换为字段原始类型值（数字、布尔、对象/数组保留类型），
    /// 字符串内嵌占位符时替换为字段文本；缺失字段替换为 null 或空字符串；渲染结果序列化为最终基础执行器参数 JSON。
    /// </summary>
    private static string? RenderPayload(string? template, string? payload)
    {
        if (string.IsNullOrWhiteSpace(template))
        {
            return string.IsNullOrWhiteSpace(payload) ? null : payload.Trim();
        }

        JsonNode? templateNode;
        try
        {
            templateNode = JsonNode.Parse(template);
        }
        catch (JsonException ex)
        {
            throw new BusinessException($"自定义处理器参数模板不是合法 JSON：{ex.Message}");
        }

        if (templateNode is not JsonObject)
        {
            throw new BusinessException("自定义处理器参数模板必须是 JSON 对象");
        }

        var parameters = new JsonObject();
        if (!string.IsNullOrWhiteSpace(payload))
        {
            JsonNode? payloadNode;
            try
            {
                payloadNode = JsonNode.Parse(payload);
            }
            catch (JsonException ex)
            {
                throw new BusinessException($"自定义处理器任务参数不是合法 JSON：{ex.Message}");
            }

            if (payloadNode is not JsonObject payloadObject)
            {
                throw new BusinessException("自定义处理器任务参数必须是 JSON 对象");
            }

            parameters = payloadObject;
        }

        var renderedNode = RenderNode(templateNode, parameters);
        return renderedNode?.ToJsonString(JsonOptions) ?? "{}";
    }

    /// <summary>
    /// 递归渲染 JSON 节点：对象逐属性渲染值，数组逐元素渲染，字符串值执行整值或内嵌占位符替换，
    /// 其他原始值（数字、布尔、null）原样返回；返回替换后的节点树。
    /// </summary>
    private static JsonNode? RenderNode(JsonNode? node, JsonObject parameters)
    {
        if (node is JsonObject obj)
        {
            foreach (var key in obj.Select(x => x.Key).ToList())
            {
                obj[key] = RenderNode(obj[key], parameters);
            }

            return obj;
        }

        if (node is JsonArray array)
        {
            for (var i = 0; i < array.Count; i++)
            {
                array[i] = RenderNode(array[i], parameters);
            }

            return array;
        }

        if (node is JsonValue value && value.TryGetValue<string>(out var text))
        {
            var exact = ExactPlaceholderRegex.Match(text);
            if (exact.Success)
            {
                var fieldKey = exact.Groups[1].Value;
                return parameters.TryGetPropertyValue(fieldKey, out var parameterValue)
                    ? parameterValue?.DeepClone()
                    : null;
            }

            if (InlinePlaceholderRegex.IsMatch(text))
            {
                var replaced = InlinePlaceholderRegex.Replace(text, match =>
                {
                    var fieldKey = match.Groups[1].Value;
                    if (!parameters.TryGetPropertyValue(fieldKey, out var parameterValue) || parameterValue is null)
                    {
                        return string.Empty;
                    }

                    if (parameterValue is JsonValue parameterString && parameterString.TryGetValue<string>(out var stringValue))
                    {
                        return stringValue;
                    }

                    return parameterValue.ToJsonString();
                });
                return JsonValue.Create(replaced);
            }
        }

        return node;
    }

    /// <summary>按编码查找启用且未删除的自定义处理器实体，编码统一转为小写匹配；不存在返回 null。</summary>
    private async Task<SysJobHandler?> FindEnabledByCodeAsync(string code)
    {
        var normalized = code?.Trim().ToLowerInvariant() ?? string.Empty;
        if (normalized.Length == 0)
        {
            return null;
        }

        return await _db.Queryable<SysJobHandler>()
            .Where(x => x.Code == normalized && !x.IsDeleted && x.Status == 1)
            .FirstAsync();
    }

    /// <summary>按主键查询未删除自定义处理器实体；不存在或已删除时抛出 404 业务异常。</summary>
    private async Task<SysJobHandler> FindAsync(long id)
    {
        var entity = await _db.Queryable<SysJobHandler>()
            .Where(x => x.Id == id && !x.IsDeleted)
            .FirstAsync();
        if (entity is null)
        {
            throw new BusinessException("自定义任务处理器不存在或已删除", 404);
        }

        return entity;
    }

    /// <summary>校验基础执行器名称并返回其元数据：去除空白后必须存在于内置/插件处理器注册表中，否则抛出业务异常。</summary>
    private TaskHandlerMeta RequireBaseHandler(string? baseHandler)
    {
        var name = baseHandler?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(name) || !_registry.TryGetMeta(name, out var meta))
        {
            throw new BusinessException($"基础执行器不存在：{name}（仅支持内置或插件任务处理器）");
        }

        return meta;
    }

    /// <summary>
    /// 校验当前用户是否允许配置指定基础执行器：基础执行器风险为 high 时，存在登录用户的场景下要求超级管理员
    /// 或具备 system:job:advanced 权限，否则抛出 403 业务异常；内部无登录上下文调用直接放行。
    /// </summary>
    private async Task EnsureRiskAllowedAsync(TaskHandlerMeta baseMeta)
    {
        if (!string.Equals(baseMeta.RiskLevel, "high", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var userId = _currentUser.UserId;
        if (userId is null || _currentUser.IsSuperAdmin)
        {
            return;
        }

        if (!await _permissionService.HasPermissionAsync(userId.Value, PermissionCodes.Job.Advanced))
        {
            throw new BusinessException($"当前账号缺少高级任务权限（{PermissionCodes.Job.Advanced}），无法配置高风险基础执行器：{baseMeta.Name}", 403);
        }
    }

    /// <summary>
    /// 校验并规范化参数模板：空白返回 null；非空时解析 JSON 并强制要求根节点为对象，
    /// 防止模板保存后运行时才暴露语法错误。
    /// </summary>
    private static string? NormalizeTemplate(string? template)
    {
        var text = template?.Trim();
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(text);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new BusinessException("参数模板必须是 JSON 对象");
            }
        }
        catch (JsonException ex)
        {
            throw new BusinessException($"参数模板不是合法 JSON：{ex.Message}");
        }

        return text;
    }

    /// <summary>
    /// 校验并规范化字段定义列表：最多 30 个字段，键名合法且不重复，显示名称非空，类型限定为
    /// string/textarea/number/boolean/select/json；下拉类型必须提供至少一个选项，非下拉类型清空选项。
    /// </summary>
    private static List<TaskHandlerFieldDto> NormalizeFields(List<TaskHandlerFieldDto>? fields)
    {
        var result = new List<TaskHandlerFieldDto>();
        if (fields is null || fields.Count == 0)
        {
            return result;
        }

        if (fields.Count > 30)
        {
            throw new BusinessException("参数表单字段最多配置 30 个");
        }

        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in fields)
        {
            var key = field.Key?.Trim() ?? string.Empty;
            if (!FieldKeyRegex.IsMatch(key))
            {
                throw new BusinessException($"字段键名不合法：{key}（需以字母或下划线开头，仅允许字母、数字和下划线）");
            }

            if (!keys.Add(key))
            {
                throw new BusinessException($"字段键名重复：{key}");
            }

            var label = field.Label?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(label))
            {
                throw new BusinessException($"字段 {key} 缺少显示名称");
            }

            var type = (field.Type ?? "string").Trim().ToLowerInvariant();
            if (!AllowedFieldTypes.Contains(type))
            {
                throw new BusinessException($"字段 {key} 的类型不支持：{field.Type}");
            }

            List<string>? options = null;
            if (type == "select")
            {
                options = (field.Options ?? new List<string>())
                    .Select(x => x?.Trim() ?? string.Empty)
                    .Where(x => x.Length > 0)
                    .Distinct(StringComparer.Ordinal)
                    .ToList();
                if (options.Count == 0)
                {
                    throw new BusinessException($"下拉字段 {key} 至少需要一个选项");
                }
            }

            result.Add(new TaskHandlerFieldDto
            {
                Key = key,
                Label = label,
                Type = type,
                Required = field.Required,
                Placeholder = NormalizeText(field.Placeholder),
                Options = options,
                Help = NormalizeText(field.Help)
            });
        }

        return result;
    }

    /// <summary>必填名称校验：去除首尾空白后不能为空，返回清洗后的文本。</summary>
    private static string RequireName(string? name)
    {
        var value = name?.Trim() ?? string.Empty;
        if (value.Length == 0)
        {
            throw new BusinessException("处理器名称不能为空");
        }

        return value;
    }

    /// <summary>规范化分类：空白统一保存为“自定义”。</summary>
    private static string NormalizeCategory(string? category)
    {
        var value = category?.Trim();
        return string.IsNullOrWhiteSpace(value) ? "自定义" : value;
    }

    /// <summary>规范化可选文本：空白统一转为 null，避免保存无意义空白字符串。</summary>
    private static string? NormalizeText(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;
    }

    /// <summary>序列化字段定义列表为 camelCase JSON 数组文本；空列表保存为 "[]"。</summary>
    private static string SerializeFields(List<TaskHandlerFieldDto> fields)
        => JsonSerializer.Serialize(fields, JsonOptions);

    /// <summary>反序列化字段定义 JSON；为空或格式异常时记录告警并返回空列表，避免单条坏配置阻断整个列表。</summary>
    private List<TaskHandlerFieldDto> DeserializeFields(string? fieldsJson)
    {
        if (string.IsNullOrWhiteSpace(fieldsJson))
        {
            return new List<TaskHandlerFieldDto>();
        }

        try
        {
            return JsonSerializer.Deserialize<List<TaskHandlerFieldDto>>(fieldsJson, JsonOptions) ?? new List<TaskHandlerFieldDto>();
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "反序列化自定义任务处理器字段定义失败");
            return new List<TaskHandlerFieldDto>();
        }
    }

    /// <summary>构建展示描述：有说明时拼接为“名称（说明）”，否则仅返回名称。</summary>
    private static string BuildDescription(SysJobHandler entity)
        => string.IsNullOrWhiteSpace(entity.Description) ? entity.Name : $"{entity.Name}（{entity.Description}）";

    /// <summary>将自定义处理器实体映射为管理端 DTO，风险等级按当前基础执行器实时解析，缺失基础执行器时按 high 安全兜底。</summary>
    private CustomJobHandlerDto ToDto(SysJobHandler x) => new()
    {
        Id = x.Id,
        Code = x.Code,
        Name = x.Name,
        Description = x.Description,
        Category = x.Category,
        BaseHandler = x.BaseHandler,
        RiskLevel = _registry.TryGetMeta(x.BaseHandler, out var baseMeta) ? baseMeta.RiskLevel : "high",
        PayloadTemplate = x.PayloadTemplate,
        Fields = DeserializeFields(x.FieldsJson),
        Status = x.Status,
        Sort = x.Sort,
        Remark = x.Remark,
        CreateTime = x.CreateTime,
        UpdateTime = x.UpdateTime
    };
}
