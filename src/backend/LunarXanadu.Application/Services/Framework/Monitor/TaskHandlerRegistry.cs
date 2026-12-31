// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/Monitor/TaskHandlerRegistry.cs
// 主要职责：统一管理任务处理器元数据与解析：内置 ITaskHandler 由依赖注入提供，插件程序集中的任务处理器
//           由 PluginTaskHandlerCatalog 动态登记；同时提供高风险处理器的权限与参数结构校验服务。
// 使用范围：定时任务（JobService）、后台任务（BackgroundTaskService）、多步骤编排与插件运行时共用。
// ------------------------------------------------------------
using System.Reflection;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using LunarXanadu.Application.Services.Framework.Auth;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Application.Services.Framework.Monitor;

/// <summary>
/// 任务处理器元数据快照：保存处理器名称、描述、分类、风险等级、参数示例与字段结构，供管理端展示、
/// 参数合法性校验和高风险权限判断使用；不直接暴露处理器实例，避免在单例目录中持有 Scoped 服务。
/// </summary>
public sealed record TaskHandlerMeta(
    string Name,
    string Description,
    string Category,
    string RiskLevel,
    string? PayloadExample,
    IReadOnlyList<TaskHandlerFieldDto> Fields,
    bool IsPlugin);

/// <summary>
/// 插件任务处理器目录（单例）：由 PluginRuntimeService 在插件加载时登记、卸载时移除插件程序集内实现了
/// ITaskHandler 且具备公共无参构造函数的处理器，统一使用 plugin-{插件编码}-{处理器名称} 作为注册名，
/// 避免与内置处理器重名；目录只保存类型与元数据，执行时按需创建实例，移除后释放插件类型引用以支持卸载。
/// </summary>
[AutoService(AutoServiceLifetime.Singleton)]
public class PluginTaskHandlerCatalog
{
    /// <summary>单个插件处理器登记项：保存处理器类型（用于执行时创建实例）与对外元数据。</summary>
    private sealed class PluginHandlerEntry
    {
        /// <summary>插件程序集中的任务处理器类型，执行任务时通过无参构造函数创建实例。</summary>
        public required Type HandlerType { get; init; }
        /// <summary>处理器对外元数据，名称已带 plugin- 前缀，字段列表来自 Core 程序集 DTO，不引用插件程序集类型。</summary>
        public required TaskHandlerDto Metadata { get; init; }
    }

    /// <summary>结构化日志记录器，记录插件任务处理器扫描失败、实例化失败等不影响加载流程的告警。</summary>
    private readonly ILogger<PluginTaskHandlerCatalog> _logger;
    /// <summary>插件编码到该插件处理器字典的映射，键忽略大小写；同一插件重复加载时整体替换。</summary>
    private readonly Dictionary<string, Dictionary<string, PluginHandlerEntry>> _pluginHandlers = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>保护插件处理器目录读写并发安全的锁对象，任务列表读取与插件加载/卸载可能并发发生。</summary>
    private readonly object _lock = new();

