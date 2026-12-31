// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Modules/Plugin/PluginRuntimeService.cs（外部插件包运行时服务）
// 主要职责：接收 Base64 ZIP 插件包并校验 plugin.json 清单与文件安全，解压到按编码/版本隔离的目录，
// 通过可回收 AssemblyLoadContext 加载/卸载插件入口 ILunarPlugin 实例，并管理启停、动作调用和包卸载清理。
// ------------------------------------------------------------
using System.IO.Compression;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SqlSugar;
using LunarXanadu.Application.Services.Framework.Monitor;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Modules.Plugin;

/// <summary>
/// 外部插件包运行时服务（进程级单例）：负责三类核心能力：
/// 1. 插件包安装：校验 Base64 与 ZIP 大小/条目数量/清单字段/路径穿越/扩展名/解压体积，解压后同步插件主表与版本表；
/// 2. 插件生命周期：把入口 DLL 加载到独立可回收 AssemblyLoadContext 并实例化 ILunarPlugin，支持启停、重新加载与卸载；
/// 3. 动作调用：在内存中定位已加载插件实例并执行其声明的业务动作，返回执行结果或包装后的业务异常。
/// 仅管理来源为 package 的外部插件包，市场/内置插件的元数据由 PluginMarketService 负责。
/// </summary>
[AutoService(AutoServiceLifetime.Singleton)]
public class PluginRuntimeService
{
    /// <summary>
    /// 内存中已成功加载的插件运行时记录：把可回收加载上下文、插件实例和入口元数据绑定在一起，
    /// 便于执行动作、查询版本以及卸载时精确释放对应的 AssemblyLoadContext。
    /// </summary>
    private sealed class LoadedPlugin
    {
        /// <summary>
        /// 该插件的可回收 AssemblyLoadContext，卸载时调用 Unload 标记回收以释放程序集内存。
        /// </summary>
        public required PluginLoadContext Context { get; init; }
        /// <summary>
        /// 从插件程序集入口类型实例化出的 ILunarPlugin 实现，用于执行插件动作。
        /// </summary>
        public required ILunarPlugin Instance { get; init; }
        /// <summary>
        /// 加载时插件主表中的版本号，用于动作调用结果回显当前运行版本。
        /// </summary>
        public required string Version { get; init; }
        /// <summary>
        /// 插件清单声明的入口类型全名，用于确认加载的入口契约与类型是否正确。
        /// </summary>
        public required string EntryType { get; init; }
        /// <summary>
        /// 插件包解压后的绝对目录，记录该插件程序集和依赖所在的文件位置。
        /// </summary>
        public required string Directory { get; init; }
    }

    /// <summary>
    /// 插件专用可回收程序集加载上下文：以插件入口 DLL 构建依赖解析器，优先把共享契约程序集
    /// （LunarXanadu.Core，含 ILunarPlugin）委派回宿主加载，避免宿主与插件各自加载接口类型导致类型不一致；
    /// 其余依赖从插件目录及其 .deps.json 解析，从而实现版本隔离和卸载后内存回收。
    /// </summary>
    private sealed class PluginLoadContext : AssemblyLoadContext
    {
        /// <summary>
        /// 插件解压目录：当依赖解析器无法定位依赖时，按程序集简单名在当前插件目录中查找同名 DLL。
        /// </summary>
        private readonly string _directory;
        /// <summary>
        /// 基于入口程序集路径的依赖解析器：读取插件 .deps.json 定位私有依赖和原生库路径。
        /// </summary>
        private readonly AssemblyDependencyResolver _resolver;

        /// <summary>
        /// 构造函数：以 isCollectible true 创建可回收加载上下文，保存插件目录并初始化入口程序集依赖解析器。
        /// </summary>
        public PluginLoadContext(string pluginPath, string directory) : base(isCollectible: true)
        {
            _directory = directory;
            _resolver = new AssemblyDependencyResolver(pluginPath);
        }

