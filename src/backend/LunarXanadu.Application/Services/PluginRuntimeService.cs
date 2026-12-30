using System.IO.Compression;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

/// <summary>真实外部插件包：安装 zip 包（plugin.json + DLL）、AssemblyLoadContext 加载/卸载、启停与动作调用。</summary>
public class PluginRuntimeService
{
    private sealed class LoadedPlugin
    {
        public required PluginLoadContext Context { get; init; }
        public required ILunarPlugin Instance { get; init; }
        public required string Version { get; init; }
        public required string EntryType { get; init; }
        public required string Directory { get; init; }
    }

    private sealed class PluginLoadContext : AssemblyLoadContext
    {
        private readonly string _directory;
        private readonly AssemblyDependencyResolver _resolver;

        public PluginLoadContext(string pluginPath, string directory) : base(isCollectible: true)
        {
            _directory = directory;
            _resolver = new AssemblyDependencyResolver(pluginPath);
        }

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            if (string.Equals(assemblyName.Name, typeof(ILunarPlugin).Assembly.GetName().Name, StringComparison.OrdinalIgnoreCase))
            {
                return typeof(ILunarPlugin).Assembly;
            }

            var path = _resolver.ResolveAssemblyToPath(assemblyName);
            if (path is not null && File.Exists(path)) return LoadFromAssemblyPath(path);
            var local = Path.Combine(_directory, assemblyName.Name + ".dll");
            return File.Exists(local) ? LoadFromAssemblyPath(local) : null;
        }

        protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
        {
            var path = _resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
            return path is not null ? LoadUnmanagedDllFromPath(path) : IntPtr.Zero;
        }
    }

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly PluginsSettings _settings;
    private readonly ILogger<PluginRuntimeService> _logger;
    private readonly Dictionary<string, LoadedPlugin> _loaded = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _lock = new();

    public PluginRuntimeService(IServiceScopeFactory scopeFactory, PluginsSettings settings, ILogger<PluginRuntimeService> logger)
    {
        _scopeFactory = scopeFactory;
        _settings = settings;
        _logger = logger;
    }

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
                    _logger.LogWarning(ex, "加载插件包失败 Code={Code}", plugin.Code);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "启动加载插件包失败");
        }
    }

    public List<LoadedPluginDto> GetLoaded() => _loaded.Values
        .Select(x => new LoadedPluginDto { Code = _loaded.FirstOrDefault(kv => ReferenceEquals(kv.Value, x)).Key, Version = x.Version, EntryType = x.EntryType })
        .ToList();

    public async Task<PluginPackageResultDto> InstallPackageAsync(string packageBase64, string account)
    {
        if (string.IsNullOrWhiteSpace(packageBase64)) throw new BusinessException("插件包内容不能为空");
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
        if (!targetDir.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new BusinessException("插件包目标路径不合法");
        if (Directory.Exists(targetDir)) Directory.Delete(targetDir, recursive: true);
        Directory.CreateDirectory(targetDir);
        long extractedBytes = 0;
        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name)) continue;
            var entryPath = Path.GetFullPath(Path.Combine(targetDir, entry.FullName.Replace('/', Path.DirectorySeparatorChar)));
            if (!entryPath.StartsWith(targetDir, StringComparison.OrdinalIgnoreCase)) throw new BusinessException("插件包包含非法路径");
            var extension = Path.GetExtension(entry.Name).ToLowerInvariant();
            if (extension is not (".dll" or ".json" or ".pdb" or ".deps" or ".xml")) throw new BusinessException($"插件包包含不允许的文件类型：{entry.Name}");
            extractedBytes += entry.Length;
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
                if (dir.StartsWith(root, StringComparison.OrdinalIgnoreCase) && Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "清理插件目录失败 Code={Code}", normalized);
            }
        }
    }

    private bool IsLoaded(string code)
    {
        lock (_lock) return _loaded.ContainsKey(code);
    }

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
        }
        catch
        {
            context.Unload();
            throw;
        }
    }

    private void UnloadInternal(string code)
    {
        lock (_lock)
        {
            if (_loaded.Remove(code, out var loaded))
            {
                loaded.Context.Unload();
            }
        }
    }

    private sealed class PluginManifest
    {
        public string? Code { get; set; }
        public string? Name { get; set; }
        public string? Version { get; set; }
        public string? Description { get; set; }
        public string? EntryType { get; set; }
        public string? Assembly { get; set; }
        public string? Changelog { get; set; }
    }
}