    /// <summary>注入日志记录器；构造阶段不扫描任何程序集，目录初始为空。</summary>
    public PluginTaskHandlerCatalog(ILogger<PluginTaskHandlerCatalog> logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// 扫描指定插件程序集并登记其中所有可用的任务处理器：跳过抽象类、接口、泛型定义、无公共无参构造函数的类型，
    /// 每个实现 ITaskHandler 的类型创建临时实例读取名称与说明（可同时实现 ITaskHandlerSchemaProvider 提供字段元数据），
    /// 注册名为 plugin-{pluginCode}-{handler.Name}，风险等级缺省为 medium；扫描异常只记录告警不抛出，避免阻断插件加载。
    /// </summary>
    public void RegisterPluginHandlers(string pluginCode, Assembly assembly)
    {
        var entries = new Dictionary<string, PluginHandlerEntry>(StringComparer.OrdinalIgnoreCase);
        Type[] types;
        try
        {
            types = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            // 部分依赖类型缺失时尽量使用已成功加载的类型继续扫描。
            types = ex.Types.Where(x => x is not null).ToArray()!;
        }

        foreach (var type in types)
        {
            if (!type.IsClass || type.IsAbstract || type.IsGenericTypeDefinition) continue;
            if (!typeof(ITaskHandler).IsAssignableFrom(type)) continue;
            if (type.GetConstructor(Type.EmptyTypes) is null)
            {
                _logger.LogWarning("插件任务处理器缺少公共无参构造函数，已跳过：{Type}", type.FullName);
                continue;
            }

            try
            {
                // 仅创建临时实例读取名称与元数据，不保存实例；执行任务时再按需创建，避免长期占用插件对象。
                if (Activator.CreateInstance(type) is not ITaskHandler handler) continue;
                var handlerName = handler.Name?.Trim();
                if (string.IsNullOrWhiteSpace(handlerName))
                {
                    _logger.LogWarning("插件任务处理器名称为空，已跳过：{Type}", type.FullName);
                    continue;
                }

                var schema = handler as ITaskHandlerSchemaProvider;
                var registeredName = $"plugin-{pluginCode}-{handlerName}";
                var metadata = new TaskHandlerDto
                {
                    Name = registeredName,
                    Description = $"{handler.Description}（插件 {pluginCode}）",
                    Category = string.IsNullOrWhiteSpace(schema?.Category) ? "扩展" : schema!.Category.Trim(),
                    RiskLevel = NormalizeRisk(schema?.RiskLevel, "medium"),
                    PayloadExample = schema?.PayloadExample,
                    Fields = CloneFields(schema?.Fields)
                };
                entries[registeredName] = new PluginHandlerEntry { HandlerType = type, Metadata = metadata };
            }
            catch (Exception ex)
            {
                // 单个处理器元数据读取失败不影响同插件其他处理器登记。
                _logger.LogWarning(ex, "扫描插件任务处理器失败：{Type}", type.FullName);
            }
        }

        lock (_lock)
        {
            _pluginHandlers[pluginCode] = entries;
        }

        if (entries.Count > 0)
        {
            _logger.LogInformation("插件任务处理器登记完成 Code={Code} Count={Count}", pluginCode, entries.Count);
        }
    }

    /// <summary>移除指定插件的全部动态任务处理器登记；在插件停用、卸载或升级前调用，释放插件程序集类型引用。</summary>
    public void RemovePluginHandlers(string pluginCode)
    {
        lock (_lock)
        {
            _pluginHandlers.Remove(pluginCode);
        }
    }

    /// <summary>返回当前所有插件任务处理器的对外 DTO 克隆列表，按名称升序排序，供合并到处理器列表接口。</summary>
    public List<TaskHandlerDto> GetHandlers()
    {
        lock (_lock)
        {
            return _pluginHandlers.Values
                .SelectMany(x => x.Values)
                .Select(x => CloneDto(x.Metadata))
                .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }

    /// <summary>按注册名查找插件处理器元数据；未登记时返回 null，供权限与参数校验使用。</summary>
    public TaskHandlerMeta? FindMeta(string registeredName)
    {
        lock (_lock)
        {
            var entry = _pluginHandlers.Values
                .SelectMany(x => x.Values)
                .FirstOrDefault(x => string.Equals(x.Metadata.Name, registeredName, StringComparison.OrdinalIgnoreCase));
            return entry is null ? null : ToMeta(entry.Metadata, isPlugin: true);
        }
    }

    /// <summary>
    /// 按注册名创建插件任务处理器实例：查找登记类型后通过无参构造函数实例化并校验实现 ITaskHandler；
    /// 未找到登记返回 null；实例化异常包装为业务异常提示具体处理器名称，由调用方转为任务失败日志。
    /// </summary>
    public ITaskHandler? CreateInstance(string registeredName)
    {
        Type? handlerType;
        lock (_lock)
        {
            handlerType = _pluginHandlers.Values
                .SelectMany(x => x.Values)
                .FirstOrDefault(x => string.Equals(x.Metadata.Name, registeredName, StringComparison.OrdinalIgnoreCase))
                ?.HandlerType;
        }

        if (handlerType is null)
        {
            return null;
        }

        try
        {
            return Activator.CreateInstance(handlerType) as ITaskHandler
                ?? throw new InvalidOperationException("类型未实现 ITaskHandler");
        }
        catch (Exception ex)
        {
            throw new BusinessException($"创建插件任务处理器失败：{registeredName}，{ex.Message}");
        }
    }

    /// <summary>把插件处理器 DTO 转为不可变元数据快照；字段列表复制为只读集合防止外部修改目录数据。</summary>
    private static TaskHandlerMeta ToMeta(TaskHandlerDto dto, bool isPlugin) => new(
        dto.Name,
        dto.Description,
        dto.Category,
        NormalizeRisk(dto.RiskLevel, "low"),
        dto.PayloadExample,
        CloneFields(dto.Fields).AsReadOnly(),
        isPlugin);

    /// <summary>规范化风险等级为 low/medium/high 小写字符串，无法识别时使用调用方指定的默认等级。</summary>
    private static string NormalizeRisk(string? riskLevel, string fallback)
    {
        var normalized = riskLevel?.Trim().ToLowerInvariant();
        return normalized is "low" or "medium" or "high" ? normalized : fallback;
    }

    /// <summary>深拷贝字段定义列表，防止目录元数据与接口返回值共享可变字段对象导致外部修改。</summary>
    private static List<TaskHandlerFieldDto> CloneFields(IReadOnlyList<TaskHandlerFieldDto>? fields)
        => fields?.Select(field => new TaskHandlerFieldDto
        {
            Key = field.Key,
            Label = field.Label,
            Type = field.Type,
            Required = field.Required,
            Placeholder = field.Placeholder,
            Options = field.Options?.ToList(),
            Help = field.Help
        }).ToList() ?? new List<TaskHandlerFieldDto>();

    /// <summary>深拷贝处理器 DTO（含字段列表），用于合并处理器清单接口返回。</summary>
    private static TaskHandlerDto CloneDto(TaskHandlerDto dto) => new()
    {
        Name = dto.Name,
        Description = dto.Description,
        Category = dto.Category,
        RiskLevel = dto.RiskLevel,
        PayloadExample = dto.PayloadExample,
        Fields = CloneFields(dto.Fields)
    };
}

/// <summary>
/// 任务处理器注册表（Scoped）：聚合当前作用域注入的内置 ITaskHandler 与单例插件处理器目录，
/// 为定时任务、后台任务和编排处理器提供统一的处理器列表、元数据查询、实例解析能力。
/// </summary>
public class TaskHandlerRegistry
{
    /// <summary>插件任务处理器目录（单例），提供动态登记处理器元数据与按需实例化。</summary>
    private readonly PluginTaskHandlerCatalog _pluginCatalog;
    /// <summary>内置任务处理器字典，按名称忽略大小写索引，实例由当前作用域创建。</summary>
    private readonly Dictionary<string, ITaskHandler> _builtinHandlers;

    /// <summary>
    /// 注入当前作用域内的全部内置处理器与插件处理器目录，并按 Name 建立忽略大小写索引。
    /// </summary>
    public TaskHandlerRegistry(IEnumerable<ITaskHandler> handlers, PluginTaskHandlerCatalog pluginCatalog)
    {
        _pluginCatalog = pluginCatalog;
        _builtinHandlers = handlers.ToDictionary(x => x.Name, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 返回所有可用处理器 DTO（内置 + 插件），按名称升序排序；内置处理器优先，名称冲突时忽略插件重复项。
    /// 对实现 ITaskHandlerSchemaProvider 的内置处理器填充分类、风险等级、参数示例与字段定义。
    /// </summary>
    public List<TaskHandlerDto> GetHandlers()
    {
        var result = _builtinHandlers.Values
            .Select(ToDto)
            .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var existing = result.Select(x => x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var plugin in _pluginCatalog.GetHandlers())
        {
            if (!existing.Contains(plugin.Name))
            {
                result.Add(plugin);
            }
        }

        return result.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>判断指定名称的处理器是否存在（内置或插件，忽略大小写），用于快速校验。</summary>
    public bool Contains(string name) => TryGetMeta(name, out _);

    /// <summary>
    /// 按名称解析处理器实例：内置处理器直接返回当前作用域实例；插件处理器从目录登记类型按需创建；
    /// 不存在时返回 null；名称空白时返回 null。
    /// </summary>
    public ITaskHandler? Resolve(string name)
    {
        var normalized = name?.Trim();
        if (string.IsNullOrEmpty(normalized))
        {
            return null;
        }

        if (_builtinHandlers.TryGetValue(normalized, out var builtin))
        {
            return builtin;
        }

        return _pluginCatalog.CreateInstance(normalized);
    }

    /// <summary>
    /// 按名称查询处理器元数据：内置处理器直接构建快照，插件处理器查询动态目录；
    /// 名称不存在或为空时返回 false，out 参数为 null。
    /// </summary>
    public bool TryGetMeta(string name, out TaskHandlerMeta meta)
    {
        var normalized = name?.Trim();
        if (!string.IsNullOrEmpty(normalized) && _builtinHandlers.TryGetValue(normalized, out var handler))
        {
            var schema = handler as ITaskHandlerSchemaProvider;
            var fields = schema?.Fields?.ToList() ?? new List<TaskHandlerFieldDto>();
            var risk = schema?.RiskLevel?.Trim().ToLowerInvariant();
            if (risk is not ("low" or "medium" or "high"))
            {
                risk = "low";
            }

            meta = new TaskHandlerMeta(
                handler.Name,
                handler.Description,
                string.IsNullOrWhiteSpace(schema?.Category) ? "基础" : schema!.Category.Trim(),
                risk,
                schema?.PayloadExample,
                fields.AsReadOnly(),
                false);
            return true;
        }

        if (!string.IsNullOrEmpty(normalized))
        {
            var pluginMeta = _pluginCatalog.FindMeta(normalized);
            if (pluginMeta is not null)
            {
                meta = pluginMeta;
                return true;
            }
        }

        meta = null!;
        return false;
    }

    /// <summary>把内置处理器实例转换为对外 DTO；实现 schema 接口时复制全部字段元数据。</summary>
    private static TaskHandlerDto ToDto(ITaskHandler handler)
    {
        var schema = handler as ITaskHandlerSchemaProvider;
        var risk = schema?.RiskLevel?.Trim().ToLowerInvariant();
        if (risk is not ("low" or "medium" or "high"))
        {
            risk = "low";
        }

        return new TaskHandlerDto
        {
            Name = handler.Name,
            Description = handler.Description,
            Category = string.IsNullOrWhiteSpace(schema?.Category) ? "基础" : schema!.Category.Trim(),
            RiskLevel = risk,
            PayloadExample = schema?.PayloadExample,
            Fields = schema?.Fields?.Select(field => new TaskHandlerFieldDto
            {
                Key = field.Key,
                Label = field.Label,
                Type = field.Type,
                Required = field.Required,
                Placeholder = field.Placeholder,
                Options = field.Options?.ToList(),
                Help = field.Help
            }).ToList() ?? new List<TaskHandlerFieldDto>()
        };
    }
}

/// <summary>
/// 任务处理器使用守卫（Scoped）：在创建、编辑、手动执行定时任务以及创建后台任务时，统一校验
/// 处理器是否存在、JSON 参数是否符合字段定义、是否具备高风险处理器所需的高级权限，
/// 并对 workflow 多步骤编排的每个子处理器递归校验，防止绕过权限直接提交高风险任务。
/// </summary>
public class TaskHandlerGuardService
{
    /// <summary>任务处理器注册表，用于查询内置与插件处理器元数据。</summary>
    private readonly TaskHandlerRegistry _registry;
    /// <summary>自定义任务处理器服务，用于查询页面配置的处理器元数据（字段、基础执行器风险等级）。</summary>
    private readonly CustomJobHandlerService _customHandlers;
    /// <summary>当前登录用户信息，用于判断超级管理员与用户编号。</summary>
    private readonly ICurrentUser _currentUser;
    /// <summary>权限服务，用于校验普通管理员是否拥有 system:job:advanced 权限。</summary>
    private readonly PermissionService _permissionService;
    /// <summary>结构化日志记录器，记录高风险处理器使用审计信息。</summary>
    private readonly ILogger<TaskHandlerGuardService> _logger;

    /// <summary>注入处理器注册表、自定义处理器服务、当前用户、权限服务与日志记录器。</summary>
    public TaskHandlerGuardService(
        TaskHandlerRegistry registry,
        CustomJobHandlerService customHandlers,
        ICurrentUser currentUser,
        PermissionService permissionService,
        ILogger<TaskHandlerGuardService> logger)
    {
        _registry = registry;
        _customHandlers = customHandlers;
        _currentUser = currentUser;
        _permissionService = permissionService;
        _logger = logger;
    }

    /// <summary>
    /// 校验当前上下文是否可以使用指定处理器与参数：首先在内置/插件处理器与自定义处理器中解析元数据并校验 JSON 参数与必填字段，
    /// 再校验高风险权限，若处理器为 workflow 则进一步解析 steps 并对每个子处理器递归校验；
    /// 校验失败抛出业务异常（不存在返回 400，缺少高级权限返回 403）。
    /// </summary>
    public async Task EnsureCanUseAsync(string handlerName, string? payload)
    {
        var name = handlerName?.Trim() ?? string.Empty;
        TaskHandlerMeta? meta;
        if (_registry.TryGetMeta(name, out var builtInMeta))
        {
            meta = builtInMeta;
        }
        else
        {
            // 内置与插件处理器未命中时查询页面配置的自定义任务处理器，停用或删除的处理器返回 null。
            meta = await _customHandlers.GetMetaAsync(name);
        }

        if (meta is null)
        {
            throw new BusinessException($"不支持的任务处理器：{name}");
        }

        ValidatePayload(meta, payload);
        await EnsureRiskAsync(meta);

        // workflow 编排器内部的步骤处理器同样可能是高风险能力，必须在保存配置时递归检查，避免绕过权限。
        if (string.Equals(meta.Name, "workflow", StringComparison.OrdinalIgnoreCase))
        {
            await ValidateWorkflowStepsAsync(payload);
        }
    }

    /// <summary>
    /// 校验处理器参数：仅对声明了字段元数据的配置化处理器强制要求 JSON 对象，逐字段检查必填项（缺失或空字符串视为未填）
    /// 与 json 类型字段合法性（支持对象/数组或可解析为合法 JSON 的字符串）；旧文本型处理器保持原有任意文本兼容。
    /// </summary>
    private static void ValidatePayload(TaskHandlerMeta meta, string? payload)
    {
        if (meta.Fields.Count == 0)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(payload))
        {
            var required = meta.Fields.FirstOrDefault(x => x.Required);
            if (required is not null)
            {
                throw new BusinessException($"任务参数缺少必填字段：{required.Label}");
            }

            return;
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(payload);
        }
        catch (JsonException ex)
        {
            throw new BusinessException($"任务参数必须是合法 JSON：{ex.Message}");
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new BusinessException("任务参数必须是 JSON 对象");
            }

            foreach (var field in meta.Fields)
            {
                var exists = root.TryGetProperty(field.Key, out var value);
                var isEmpty = !exists || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined ||
                              (value.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(value.GetString()));
                if (field.Required && isEmpty)
                {
                    throw new BusinessException($"任务参数缺少必填字段：{(string.IsNullOrWhiteSpace(field.Label) ? field.Key : field.Label)}");
                }

                if (exists && !isEmpty && string.Equals(field.Type, "json", StringComparison.OrdinalIgnoreCase))
                {
                    if (value.ValueKind == JsonValueKind.String)
                    {
                        try
                        {
                            using var nested = JsonDocument.Parse(value.GetString()!);
                        }
                        catch (JsonException)
                        {
                            throw new BusinessException($"字段「{(string.IsNullOrWhiteSpace(field.Label) ? field.Key : field.Label)}」必须是合法 JSON");
                        }
                    }
                    else if (value.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array))
                    {
                        throw new BusinessException($"字段「{(string.IsNullOrWhiteSpace(field.Label) ? field.Key : field.Label)}」必须是 JSON 对象或数组");
                    }
                }
            }
        }
    }

    /// <summary>
    /// 校验高风险处理器使用权限：风险等级为 high 且存在登录用户（非系统内部调用）时，
    /// 超级管理员直接放行，其余用户必须拥有 system:job:advanced 权限，否则抛出 403 业务异常并记录审计日志。
    /// </summary>
    private async Task EnsureRiskAsync(TaskHandlerMeta meta)
    {
        if (!string.Equals(meta.RiskLevel, "high", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var userId = _currentUser.UserId;
        if (userId is null)
        {
            // 无登录上下文的内部服务调用（如业务模块自动提交后台任务）视为系统行为，不按用户权限拦截。
            return;
        }

        if (_currentUser.IsSuperAdmin)
        {
            _logger.LogInformation("高风险任务处理器使用 Operator={Operator} Handler={Handler}", _currentUser.Account, meta.Name);
            return;
        }

        var allowed = await _permissionService.HasPermissionAsync(userId.Value, PermissionCodes.Job.Advanced);
        if (!allowed)
        {
            throw new BusinessException($"当前账号缺少高级任务权限（{PermissionCodes.Job.Advanced}），无法使用高风险处理器：{meta.Name}", 403);
        }

        _logger.LogInformation("高风险任务处理器使用 Operator={Operator} Handler={Handler}", _currentUser.Account, meta.Name);
    }

    /// <summary>
    /// 校验 workflow 多步骤编排参数：解析 steps 数组要求 1-20 步，每步必须配置存在的处理器且禁止嵌套 workflow，
    /// 对每个步骤的 payload 按子处理器字段定义校验，并递归执行高风险权限检查。
    /// </summary>
    private async Task ValidateWorkflowStepsAsync(string? payload)
    {
        if (string.IsNullOrWhiteSpace(payload))
        {
            return;
        }

        using var document = JsonDocument.Parse(payload);
        if (!document.RootElement.TryGetProperty("steps", out var steps) || steps.ValueKind != JsonValueKind.Array)
        {
            throw new BusinessException("workflow 参数缺少 steps 数组");
        }

        var stepCount = steps.GetArrayLength();
        if (stepCount is < 1 or > 20)
        {
            throw new BusinessException("workflow 步骤数量必须在 1 到 20 之间");
        }

        var index = 0;
        foreach (var step in steps.EnumerateArray())
        {
            index++;
            if (step.ValueKind != JsonValueKind.Object)
            {
                throw new BusinessException($"workflow 第 {index} 步必须是 JSON 对象");
            }

            var childHandler = step.GetString("handler").Trim();
            if (string.IsNullOrEmpty(childHandler))
            {
                throw new BusinessException($"workflow 第 {index} 步缺少 handler");
            }

            if (string.Equals(childHandler, "workflow", StringComparison.OrdinalIgnoreCase))
            {
                throw new BusinessException("workflow 不允许嵌套调用 workflow");
            }

            if (!_registry.TryGetMeta(childHandler, out var childMeta))
            {
                // workflow 运行期只解析内置与插件处理器，自定义处理器仅允许作为顶层任务处理器使用。
                if (await _customHandlers.GetMetaAsync(childHandler) is not null)
                {
                    throw new BusinessException($"workflow 第 {index} 步不支持引用自定义处理器：{childHandler}");
                }

                throw new BusinessException($"workflow 第 {index} 步引用了不存在的处理器：{childHandler}");
            }

            var childPayload = step.GetRawOrString("payload");
            ValidatePayload(childMeta, childPayload);
            await EnsureRiskAsync(childMeta);
        }
    }
}