        /// <summary>
        /// 解析并加载插件程序集：若请求的是定义 ILunarPlugin 的宿主程序集，则直接返回宿主已加载程序集，
        /// 保证宿主与插件共享同一接口类型；否则依次通过依赖解析器和插件目录查找 DLL，找到时从该路径加载，
        /// 都未找到则返回 null 交回默认加载上下文处理。
        /// </summary>
        protected override Assembly? Load(AssemblyName assemblyName)
        {
            // 契约程序集必须回退到宿主，确保插件实现与宿主调用的 ILunarPlugin 是同一类型标识。
            if (string.Equals(assemblyName.Name, typeof(ILunarPlugin).Assembly.GetName().Name, StringComparison.OrdinalIgnoreCase))
            {
                return typeof(ILunarPlugin).Assembly;
            }

            var path = _resolver.ResolveAssemblyToPath(assemblyName);
            if (path is not null && File.Exists(path)) return LoadFromAssemblyPath(path);
            var local = Path.Combine(_directory, assemblyName.Name + ".dll");
            return File.Exists(local) ? LoadFromAssemblyPath(local) : null;
        }

        /// <summary>
        /// 解析并加载插件原生依赖库：通过入口程序集的依赖解析器定位原生库完整路径，
        /// 找到则从该路径加载，否则返回 IntPtr.Zero 表示未处理。
        /// </summary>
        protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
        {
            var path = _resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
            return path is not null ? LoadUnmanagedDllFromPath(path) : IntPtr.Zero;
        }
    }

    /// <summary>
    /// DI 作用域工厂：单例运行时服务内部按需创建作用域解析 ISqlSugarClient，避免长期持有请求级 DbContext。
    /// </summary>
    private readonly IServiceScopeFactory _scopeFactory;
    /// <summary>
    /// 插件运行时配置：RootPath 指定插件解压根目录，MaxPackageBytes 限制 Base64 压缩包和解压后总体积。
    /// </summary>
    private readonly PluginsSettings _settings;
    /// <summary>
    /// 结构化日志记录器：记录启动加载失败、动作执行异常和卸载清理目录失败等非致命错误。
    /// </summary>
    private readonly ILogger<PluginRuntimeService> _logger;
    /// <summary>
    /// 进程内已加载插件字典：键为插件编码（忽略大小写），值为加载上下文、插件实例和入口信息；
    /// 读写统一由 _lock 保护，卸载时移除并触发 AssemblyLoadContext 卸载。
    /// </summary>
    private readonly Dictionary<string, LoadedPlugin> _loaded = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>
    /// 保护 _loaded 字典及加载/卸载切换过程的互斥锁，防止并发安装、调用、卸载造成竞态。
    /// </summary>
    private readonly object _lock = new();
    /// <summary>
    /// 插件任务处理器目录（单例）：插件加载时登记程序集内实现 ITaskHandler 的无参构造类型，
    /// 停用、升级或卸载时移除，让定时任务与后台任务自动发现插件提供的任务类型。
    /// </summary>
    private readonly PluginTaskHandlerCatalog _taskHandlerCatalog;

    /// <summary>
    /// 构造函数：注入作用域工厂、插件配置、日志记录器与插件任务处理器目录，分别用于按需访问数据库、
    /// 确定插件根路径与包大小限制、记录运行时异常以及发布插件任务处理器元数据。
    /// </summary>
    public PluginRuntimeService(
        IServiceScopeFactory scopeFactory,
        PluginsSettings settings,
        ILogger<PluginRuntimeService> logger,
        PluginTaskHandlerCatalog taskHandlerCatalog)
    {
        _scopeFactory = scopeFactory;
        _settings = settings;
        _logger = logger;
        _taskHandlerCatalog = taskHandlerCatalog;
    }

    /// <summary>
    /// 启动时加载数据库里已启用且具备包路径和入口类型的外部插件：创建独立 DI 作用域查询 SysPlugin，
    /// 逐个在线程池中调用 LoadPlugin 加载到可回收上下文；单个插件加载失败只记录警告并继续处理其他插件，
    /// 整体查询失败也仅记录启动加载警告，不阻断应用启动流程。
    /// </summary>
    public async Task LoadEnabledAsync()
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ISqlSugarClient>();
            var plugins = await db.Queryable<SysPlugin>()
                .Where(x => !x.IsDeleted && x.Enabled && x.PackagePath != null && x.PackagePath != "" && x.EntryType != null && x.EntryType != "")
                .ToListAsync();
            foreach (var plugin in plugins)
            {
                try
                {
                    await Task.Run(() => LoadPlugin(plugin));
                }
                catch (Exception ex)
                {
                    // 单个插件程序集损坏或入口不合规不应阻塞整个系统启动，记录日志后跳过。
                    _logger.LogWarning(ex, "加载插件包失败 Code={Code}", plugin.Code);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "启动加载插件包失败");
        }
    }

    /// <summary>
    /// 查询当前进程已加载成功的插件清单，返回每个插件的编码、版本号和入口类型；
    /// 该结果来自内存字典，不重新查询数据库，用于确认安装或启用后运行时是否生效。
    /// </summary>
    public List<LoadedPluginDto> GetLoaded() => _loaded.Values
        .Select(x => new LoadedPluginDto { Code = _loaded.FirstOrDefault(kv => ReferenceEquals(kv.Value, x)).Key, Version = x.Version, EntryType = x.EntryType })
        .ToList();

    /// <summary>
    /// 安装并加载外部插件包：接收 ZIP 包的 Base64 文本，依次校验非空、Base64 长度与解码后大小（1 到 MaxPackageBytes）、
    /// ZIP 条目数上限、根目录 plugin.json 清单及其 code/name/version/entryType 格式和至少一个 DLL；
    /// 随后将合法条目（仅 dll/json/pdb/deps/xml，且路径不得穿越目标目录、累计解压体积有上限）解压到
    /// RootPath/code/version 目录并确认入口程序集存在；然后写入或恢复 SysPlugin 记录、切换 SysPluginVersion
    /// 当前版本标记，最后卸载旧实例并加载新实例，返回安装结果与 Loaded 状态。
    /// </summary>
    public async Task<PluginPackageResultDto> InstallPackageAsync(string packageBase64, string account)
    {
        if (string.IsNullOrWhiteSpace(packageBase64)) throw new BusinessException("插件包内容不能为空");
        // Base64 4/3 膨胀，先以 2 倍上限粗筛长度，避免为超大载荷分配解码缓冲区。
        if (packageBase64.Length > _settings.MaxPackageBytes * 2) throw new BusinessException("插件包超出大小限制");
        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(packageBase64.Trim());
        }
        catch (FormatException)
        {
            throw new BusinessException("插件包不是合法的 Base64 内容");
        }

        if (bytes.Length == 0 || bytes.Length > _settings.MaxPackageBytes) throw new BusinessException($"插件包大小必须在 1 字节到 {_settings.MaxPackageBytes} 字节之间");
        using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        // 限制 ZIP 条目总数，防止恶意包以海量小文件拖垮解压和文件系统。
        if (archive.Entries.Count > 100) throw new BusinessException("插件包文件数量过多");
        var manifestEntry = archive.GetEntry("plugin.json");
        if (manifestEntry is null) throw new BusinessException("插件包缺少 plugin.json");
        PluginManifest manifest;
        using (var manifestStream = manifestEntry.Open())
        using (var reader = new StreamReader(manifestStream))
        {
            var json = await reader.ReadToEndAsync();
            manifest = JsonSerializer.Deserialize<PluginManifest>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))
                ?? throw new BusinessException("plugin.json 解析失败");
        }

        // 清单字段同时作为目录名、版本号和反射类型名使用，必须严格限定字符集与格式。
        if (!System.Text.RegularExpressions.Regex.IsMatch(manifest.Code ?? string.Empty, "^[a-z0-9][a-z0-9-]{1,63}$"))
            throw new BusinessException("plugin.json 中 code 格式不正确（小写字母、数字、短横线，2-64 位）");
        if (string.IsNullOrWhiteSpace(manifest.Name) || string.IsNullOrWhiteSpace(manifest.Version) || string.IsNullOrWhiteSpace(manifest.EntryType))
            throw new BusinessException("plugin.json 缺少 name、version 或 entryType");
        if (!System.Text.RegularExpressions.Regex.IsMatch(manifest.Version, @"^\d+\.\d+\.\d+$")) throw new BusinessException("plugin.json 中 version 必须为 x.y.z 格式");
        if (!System.Text.RegularExpressions.Regex.IsMatch(manifest.EntryType, @"^[A-Za-z_][A-Za-z0-9_.]*$")) throw new BusinessException("plugin.json 中 entryType 格式不正确");
        if (!archive.Entries.Any(x => x.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))) throw new BusinessException("插件包中缺少 DLL 文件");

        var root = Path.GetFullPath(Path.Combine(string.IsNullOrWhiteSpace(_settings.RootPath) ? "Data/plugins" : _settings.RootPath));
        if (!Path.IsPathRooted(root)) root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, root));
        Directory.CreateDirectory(root);
        var relativePath = $"{manifest.Code}/{manifest.Version}";
        var targetDir = Path.GetFullPath(Path.Combine(root, relativePath));
        // 规范化后校验目标目录仍位于插件根目录内，防止编码/版本字段被用于目录穿越。
        if (!targetDir.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new BusinessException("插件包目标路径不合法");
        if (Directory.Exists(targetDir)) Directory.Delete(targetDir, recursive: true);
        Directory.CreateDirectory(targetDir);
        long extractedBytes = 0;
        foreach (var entry in archive.Entries)
        {
            // 目录条目没有文件名，直接跳过；实际文件统一按规范化路径安全落盘。
            if (string.IsNullOrEmpty(entry.Name)) continue;
            var entryPath = Path.GetFullPath(Path.Combine(targetDir, entry.FullName.Replace('/', Path.DirectorySeparatorChar)));
            // Zip Slip 防护：条目完整路径必须仍在当前插件的目标解压目录内。
            if (!entryPath.StartsWith(targetDir, StringComparison.OrdinalIgnoreCase)) throw new BusinessException("插件包包含非法路径");
            var extension = Path.GetExtension(entry.Name).ToLowerInvariant();
            // 仅允许插件运行所需文件类型，阻止解包可执行脚本、配置文件覆盖等任意内容。
            if (extension is not (".dll" or ".json" or ".pdb" or ".deps" or ".xml")) throw new BusinessException($"插件包包含不允许的文件类型：{entry.Name}");
            extractedBytes += entry.Length;
            // 累计未压缩体积限制为包大小上限的 4 倍，防御高压缩比 ZIP 炸弹耗尽磁盘。
            if (extractedBytes > _settings.MaxPackageBytes * 4) throw new BusinessException("插件包解压后体积过大");
            var dir = Path.GetDirectoryName(entryPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            entry.ExtractToFile(entryPath, overwrite: true);
        }

        var pluginCode = manifest.Code!;
        var entryAssemblyName = (manifest.Assembly ?? Path.GetFileNameWithoutExtension(archive.Entries.First(x => x.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)).Name)) + ".dll";
        var assemblyPath = Path.GetFullPath(Path.Combine(targetDir, entryAssemblyName));
        if (!File.Exists(assemblyPath)) throw new BusinessException($"插件包中未找到入口程序集：{entryAssemblyName}");

        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ISqlSugarClient>();
        var plugin = await db.Queryable<SysPlugin>().Where(x => x.Code == pluginCode).FirstAsync();
        var now = DateTime.Now;
        if (plugin is null)
        {
            plugin = new SysPlugin
            {
                Code = pluginCode, Name = manifest.Name.Trim(), Version = manifest.Version.Trim(),
                Description = manifest.Description?.Trim(), Enabled = true,
                PackagePath = relativePath, EntryType = manifest.EntryType.Trim(), Source = "package",
                CreateBy = account, CreateTime = now
            };
            plugin.Id = await db.Insertable(plugin).ExecuteReturnBigIdentityAsync();
        }
        else
        {
            // 同编码重新安装时覆盖元数据并把可能已逻辑删除的插件恢复为启用状态。
            plugin.Name = manifest.Name.Trim();
            plugin.Version = manifest.Version.Trim();
            plugin.Description = manifest.Description?.Trim();
            plugin.Enabled = true;
            plugin.IsDeleted = false;
            plugin.PackagePath = relativePath;
            plugin.EntryType = manifest.EntryType.Trim();
            plugin.Source = "package";
            plugin.UpdateBy = account;
            plugin.UpdateTime = now;
            await db.Updateable(plugin).ExecuteCommandAsync();
        }

        await db.Updateable<SysPluginVersion>()
            .SetColumns(x => new SysPluginVersion { IsCurrent = false, UpdateBy = account, UpdateTime = now })
            .Where(x => x.PluginCode == pluginCode && !x.IsDeleted && x.IsCurrent)
            .ExecuteCommandAsync();
        await db.Insertable(new SysPluginVersion
        {
            PluginCode = pluginCode,
            Version = plugin.Version,
            Changelog = manifest.Changelog ?? $"安装外部插件包 {manifest.Version}",
            IsCurrent = true,
            CreateBy = account,
            CreateTime = now
        }).ExecuteCommandAsync();

        // 新文件与元数据就绪后，先卸载旧版本上下文再加载新版本，确保运行时与数据库版本一致。
        UnloadInternal(pluginCode);
        LoadPlugin(plugin);
        return new PluginPackageResultDto
        {
            Id = plugin.Id,
            Code = plugin.Code,
            Name = plugin.Name,
            Version = plugin.Version,
            EntryType = plugin.EntryType ?? string.Empty,
            Loaded = IsLoaded(plugin.Code),
            Message = "插件包安装并加载成功"
        };
    }

    /// <summary>
    /// 调用指定编码插件暴露的动作：将插件编码规范化后，在锁内检查内存字典并取出 ILunarPlugin 实例
    /// （未加载或未启用时返回 404 业务异常），随后在锁外通过线程池执行实例的 Execute(action, payload)，
    /// 返回包含插件编码、当前版本、入口类型、Loaded 标记和执行结果的 DTO；
    /// 插件内部抛出异常时记录含编码与动作名的警告日志，并包装为业务异常抛出。
    /// </summary>
    public async Task<PluginPackageResultDto> InvokeAsync(string code, string action, string? payload)
    {
        var normalized = code.Trim().ToLowerInvariant();
        ILunarPlugin instance;
        lock (_lock)
        {
            if (!_loaded.TryGetValue(normalized, out var loaded))
                throw new BusinessException("插件未加载或未启用", 404);
            instance = loaded.Instance;
        }

        try
        {
            // 在锁外执行插件逻辑，避免插件耗时或阻塞操作占住全局锁影响其他插件调用与卸载。
            var result = await Task.Run(() => instance.Execute(action, payload));
            return new PluginPackageResultDto
            {
                Code = normalized,
                Version = _loaded.TryGetValue(normalized, out var info) ? info.Version : string.Empty,
                EntryType = _loaded.TryGetValue(normalized, out var info2) ? info2.EntryType : string.Empty,
                Loaded = true,
                Message = result
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "执行插件动作失败 Code={Code} Action={Action}", normalized, action);
            throw new BusinessException($"插件执行失败：{ex.Message}");
        }
    }

    /// <summary>
    /// 根据启用开关切换插件运行时状态：启用时要求插件具备包路径和入口类型，先卸载旧实例再按当前元数据加载；
    /// 停用时仅从内存字典移除并卸载对应 AssemblyLoadContext。对无外部包路径的内置/市场插件，启用操作不执行加载。
    /// </summary>
    public void SetEnabled(SysPlugin plugin, bool enabled)
    {
        if (enabled)
        {
            if (!string.IsNullOrWhiteSpace(plugin.PackagePath) && !string.IsNullOrWhiteSpace(plugin.EntryType))
            {
                UnloadInternal(plugin.Code);
                LoadPlugin(plugin);
            }
        }
        else
        {
            UnloadInternal(plugin.Code);
        }
    }

    /// <summary>
    /// 卸载外部插件包：编码规范化后查询未删除插件，要求来源为 package（市场或内置插件走各自管理流程）；
    /// 先从运行时卸载其 AssemblyLoadContext，再将插件主表逻辑删除并禁用、取消版本表当前版本标记；
    /// 最后尝试递归删除插件包解压目录（需确认目录仍位于配置根目录内），清理失败仅记录警告不阻断卸载结果。
    /// </summary>
    public async Task UninstallPackageAsync(string code, string account)
    {
        var normalized = code.Trim().ToLowerInvariant();
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ISqlSugarClient>();
        var plugin = await db.Queryable<SysPlugin>().Where(x => x.Code == normalized && !x.IsDeleted).FirstAsync()
            ?? throw new BusinessException("插件不存在", 404);
        if (!string.Equals(plugin.Source, "package", StringComparison.OrdinalIgnoreCase))
            throw new BusinessException("仅支持卸载外部插件包，内置/市场插件请使用插件管理或插件市场");
        UnloadInternal(normalized);
        var now = DateTime.Now;
        await db.Updateable<SysPlugin>()
            .SetColumns(x => new SysPlugin { IsDeleted = true, Enabled = false, UpdateBy = account, UpdateTime = now })
            .Where(x => x.Id == plugin.Id)
            .ExecuteCommandAsync();
        await db.Updateable<SysPluginVersion>()
            .SetColumns(x => new SysPluginVersion { IsCurrent = false, UpdateBy = account, UpdateTime = now })
            .Where(x => x.PluginCode == normalized && !x.IsDeleted && x.IsCurrent)
            .ExecuteCommandAsync();
        if (!string.IsNullOrWhiteSpace(plugin.PackagePath))
        {
            try
            {
                var root = Path.GetFullPath(Path.Combine(string.IsNullOrWhiteSpace(_settings.RootPath) ? "Data/plugins" : _settings.RootPath));
                if (!Path.IsPathRooted(root)) root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, root));
                var dir = Path.GetFullPath(Path.Combine(root, plugin.PackagePath));
                // 再次校验待删除目录必须位于插件根目录内，避免异常 PackagePath 误删其他文件。
                if (dir.StartsWith(root, StringComparison.OrdinalIgnoreCase) && Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
            }
            catch (Exception ex)
            {
                // 目录可能被进程占用或权限不足，记录警告即可，数据库卸载状态已生效。
                _logger.LogWarning(ex, "清理插件目录失败 Code={Code}", normalized);
            }
        }
    }

    /// <summary>
    /// 查询指定编码插件当前是否已加载到内存字典中，整个判断在互斥锁内完成以保证与加载/卸载操作一致。
    /// </summary>
    private bool IsLoaded(string code)
    {
        lock (_lock) return _loaded.ContainsKey(code);
    }

    /// <summary>
    /// 将插件记录对应的外部程序集加载到新的可回收加载上下文并注册到内存字典：
    /// 先根据配置根目录与 PackagePath 解析插件目录并校验其位于根目录内，要求目录中存在 DLL，
    /// 依据 EntryType 的首段程序集名优先匹配对应 DLL，否则回退到首个 DLL；然后在独立 PluginLoadContext 中
    /// 加载程序集、按全名定位入口类型、校验其实现 ILunarPlugin 并调用无参构造函数实例化；
    /// 成功后加锁替换同编码旧实例（必要时卸载旧上下文），任何失败都会卸载刚创建的上下文再抛出异常。
    /// </summary>
    private void LoadPlugin(SysPlugin plugin)
    {
        var root = Path.GetFullPath(Path.Combine(string.IsNullOrWhiteSpace(_settings.RootPath) ? "Data/plugins" : _settings.RootPath));
        if (!Path.IsPathRooted(root)) root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, root));
        if (string.IsNullOrWhiteSpace(plugin.PackagePath) || string.IsNullOrWhiteSpace(plugin.EntryType))
            throw new BusinessException("插件缺少包路径或入口类型");
        var dir = Path.GetFullPath(Path.Combine(root, plugin.PackagePath));
        if (!dir.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new BusinessException("插件目录不合法");
        var dlls = Directory.GetFiles(dir, "*.dll");
        if (dlls.Length == 0) throw new BusinessException("插件目录中没有 DLL 文件");
        var entryType = plugin.EntryType!;
        var assemblyName = entryType.Split('.')[0];
        var assemblyPath = dlls.FirstOrDefault(x => Path.GetFileNameWithoutExtension(x).Equals(assemblyName, StringComparison.OrdinalIgnoreCase)) ?? dlls[0];
        var context = new PluginLoadContext(assemblyPath, dir);
        try
        {
            var assembly = context.LoadFromAssemblyPath(assemblyPath);
            var type = assembly.GetType(entryType, throwOnError: false);
            if (type is null) throw new BusinessException($"未找到入口类型：{entryType}");
            if (!typeof(ILunarPlugin).IsAssignableFrom(type)) throw new BusinessException("入口类型未实现 ILunarPlugin 接口");
            if (Activator.CreateInstance(type) is not ILunarPlugin instance) throw new BusinessException("无法实例化插件入口类型（需要无参构造函数）");
            lock (_lock)
            {
                if (_loaded.TryGetValue(plugin.Code, out var old))
                {
                    old.Context.Unload();
                }

                _loaded[plugin.Code] = new LoadedPlugin
                {
                    Context = context,
                    Instance = instance,
                    Version = plugin.Version,
                    EntryType = entryType,
                    Directory = dir
                };
            }

            // 扫描当前插件程序集中实现了 ITaskHandler 的类型并登记为 plugin-{编码}-{名称} 任务处理器，
            // 插件升级时覆盖旧登记，卸载或停用时由 UnloadInternal 移除。
            _taskHandlerCatalog.RegisterPluginHandlers(plugin.Code, assembly);
        }
        catch
        {
            // 加载或实例化失败时卸载本次新建的可回收上下文，避免程序集句柄泄漏。
            context.Unload();
            throw;
        }
    }

    /// <summary>
    /// 从内存字典移除指定编码插件并调用其 AssemblyLoadContext.Unload 标记可回收卸载；
    /// 若编码不存在则不执行任何操作，整个过程在互斥锁内完成。
    /// </summary>
    private void UnloadInternal(string code)
    {
        lock (_lock)
        {
            if (_loaded.Remove(code, out var loaded))
            {
                // 标记为可回收后由运行时在无引用时回收该插件程序集内存。
                loaded.Context.Unload();
            }
        }

        // 先移除插件任务处理器登记再卸载程序集，避免已卸载程序集中的类型继续出现在任务处理器列表。
        _taskHandlerCatalog.RemovePluginHandlers(code);
    }

    /// <summary>
    /// plugin.json 插件清单模型：描述外部插件包的编码、名称、版本、描述、入口类型、入口程序集名和更新日志，
    /// 反序列化后用于清单校验、目录命名、数据库注册及入口类型反射加载。
    /// </summary>
    private sealed class PluginManifest
    {
        /// <summary>
        /// 插件唯一编码：要求小写字母、数字和短横线组成的 2-64 位标识，同时作为插件目录和数据库键。
        /// </summary>
        public string? Code { get; set; }
        /// <summary>
        /// 插件展示名称，必填并写入 SysPlugin.Name。
        /// </summary>
        public string? Name { get; set; }
        /// <summary>
        /// 插件版本号：必须为 x.y.z 格式，用于形成独立版本目录并写入插件版本表。
        /// </summary>
        public string? Version { get; set; }
        /// <summary>
        /// 插件功能描述，可空，写入 SysPlugin.Description 供管理端展示。
        /// </summary>
        public string? Description { get; set; }
        /// <summary>
        /// 入口类型全名：必须实现 ILunarPlugin 接口并提供公共无参构造函数，格式需符合 C# 类型名点分标识。
        /// </summary>
        public string? EntryType { get; set; }
        /// <summary>
        /// 可选入口程序集名称（不含 .dll 后缀，安装时会追加 .dll）；缺省时取 ZIP 包中首个 DLL 作为入口程序集。
        /// </summary>
        public string? Assembly { get; set; }
        /// <summary>
        /// 可选版本更新日志/安装说明，缺省时由安装流程生成默认日志写入版本记录。
        /// </summary>
        public string? Changelog { get; set; }
    }
}
