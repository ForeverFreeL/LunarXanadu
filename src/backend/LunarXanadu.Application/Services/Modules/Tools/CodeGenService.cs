// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Modules/Tools/CodeGenService.cs（单表代码生成应用服务）
// 主要职责：读取 SQLite 数据库表及字段元数据，校验实体/模块/菜单命名与整型单主键限制，
// 按模板生成后端实体、DTO、服务、控制器，前端 API 与 Vue 页面以及菜单/权限 SQL，记录生成历史，
// 并按配置安全写入输出目录。
// ------------------------------------------------------------
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using SqlSugar;
using LunarXanadu.Application.Common;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Modules.Tools;

/// <summary>
/// 单表代码生成应用服务：围绕 SQLite 单表生成一套前后端 CRUD 脚手架。
/// 服务负责枚举可生成表、读取字段类型与主键信息、将数据库类型映射为 C# 类型和校验命名规范，
/// 生成实体、DTO、SqlSugar 服务、ASP.NET 控制器、前端 API JS、Vue3/Ant Design Vue 页面与幂等菜单 SQL，
/// 落库生成历史并按配置将文件写入受 OutputPath 约束的目录。
/// </summary>
public class CodeGenService
{
    /// <summary>
    /// 实体名格式规则：必须以大写字母开头，仅含字母和数字，长度 2-64（PascalCase），
    /// 用于生成 C# 类名、路由段和前端文件路径，避免非法标识符或路径字符。
    /// </summary>
    private static readonly Regex EntityNameRegex = new("^[A-Z][A-Za-z0-9]{1,63}$", RegexOptions.Compiled);
    /// <summary>
    /// 模块名格式规则：必须以小写字母开头，仅含小写字母、数字和下划线，长度 2-32，
    /// 用于生成权限前缀、API 路径和前端目录段，保证跨端路由与权限码命名统一。
    /// </summary>
    private static readonly Regex ModuleNameRegex = new("^[a-z][a-z0-9_]{1,31}$", RegexOptions.Compiled);
    /// <summary>
    /// SqlSugar 数据库客户端：查询 SQLite 系统目录与表字段元数据，并写入 SysCodegenHistory 生成历史。
    /// </summary>
    private readonly ISqlSugarClient _db;
    /// <summary>
    /// 代码生成配置：WriteFiles 控制是否落盘，OutputPath 指定生成文件输出根目录。
    /// </summary>
    private readonly CodeGenSettings _settings;
    /// <summary>
    /// 日志记录器：在文件成功写入输出目录后记录输出路径与生成文件数量，便于审计与排障。
    /// </summary>
    private readonly ILogger<CodeGenService> _logger;

    /// <summary>
    /// 构造函数：注入数据库客户端、代码生成配置与日志记录器，分别用于表结构读取/历史落库、输出落盘策略与写入日志。
    /// </summary>
    public CodeGenService(ISqlSugarClient db, CodeGenSettings settings, ILogger<CodeGenService> logger)
    {
        _db = db;
        _settings = settings;
        _logger = logger;
    }

    /// <summary>
    /// 获取可生成的数据库表清单：枚举 SQLite 中排除系统表和迁移历史表后的全部表，
    /// 逐表读取字段数量，并根据表名生成 PascalCase 实体名建议，返回表名、字段数和建议实体名列表。
    /// </summary>
    public async Task<List<CodeGenTableDto>> GetTablesAsync()
    {
        var names = await GetTableNamesAsync();
        var result = new List<CodeGenTableDto>();
        foreach (var name in names)
        {
            var columns = await GetColumnsInternalAsync(name);
            result.Add(new CodeGenTableDto
            {
                TableName = name,
                ColumnCount = columns.Count,
                EntityNameSuggestion = ToPascal(name),
                Comment = SchemaCommentCatalog.GetTableComment(name)
            });
        }

        return result;
    }

    /// <summary>
    /// 查询指定数据表的字段元数据：先按 SQLite 实际表名解析并校验表存在（忽略大小写），
    /// 再读取每列的名称、数据类型、可空性和主键标记并映射为 DTO 列表。
    /// </summary>
    public async Task<List<CodeGenColumnDto>> GetColumnsAsync(string tableName)
    {
        var table = await ResolveTableNameAsync(tableName);
        return await GetColumnsInternalAsync(table);
    }

    /// <summary>
    /// 查询最近 20 条代码生成历史记录，按主键倒序返回表名、实体名、模块名、生成文件数及操作人和时间。
    /// </summary>
    public async Task<List<CodeGenHistoryDto>> GetHistoryAsync()
    {
        var items = await _db.Queryable<SysCodegenHistory>()
            .OrderBy(x => x.Id, OrderByType.Desc)
            .Take(20)
            .ToListAsync();
        return items.Select(x => new CodeGenHistoryDto
        {
            Id = x.Id,
            TableName = x.TableName,
            EntityName = x.EntityName,
            ModuleName = x.ModuleName,
            FileCount = x.FileCount,
            CreateBy = x.CreateBy,
            CreateTime = x.CreateTime
        }).ToList();
    }

    /// <summary>
    /// 生成单表代码脚手架：校验请求非空、数据表存在、实体名为 PascalCase 字母数字、模块名为小写字母/数字/下划线、
    /// 菜单名非空不超过 64 字符；读取字段模型并要求存在整型主键（单主键单表生成），
    /// 据此派生权限前缀 module:snake(entity)、路由段 kebab(entity)、Vue 组件路径、菜单路径和前端 API 文件名；
    /// 依次生成实体、DTO、服务、控制器、前端 API、Vue 页面共 6 个文件以及菜单 SQL 文件，写入 SysCodegenHistory 历史记录；
    /// 当配置开启 WriteFiles 且 OutputPath 非空时把全部文件写入输出目录，最终返回文件内容、菜单 SQL 与历史主键。
    /// </summary>
    public async Task<CodeGenResultDto> GenerateAsync(CodeGenRequest request, string currentAccount)
    {
        ArgumentNullException.ThrowIfNull(request);
        var tableName = await ResolveTableNameAsync(request.TableName);
        var entityName = request.EntityName?.Trim() ?? string.Empty;
        var moduleName = request.ModuleName?.Trim() ?? string.Empty;
        var menuName = request.MenuName?.Trim() ?? string.Empty;
        if (!EntityNameRegex.IsMatch(entityName))
        {
            throw new BusinessException("实体名需为 PascalCase 且仅包含字母和数字，长度 2-64");
        }

        if (!ModuleNameRegex.IsMatch(moduleName))
        {
            throw new BusinessException("模块名需以小写字母开头，仅包含小写字母、数字和下划线，长度 2-32");
        }

        if (string.IsNullOrWhiteSpace(menuName) || menuName.Length > 64)
        {
            throw new BusinessException("菜单名称不能为空且不能超过 64 个字符");
        }

        var columns = await BuildColumnModelsAsync(tableName);
        var primaryKey = columns.FirstOrDefault(x => x.Source.IsPrimaryKey)
            ?? throw new BusinessException("仅支持包含主键的单表生成");
        if (!IsIntegerType(primaryKey.Source.DataType))
        {
            throw new BusinessException("仅支持整型主键表");
        }

        // 统一从实体名派生权限码、路由、组件路径和 API 文件名，保证前后端与菜单权限一致。
        var permissionPrefix = $"{moduleName}:{ToSnake(entityName)}";
        var routeSegment = ToKebab(entityName);
        var vueComponent = $"{moduleName}/{routeSegment}/index";
        var menuPath = $"/{moduleName}/{routeSegment}";
        var apiFileName = $"{moduleName}-{routeSegment}";

        // 生成文件直接落到各后端/前端项目的真实源码目录，放入项目目录内后随 SDK 默认编译项自动参与构建：
        // 实体与 DTO 归入 Core 项目，服务归入 Application 项目（命名空间命中约定式依赖注入扫描），控制器归入 Api 项目。
        var files = new List<CodeGenFileDto>
        {
            new()
            {
                Path = $"src/backend/LunarXanadu.Core/Entities/Generated/{entityName}.cs",
                Language = "csharp",
                Content = BuildEntity(entityName, tableName, columns, primaryKey)
            },
            new()
            {
                Path = $"src/backend/LunarXanadu.Core/Dtos/Generated/{entityName}Dtos.cs",
                Language = "csharp",
                Content = BuildDtos(entityName, columns, primaryKey)
            },
            new()
            {
                Path = $"src/backend/LunarXanadu.Application/Services/Modules/Generated/{entityName}Service.cs",
                Language = "csharp",
                Content = BuildService(entityName, columns, primaryKey)
            },
            new()
            {
                Path = $"src/backend/LunarXanadu.Api/Controllers/Modules/Generated/{entityName}Controller.cs",
                Language = "csharp",
                Content = BuildController(entityName, moduleName, routeSegment, permissionPrefix, menuName)
            },
            new()
            {
                Path = $"src/LunarXanadu.Frontend/src/api/{apiFileName}.js",
                Language = "javascript",
                Content = BuildFrontendApi(moduleName, routeSegment)
            },
            new()
            {
                Path = $"src/LunarXanadu.Frontend/src/views/{vueComponent}.vue",
                Language = "vue",
                Content = BuildFrontendView(entityName, columns, permissionPrefix, apiFileName, menuName)
            }
        };

        var menuSql = BuildMenuSql(tableName, entityName, moduleName, routeSegment, vueComponent, menuPath, permissionPrefix, menuName, request.ParentMenuId ?? 0);
        files.Add(new CodeGenFileDto
        {
            Path = $"src/backend/LunarXanadu.Api/Data/generated-sql/{tableName}_menu.sql",
            Language = "sql",
            Content = menuSql
        });

        // 在写盘前先完成父级菜单校验：父级菜单不存在、已删除或为按钮类型时直接抛业务异常返回 400，
        // 避免请求失败后生成文件已经写入项目目录而数据库菜单/历史却回滚的不一致残留。
        await ValidateParentMenuAsync(request.ParentMenuId ?? 0);

        // 按配置把全部生成文件写入真实项目目录（开发环境默认指向仓库根目录；回归测试通过环境变量重定向到临时目录）。
        string? outputRoot = null;
        if (_settings.WriteFiles && !string.IsNullOrWhiteSpace(_settings.OutputPath))
        {
            outputRoot = await WriteFilesAsync(files);
        }

        var history = new SysCodegenHistory
        {
            TableName = tableName,
            EntityName = entityName,
            ModuleName = moduleName,
            FileCount = files.Count,
            CreateBy = currentAccount,
            CreateTime = DateTime.Now
        };
        long menuId = 0;
        var menuCreated = false;
        await _db.ExecuteInTransactionAsync(async () =>
        {
            // 直接在数据库创建/更新页面菜单与新增/编辑/删除按钮权限，并授权给 super_admin 角色，无需手动执行菜单 SQL。
            (menuId, menuCreated) = await EnsureGeneratedMenuAsync(
                permissionPrefix, menuName, menuPath, vueComponent, request.ParentMenuId ?? 0, currentAccount);
            history.Id = await _db.Insertable(history).ExecuteReturnBigIdentityAsync();
        });

        return new CodeGenResultDto
        {
            TableName = tableName,
            EntityName = entityName,
            ModuleName = moduleName,
            Files = files,
            MenuSql = menuSql,
            HistoryId = history.Id,
            FilesWritten = outputRoot is not null,
            OutputRoot = outputRoot,
            MenuId = menuId,
            MenuCreated = menuCreated
        };
    }

    /// <summary>
    /// 在数据库幂等创建或更新代码生成对应的页面菜单及按钮权限：按权限码定位已有未删除菜单，存在则更新父级、
    /// 名称、路由路径与组件路径，不存在则新建页面菜单；随后确保新增/编辑/删除三个按钮节点挂在页面菜单下，
    /// 并将这四个权限节点授权给 super_admin 角色（已授权则跳过）。父级菜单非 0 时校验其存在、未删除且不是按钮节点。
    /// </summary>
    /// <param name="permissionPrefix">权限前缀（格式 module:snake_entity）。</param>
    /// <param name="menuName">页面菜单显示名称。</param>
    /// <param name="menuPath">页面路由路径。</param>
    /// <param name="vueComponent">前端 Vue 组件相对路径。</param>
    /// <param name="parentMenuId">父级菜单主键，0 表示根菜单。</param>
    /// <param name="currentAccount">操作账号。</param>
    /// <returns>页面菜单主键及是否为本次新建。</returns>
    private async Task<(long MenuId, bool Created)> EnsureGeneratedMenuAsync(
        string permissionPrefix,
        string menuName,
        string menuPath,
        string vueComponent,
        long parentMenuId,
        string currentAccount)
    {
        var now = DateTime.Now;
        var parentId = Math.Max(0, parentMenuId);
        // 事务内再次校验父级菜单，防止生成请求处理期间父菜单被并发删除或改为按钮类型。
        await ValidateParentMenuAsync(parentId);

        var listPermission = $"{permissionPrefix}:list";
        var createPermission = $"{permissionPrefix}:create";
        var updatePermission = $"{permissionPrefix}:update";
        var deletePermission = $"{permissionPrefix}:delete";
        var pageMenu = await _db.Queryable<SysMenu>()
            .Where(x => x.PermissionCode == listPermission && !x.IsDeleted)
            .OrderBy(x => x.Id, OrderByType.Asc)
            .FirstAsync();
        var created = pageMenu is null;
        if (pageMenu is null)
        {
            pageMenu = new SysMenu
            {
                ParentId = parentId,
                Name = menuName,
                Type = 2,
                Path = menuPath,
                Component = vueComponent,
                PermissionCode = listPermission,
                Icon = "AppstoreOutlined",
                Sort = 99,
                Visible = true,
                KeepAlive = true,
                IsExternal = false,
                SoftDelete = false,
                Status = 1,
                Remark = "代码生成菜单",
                CreateBy = currentAccount,
                CreateTime = now
            };
            pageMenu.Id = await _db.Insertable(pageMenu).ExecuteReturnBigIdentityAsync();
        }
        else
        {
            pageMenu.ParentId = parentId;
            pageMenu.Name = menuName;
            pageMenu.Type = 2;
            pageMenu.Path = menuPath;
            pageMenu.Component = vueComponent;
            pageMenu.Icon ??= "AppstoreOutlined";
            pageMenu.Visible = true;
            pageMenu.KeepAlive = true;
            pageMenu.IsExternal = false;
            pageMenu.SoftDelete = false;
            pageMenu.Status = 1;
            pageMenu.Remark = "代码生成菜单";
            pageMenu.UpdateBy = currentAccount;
            pageMenu.UpdateTime = now;
            await _db.Updateable(pageMenu).ExecuteCommandAsync();
        }

        var buttonSeeds = new (string Name, string Permission, int Sort)[]
        {
            ("新增", createPermission, 1),
            ("编辑", updatePermission, 2),
            ("删除", deletePermission, 3)
        };
        var allMenuIds = new List<long> { pageMenu.Id };
        foreach (var seed in buttonSeeds)
        {
            var button = await _db.Queryable<SysMenu>()
                .Where(x => x.PermissionCode == seed.Permission && !x.IsDeleted)
                .OrderBy(x => x.Id, OrderByType.Asc)
                .FirstAsync();
            if (button is null)
            {
                button = new SysMenu
                {
                    ParentId = pageMenu.Id,
                    Name = seed.Name,
                    Type = 3,
                    Path = null,
                    Component = null,
                    PermissionCode = seed.Permission,
                    Icon = null,
                    Sort = seed.Sort,
                    Visible = false,
                    KeepAlive = false,
                    IsExternal = false,
                    SoftDelete = false,
                    Status = 1,
                    Remark = "代码生成按钮",
                    CreateBy = currentAccount,
                    CreateTime = now
                };
                button.Id = await _db.Insertable(button).ExecuteReturnBigIdentityAsync();
            }
            else
            {
                button.ParentId = pageMenu.Id;
                button.Name = seed.Name;
                button.Type = 3;
                button.Path = null;
                button.Component = null;
                button.Visible = false;
                button.KeepAlive = false;
                button.IsExternal = false;
                button.SoftDelete = false;
                button.Status = 1;
                button.Remark = "代码生成按钮";
                button.UpdateBy = currentAccount;
                button.UpdateTime = now;
                await _db.Updateable(button).ExecuteCommandAsync();
            }

            allMenuIds.Add(button.Id);
        }

        // 将页面与按钮权限授权给内置超级管理员角色，确保生成后立即在侧边栏与前端权限中可见
        var superRoleIds = await _db.Queryable<SysRole>()
            .Where(x => x.Code == "super_admin" && !x.IsDeleted)
            .Select(x => x.Id)
            .ToListAsync();
        foreach (var roleId in superRoleIds)
        {
            foreach (var menuId in allMenuIds.Distinct())
            {
                var exists = await _db.Queryable<SysRoleMenu>().AnyAsync(x => x.RoleId == roleId && x.MenuId == menuId);
                if (exists) continue;
                await _db.Insertable(new SysRoleMenu
                {
                    RoleId = roleId,
                    MenuId = menuId,
                    CreateTime = now
                }).ExecuteCommandAsync();
            }
        }

        return (pageMenu.Id, created);
    }

    /// <summary>
    /// 校验代码生成使用的父级菜单：父级菜单主键小于等于 0 表示挂在根节点直接通过；
    /// 大于 0 时查询未删除菜单，不存在抛“父级菜单不存在”，类型为按钮（Type=3）抛“按钮类型不能作为父级菜单”。
    /// 写盘前与菜单落库事务内各调用一次，前者避免失败请求残留生成文件，后者防止并发修改导致脏数据。
    /// </summary>
    /// <param name="parentMenuId">父级菜单主键，0 或负数表示根菜单。</param>
    private async Task ValidateParentMenuAsync(long parentMenuId)
    {
        var parentId = Math.Max(0, parentMenuId);
        if (parentId <= 0)
        {
            return;
        }

        var parent = await _db.Queryable<SysMenu>()
            .Where(x => x.Id == parentId && !x.IsDeleted)
            .Select(x => new { x.Id, x.Type })
            .FirstAsync();
        if (parent is null)
        {
            throw new BusinessException("父级菜单不存在");
        }

        if (parent.Type == 3)
        {
            throw new BusinessException("按钮类型不能作为父级菜单");
        }
    }

    /// <summary>
    /// 将生成的文件写入 OutputPath 根目录：先规范化输出根路径并保持末尾目录分隔符，
    /// 对每个文件的相对路径统一分隔符、去掉前导分隔符后与根路径组合并 GetFullPath，
    /// 强制校验最终路径仍位于输出根目录内（阻止 ../ 或绝对路径越界写入），随后自动创建父目录并以
    /// 无 BOM UTF-8 编码覆盖写入，最后记录输出根路径和写入文件数量日志。
    /// </summary>
    private async Task<string> WriteFilesAsync(IEnumerable<CodeGenFileDto> files)
    {
        var root = Path.GetFullPath(_settings.OutputPath);
        var rootWithSeparator = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        Directory.CreateDirectory(root);
        var count = 0;
        var backupCount = 0;
        // 同一批生成使用统一备份时间目录，已有文件且内容变化时先备份再覆盖，避免人工修改被静默覆盖。
        var backupStamp = DateTime.Now.ToString("yyyyMMddHHmmssfff");
        var backupRoot = Path.GetFullPath(Path.Combine(root, ".codegen-backup", backupStamp));
        foreach (var file in files)
        {
            var relative = file.Path
                .Replace('/', Path.DirectorySeparatorChar)
                .Replace('\\', Path.DirectorySeparatorChar)
                .TrimStart(Path.DirectorySeparatorChar);
            var fullPath = Path.GetFullPath(Path.Combine(root, relative));
            // 双层路径边界校验：任何生成文件规范路径都必须落在 OutputPath 之内，防止路径穿越写文件。
            if (!fullPath.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"代码生成输出路径越界：{file.Path}");
            }

            var directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            // 已存在同名文件且内容不同时，先写入 .codegen-backup/时间戳/相对路径 备份文件，再执行覆盖写入。
            if (File.Exists(fullPath))
            {
                var existing = await File.ReadAllTextAsync(fullPath);
                if (!string.Equals(existing, file.Content, StringComparison.Ordinal))
                {
                    var backupPath = Path.GetFullPath(Path.Combine(backupRoot, relative));
                    if (!backupPath.StartsWith(backupRoot, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidOperationException($"代码生成备份路径越界：{file.Path}");
                    }

                    var backupDirectory = Path.GetDirectoryName(backupPath);
                    if (!string.IsNullOrEmpty(backupDirectory))
                    {
                        Directory.CreateDirectory(backupDirectory);
                    }

                    await File.WriteAllTextAsync(backupPath, existing, new UTF8Encoding(false));
                    backupCount++;
                }
            }

            await File.WriteAllTextAsync(fullPath, file.Content, new UTF8Encoding(false));
            count++;
        }

        _logger.LogInformation("代码生成文件已写入 OutputPath={OutputPath} FileCount={FileCount} BackupCount={BackupCount}", root, count, backupCount);
        return root;
    }

    /// <summary>
    /// 查询 SQLite 用户表名称清单：从 sqlite_master 读取 type 为 table 的实体表，
    /// 排除 sqlite_ 前缀内部表和 sys_migration_history 迁移历史表，按名称排序并去掉空白名称。
    /// </summary>
    private async Task<List<string>> GetTableNamesAsync()
    {
        var rows = await _db.Ado.SqlQueryAsync<TableNameRow>(
            "SELECT name AS Name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' AND name <> 'sys_migration_history' ORDER BY name");
        return rows.Select(x => x.Name).Where(name => !string.IsNullOrWhiteSpace(name)).ToList();
    }

    /// <summary>
    /// 将用户输入表名解析为 SQLite 中的真实表名：要求输入非空，读取允许表名后按忽略大小写精确匹配；
    /// 未命中时抛出 404 业务异常，防止对不存在表或系统表进行元数据探测和代码生成。
    /// </summary>
    private async Task<string> ResolveTableNameAsync(string tableName)
    {
        if (string.IsNullOrWhiteSpace(tableName))
        {
            throw new BusinessException("表名不能为空");
        }

        var names = await GetTableNamesAsync();
        var matched = names.FirstOrDefault(x => string.Equals(x, tableName.Trim(), StringComparison.OrdinalIgnoreCase));
        if (matched is null)
        {
            throw new BusinessException("数据表不存在", 404);
        }

        return matched;
    }

    /// <summary>
    /// 通过 SQLite 参数化表值函数 pragma_table_info(@TableName) 读取指定表字段列表，
    /// 将列名、声明类型、notnull 标志和主键序号映射为字段 DTO；仅当非空且非主键时才标记为可空，
    /// 主键任意排列值均视为非空主键。
    /// </summary>
    private async Task<List<CodeGenColumnDto>> GetColumnsInternalAsync(string tableName)
    {
        var rows = await _db.Ado.SqlQueryAsync<ColumnRow>(
            "SELECT name AS Name, type AS DataType, \"notnull\" AS NotNullFlag, pk AS PrimaryKey FROM pragma_table_info(@TableName)",
            new { TableName = tableName });
        return rows.Select(x => new CodeGenColumnDto
        {
            ColumnName = x.Name,
            DataType = x.DataType ?? string.Empty,
            IsNullable = x.NotNullFlag == 0 && x.PrimaryKey == 0,
            IsPrimaryKey = x.PrimaryKey > 0,
            Comment = SchemaCommentCatalog.GetColumnComment(tableName, x.Name)
        }).ToList();
    }

    /// <summary>
    /// 构建供模板使用的列模型列表：读取表字段并要求至少存在一列；将每个列名经 ToPascal 转为 C# 属性名
    /// （无法转换时回退为 Column），校验转换后的属性名在忽略大小写意义下不重复；随后映射 C# 类型、
    /// 判断是否可空、主键、自增标识主键（整型主键）并解析字符串长度约束，生成 ColumnModel 集合。
    /// </summary>
    private async Task<List<ColumnModel>> BuildColumnModelsAsync(string tableName)
    {
        var columns = await GetColumnsInternalAsync(tableName);
        if (columns.Count == 0)
        {
            throw new BusinessException("数据表没有字段");
        }

        var models = new List<ColumnModel>();
        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var column in columns)
        {
            var propertyName = ToPascal(column.ColumnName);
            if (propertyName.Length == 0)
            {
                propertyName = "Column";
            }

            // 防止不同列名转换为相同 PascalCase 属性名导致生成代码编译冲突。
            if (!usedNames.Add(propertyName))
            {
                throw new BusinessException($"字段 {column.ColumnName} 转换后的属性名 {propertyName} 重复");
            }

            var csharpType = MapCSharpType(column);
            models.Add(new ColumnModel(
                column,
                propertyName,
                csharpType,
                column.IsNullable,
                column.IsPrimaryKey,
                column.IsPrimaryKey && IsIntegerType(column.DataType),
                ParseStringLength(column.DataType)));
        }

        return models;
    }

    /// <summary>
    /// 生成后端 SqlSugar 实体类源码：输出 using、Entities 命名空间、带转义表名的 SugarTable 特性以及
    /// 以实体名命名的类；按列模型逐个输出 SugarColumn 特性（列名、主键、自增、可空）和对应 C# 类型属性，
    /// 非可空字符串属性默认初始化为 string.Empty。返回完整 C# 文件文本。
    /// </summary>
    private static string BuildEntity(string entityName, string tableName, IReadOnlyList<ColumnModel> columns, ColumnModel primaryKey)
    {
        var builder = new StringBuilder();
        builder.AppendLine("using SqlSugar;");
        builder.AppendLine();
        builder.AppendLine("namespace LunarXanadu.Generated.Entities;");
        builder.AppendLine();
        builder.AppendLine($"[SugarTable(\"{EscapeCSharp(tableName)}\")]");
        builder.AppendLine($"public class {entityName}");
        builder.AppendLine("{");
        foreach (var column in columns)
        {
            var nullable = column.CSharpType.EndsWith('?') || column.CSharpType is "string" or "byte[]";
            builder.AppendLine($"    [SugarColumn(ColumnName = \"{EscapeCSharp(column.Source.ColumnName)}\", IsPrimaryKey = {(column.IsPrimaryKey ? "true" : "false")}, IsIdentity = {(column.IsIdentity ? "true" : "false")}, IsNullable = {(column.Nullable ? "true" : "false")})]");
            builder.AppendLine($"    public {column.CSharpType} {column.PropertyName} {{ get; set; }}{(column.CSharpType == "string" && !column.Nullable ? " = string.Empty;" : string.Empty)}");
            builder.AppendLine();
        }

        builder.AppendLine("}");
        return builder.ToString();
    }

    /// <summary>
    /// 生成配套 DTO 源码：包含继承 PagedQuery 的空查询类 Query、包含全部列的 Dto、
    /// 排除主键列的创建请求 CreateRequest（非空字符串加 Required 特性，解析出字符串长度时追加 StringLength 特性），
    /// 以及继承 CreateRequest 的空更新请求类，用于控制器入参和对象映射。返回完整 C# 文件文本。
    /// </summary>
    private static string BuildDtos(string entityName, IReadOnlyList<ColumnModel> columns, ColumnModel primaryKey)
    {
        var builder = new StringBuilder();
        builder.AppendLine("using System.ComponentModel.DataAnnotations;");
        builder.AppendLine("using LunarXanadu.Core.Common;");
        builder.AppendLine();
        builder.AppendLine("namespace LunarXanadu.Generated.Dtos;");
        builder.AppendLine();
        builder.AppendLine($"public class {entityName}Query : PagedQuery");
        builder.AppendLine("{");
        builder.AppendLine("}");
        builder.AppendLine();
        builder.AppendLine($"public class {entityName}Dto");
        builder.AppendLine("{");
        foreach (var column in columns)
        {
            builder.AppendLine($"    public {column.CSharpType} {column.PropertyName} {{ get; set; }}{(column.CSharpType == "string" && !column.Nullable ? " = string.Empty;" : string.Empty)}");
        }

        builder.AppendLine("}");
        builder.AppendLine();
        builder.AppendLine($"public class Create{entityName}Request");
        builder.AppendLine("{");
        foreach (var column in columns.Where(x => !x.IsPrimaryKey))
        {
            if (column.CSharpType == "string" && !column.Nullable)
            {
                builder.AppendLine($"    [Required(ErrorMessage = \"{column.PropertyName}不能为空\")]");
            }

            if (column.StringLength is > 0)
            {
                builder.AppendLine($"    [StringLength({column.StringLength.Value}, ErrorMessage = \"{column.PropertyName}长度不能超过 {column.StringLength.Value}\")]");
            }

            builder.AppendLine($"    public {column.CSharpType} {column.PropertyName} {{ get; set; }}{(column.CSharpType == "string" && !column.Nullable ? " = string.Empty;" : string.Empty)}");
            builder.AppendLine();
        }

        builder.AppendLine("}");
        builder.AppendLine();
        builder.AppendLine($"public class Update{entityName}Request : Create{entityName}Request");
        builder.AppendLine("{");
        builder.AppendLine("}");
        return builder.ToString();
    }

    /// <summary>
    /// 生成后端 CRUD 服务源码：注入 ISqlSugarClient 与 IObjectMapper，包含按关键字模糊查询的分页 GetPageAsync
    /// （从非空非主键字符串列中取前 3 列参与 Contains 匹配，按主键倒序）、按主键详情 GetAsync、
    /// 映射创建 CreateAsync、加载后覆盖非主键列更新 UpdateAsync、校验存在后按主键删除 DeleteAsync，
    /// 以及不存在时抛 404 业务异常的私有 GetEntityAsync。返回完整 C# 文件文本。
    /// </summary>
    private static string BuildService(string entityName, IReadOnlyList<ColumnModel> columns, ColumnModel primaryKey)
    {
        // 仅取前 3 个非空字符串业务列拼接关键字 OR 条件，避免生成过长的搜索表达式。
        var stringColumns = columns
            .Where(x => !x.Nullable && x.CSharpType == "string" && !x.IsPrimaryKey)
            .Take(3)
            .ToList();
        var builder = new StringBuilder();
        builder.AppendLine("using SqlSugar;");
        builder.AppendLine("using LunarXanadu.Core.Abstractions;");
        builder.AppendLine("using LunarXanadu.Core.Common;");
        builder.AppendLine("using LunarXanadu.Generated.Dtos;");
        builder.AppendLine("using LunarXanadu.Generated.Entities;");
        builder.AppendLine();
        builder.AppendLine("namespace LunarXanadu.Application.Services.Modules.Generated;");
        builder.AppendLine();
        builder.AppendLine($"public class {entityName}Service");
        builder.AppendLine("{");
        builder.AppendLine("    private readonly ISqlSugarClient _db;");
        builder.AppendLine("    private readonly IObjectMapper _mapper;");
        builder.AppendLine();
        builder.AppendLine($"    public {entityName}Service(ISqlSugarClient db, IObjectMapper mapper)");
        builder.AppendLine("    {");
        builder.AppendLine("        _db = db;");
        builder.AppendLine("        _mapper = mapper;");
        builder.AppendLine("    }");
        builder.AppendLine();
        builder.AppendLine($"    public async Task<PageResult<{entityName}Dto>> GetPageAsync({entityName}Query query)");
        builder.AppendLine("    {");
        builder.AppendLine("        var keyword = query.Keyword?.Trim();");
        builder.AppendLine("        RefAsync<int> total = 0;");
        builder.AppendLine($"        var queryable = _db.Queryable<{entityName}>();");
        if (stringColumns.Count > 0)
        {
            var condition = string.Join(" || ", stringColumns.Select(x => $"x.{x.PropertyName}.Contains(keyword!)"));
            builder.AppendLine($"        var items = await queryable");
            builder.AppendLine($"            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x => {condition})");
        }
        else
        {
            builder.AppendLine($"        var items = await queryable");
        }

        builder.AppendLine($"            .OrderBy(x => x.{primaryKey.PropertyName}, OrderByType.Desc)");
        builder.AppendLine("            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);");
        builder.AppendLine($"        return new PageResult<{entityName}Dto>");
        builder.AppendLine("        {");
        builder.AppendLine($"            Items = items.Select(x => _mapper.Map<{entityName}Dto>(x)).ToList(),");
        builder.AppendLine("            Total = total,");
        builder.AppendLine("            PageIndex = query.NormalizedPageIndex,");
        builder.AppendLine("            PageSize = query.NormalizedPageSize");
        builder.AppendLine("        };");
        builder.AppendLine("    }");
        builder.AppendLine();
        builder.AppendLine($"    public async Task<{entityName}Dto> GetAsync(long id)");
        builder.AppendLine("    {");
        builder.AppendLine("        var entity = await GetEntityAsync(id);");
        builder.AppendLine($"        return _mapper.Map<{entityName}Dto>(entity);");
        builder.AppendLine("    }");
        builder.AppendLine();
        builder.AppendLine($"    public async Task<long> CreateAsync(Create{entityName}Request request)");
        builder.AppendLine("    {");
        builder.AppendLine($"        var entity = _mapper.Map<{entityName}>(request);");
        builder.AppendLine($"        return await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();");
        builder.AppendLine("    }");
        builder.AppendLine();
        builder.AppendLine($"    public async Task UpdateAsync(long id, Update{entityName}Request request)");
        builder.AppendLine("    {");
        builder.AppendLine("        var entity = await GetEntityAsync(id);");
        foreach (var column in columns.Where(x => !x.IsPrimaryKey))
        {
            builder.AppendLine($"        entity.{column.PropertyName} = request.{column.PropertyName};");
        }

        builder.AppendLine("        await _db.Updateable(entity).ExecuteCommandAsync();");
        builder.AppendLine("    }");
        builder.AppendLine();
        builder.AppendLine("    public async Task DeleteAsync(long id)");
        builder.AppendLine("    {");
        builder.AppendLine("        await GetEntityAsync(id);");
        builder.AppendLine($"        await _db.Deleteable<{entityName}>().Where(x => x.{primaryKey.PropertyName} == id).ExecuteCommandAsync();");
        builder.AppendLine("    }");
        builder.AppendLine();
        builder.AppendLine($"    private async Task<{entityName}> GetEntityAsync(long id)");
        builder.AppendLine("    {");
        builder.AppendLine($"        var entity = await _db.Queryable<{entityName}>().Where(x => x.{primaryKey.PropertyName} == id).FirstAsync();");
        builder.AppendLine("        if (entity is null)");
        builder.AppendLine("        {");
        builder.AppendLine("            throw new BusinessException(\"数据不存在\", 404);");
        builder.AppendLine("        }");
        builder.AppendLine();
        builder.AppendLine("        return entity;");
        builder.AppendLine("    }");
        builder.AppendLine("}");
        return builder.ToString();
    }

    /// <summary>
    /// 生成 ASP.NET Web API 控制器源码：类标注 ApiController、Route 为 api/{moduleName}/{routeSegment}、
    /// Authorize，并注入对应服务；提供 GetPage（列表权限）、Get（列表权限）、Create（新增权限+操作日志）、
    /// Update（修改权限+操作日志）、Delete（删除权限+操作日志）五个接口，统一用 ApiResult 包装返回。
    /// 权限码由 permissionPrefix 拼接 list/create/update/delete 生成，操作日志使用转义后的菜单名。
    /// </summary>
    private static string BuildController(
        string entityName,
        string moduleName,
        string routeSegment,
        string permissionPrefix,
        string menuName)
    {
        var builder = new StringBuilder();
        builder.AppendLine("using Microsoft.AspNetCore.Authorization;");
        builder.AppendLine("using Microsoft.AspNetCore.Mvc;");
        builder.AppendLine("using LunarXanadu.Api.Filters;");
        builder.AppendLine("using LunarXanadu.Core.Common;");
        builder.AppendLine("using LunarXanadu.Generated.Dtos;");
        builder.AppendLine("using LunarXanadu.Application.Services.Modules.Generated;");
        builder.AppendLine();
        builder.AppendLine("namespace LunarXanadu.Api.Controllers.Modules.Generated;");
        builder.AppendLine();
        builder.AppendLine("[ApiController]");
        builder.AppendLine($"[Route(\"api/{moduleName}/{routeSegment}\")]");
        builder.AppendLine("[Authorize]");
        builder.AppendLine($"public class {entityName}Controller : ControllerBase");
        builder.AppendLine("{");
        builder.AppendLine($"    private readonly {entityName}Service _service;");
        builder.AppendLine();
        builder.AppendLine($"    public {entityName}Controller({entityName}Service service)");
        builder.AppendLine("    {");
        builder.AppendLine("        _service = service;");
        builder.AppendLine("    }");
        builder.AppendLine();
        builder.AppendLine("    [HttpGet]");
        builder.AppendLine($"    [Permission(\"{permissionPrefix}:list\")]");
        builder.AppendLine($"    public async Task<ApiResult<PageResult<{entityName}Dto>>> GetPage([FromQuery] {entityName}Query query)");
        builder.AppendLine($"        => ApiResult<PageResult<{entityName}Dto>>.Ok(await _service.GetPageAsync(query));");
        builder.AppendLine();
        builder.AppendLine("    [HttpGet(\"{id:long}\")]");
        builder.AppendLine($"    [Permission(\"{permissionPrefix}:list\")]");
        builder.AppendLine($"    public async Task<ApiResult<{entityName}Dto>> Get(long id)");
        builder.AppendLine($"        => ApiResult<{entityName}Dto>.Ok(await _service.GetAsync(id));");
        builder.AppendLine();
        builder.AppendLine("    [HttpPost]");
        builder.AppendLine($"    [Permission(\"{permissionPrefix}:create\")]");
        builder.AppendLine($"    [OperationLog(\"{EscapeCSharp(menuName)}\", \"新增\")]");
        builder.AppendLine($"    public async Task<ApiResult<long>> Create([FromBody] Create{entityName}Request request)");
        builder.AppendLine("        => ApiResult<long>.Ok(await _service.CreateAsync(request), \"新增成功\");");
        builder.AppendLine();
        builder.AppendLine("    [HttpPut(\"{id:long}\")]");
        builder.AppendLine($"    [Permission(\"{permissionPrefix}:update\")]");
        builder.AppendLine($"    [OperationLog(\"{EscapeCSharp(menuName)}\", \"修改\")]");
        builder.AppendLine($"    public async Task<ApiResult<object?>> Update(long id, [FromBody] Update{entityName}Request request)");
        builder.AppendLine("    {");
        builder.AppendLine("        await _service.UpdateAsync(id, request);");
        builder.AppendLine("        return ApiResult.Ok(null, \"修改成功\");");
        builder.AppendLine("    }");
        builder.AppendLine();
        builder.AppendLine("    [HttpDelete(\"{id:long}\")]");
        builder.AppendLine($"    [Permission(\"{permissionPrefix}:delete\")]");
        builder.AppendLine($"    [OperationLog(\"{EscapeCSharp(menuName)}\", \"删除\")]");
        builder.AppendLine("    public async Task<ApiResult<object?>> Delete(long id)");
        builder.AppendLine("    {");
        builder.AppendLine("        await _service.DeleteAsync(id);");
        builder.AppendLine("        return ApiResult.Ok(null, \"删除成功\");");
        builder.AppendLine("    }");
        builder.AppendLine("}");
        return builder.ToString();
    }

    /// <summary>
    /// 生成前端 API 请求模块源码：引入统一 http 封装，以 /{moduleName}/{routeSegment} 为基础路径，
    /// 导出 getPage（传入查询参数）、getOne（按 id 获取详情）、create、update、remove 五个 CRUD 请求函数，
    /// 路由与后端控制器保持一致。
    /// </summary>
    private static string BuildFrontendApi(string moduleName, string routeSegment)
    {
        return $$"""
import http from './http';

const base = '/{{moduleName}}/{{routeSegment}}';

export const getPage = (params) => http.get(base, { params });
export const getOne = (id) => http.get(`${base}/${id}`);
export const create = (data) => http.post(base, data);
export const update = (id, data) => http.put(`${base}/${id}`, data);
export const remove = (id) => http.delete(`${base}/${id}`);
""";
    }

    /// <summary>
    /// 生成前端 Vue3 单文件页面源码：使用 Ant Design Vue 实现带关键字搜索、分页表格和新增/编辑弹窗的 CRUD 页面；
    /// 表格默认展示前 8 个字段列加操作列，弹窗表单项覆盖所有非主键列并依据 C# 类型选择控件
    /// （布尔用 switch、整型/浮点用 input-number、其余用 input），同时生成对应表单默认值；
    /// 脚本引入生成的 API 模块并按主键字段执行查询、分页、保存和删除操作。返回完整 Vue 文件文本。
    /// </summary>
    private static string BuildFrontendView(
        string entityName,
        IReadOnlyList<ColumnModel> columns,
        string permissionPrefix,
        string apiFileName,
        string menuName)
    {
        // 主键列不允许在编辑表单中修改；表格仅展示前 8 列以免页面过宽。
        var editableColumns = columns.Where(x => !x.IsPrimaryKey).ToList();
        var tableColumns = string.Join(",\n  ", columns.Take(8).Select(c => $"{{ title: '{EscapeJs(c.PropertyName)}', dataIndex: '{ToCamel(c.PropertyName)}', key: '{ToCamel(c.PropertyName)}' }}"));
        var formItems = new StringBuilder();
        foreach (var column in editableColumns)
        {
            var camel = ToCamel(column.PropertyName);
            // 按映射后的 C# 类型生成匹配的表单控件，避免数值/布尔字段被渲染为普通文本框。
            var control = column.CSharpType switch
            {
                "bool" or "bool?" => $"<a-switch v-model:checked=\"form.{camel}\" />",
                "long" or "long?" or "int" or "int?" => $"<a-input-number v-model:value=\"form.{camel}\" style=\"width: 100%\" />",
                "double" or "double?" or "decimal" or "decimal?" => $"<a-input-number v-model:value=\"form.{camel}\" style=\"width: 100%\" />",
                _ => $"<a-input v-model:value=\"form.{camel}\" />"
            };
            formItems.AppendLine($"        <a-form-item label=\"{EscapeVue(column.PropertyName)}\">");
            formItems.AppendLine($"          {control}");
            formItems.AppendLine("        </a-form-item>");
        }

        var emptyFormLines = string.Join(",\n  ", editableColumns.Select(c =>
        {
            var camel = ToCamel(c.PropertyName);
            var defaultValue = c.CSharpType switch
            {
                "bool" or "bool?" => "false",
                "string" => "''",
                _ => "null"
            };
            return $"{camel}: {defaultValue}";
        }));

        return $$"""
<template>
  <div>
    <a-card :bordered="false">
      <div class="toolbar">
        <a-input v-model:value="keyword" placeholder="关键字" allow-clear style="width: 220px" @press-enter="handleSearch" />
        <a-button type="primary" @click="handleSearch">查询</a-button>
      </div>
      <app-data-table
        row-key="{{ToCamel(columns.First(x => x.IsPrimaryKey).PropertyName)}}"
        :columns="columns"
        :data-source="rows"
        :loading="loading"
        :pagination="pagination"
        @refresh="loadData"
        @change="handleTableChange"
      >
        <template #toolbar-buttons>
          <a-button type="primary" @click="openCreate">新增{{EscapeVue(menuName)}}</a-button>
        </template>
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'actions'">
            <a-button type="link" size="small" @click="openEdit(record)">编辑</a-button>
            <a-button type="link" size="small" danger @click="handleDelete(record)">删除</a-button>
          </template>
        </template>
      </app-data-table>
    </a-card>
    <a-modal v-model:open="modal.open" :title="modal.title" :confirm-loading="modal.saving" destroy-on-close @ok="handleSave">
      <a-form layout="vertical">
{{formItems}}
      </a-form>
    </a-modal>
  </div>
</template>

<script setup>
import { onMounted, reactive, ref } from 'vue';
import { message, Modal } from 'ant-design-vue';
import AppDataTable from '../../../components/AppDataTable.vue';
import { getPage, create, update, remove } from '../../../api/{{apiFileName}}';

const loading = ref(false);
const rows = ref([]);
const keyword = ref('');
const columns = [
  {{tableColumns}},
  { title: '操作', key: 'actions', width: 140 }
];
const pagination = reactive({ current: 1, pageSize: 10, total: 0, showSizeChanger: true, showTotal: (total) => `共 ${total} 条` });
const modal = reactive({ open: false, saving: false, title: '', editingId: null });
const form = reactive({});
const pkKey = '{{ToCamel(columns.First(x => x.IsPrimaryKey).PropertyName)}}';

function resetForm(record = {}) {
  Object.assign(form, {
  {{emptyFormLines}}
  });
  if (record) {
    for (const key of Object.keys(form)) {
      if (record[key] !== undefined) {
        form[key] = record[key];
      }
    }
  }
}

async function loadData() {
  loading.value = true;
  try {
    const data = await getPage({ pageIndex: pagination.current, pageSize: pagination.pageSize, keyword: keyword.value || undefined });
    rows.value = data.items || [];
    pagination.total = data.total || 0;
  } finally {
    loading.value = false;
  }
}

function handleSearch() {
  pagination.current = 1;
  loadData();
}

function handleTableChange(pager) {
  pagination.current = pager.current;
  pagination.pageSize = pager.pageSize;
  loadData();
}

function openCreate() {
  modal.title = '新增{{EscapeVue(menuName)}}';
  modal.editingId = null;
  resetForm();
  modal.open = true;
}

function openEdit(record) {
  modal.title = '编辑{{EscapeVue(menuName)}}';
  modal.editingId = record[pkKey];
  resetForm(record);
  modal.open = true;
}

async function handleSave() {
  modal.saving = true;
  try {
    if (modal.editingId === null) {
      await create({ ...form });
    } else {
      await update(modal.editingId, { ...form });
    }
    message.success('保存成功');
    modal.open = false;
    loadData();
  } finally {
    modal.saving = false;
  }
}

function handleDelete(record) {
  Modal.confirm({
    title: '确认删除？',
    okType: 'danger',
    onOk: async () => {
      await remove(record[pkKey]);
      message.success('删除成功');
      loadData();
    }
  });
}

onMounted(loadData);
</script>
""";
    }

    /// <summary>
    /// 生成幂等的 SQLite 菜单与权限初始化脚本：向 sys_menu 插入菜单目录/页面（type 2，权限为 list，
    /// 路径与 Vue 组件路径来自生成路由，父菜单 ID 取请求值且不为负），并插入新增/编辑/删除三个按钮权限
    /// （type 3，分别对应 create/update/delete，挂在菜单权限节点下）；菜单与按钮 INSERT 均带按权限码的
    /// NOT EXISTS 条件避免重复插入，最后将这四个权限菜单赋给 super_admin 角色（sys_role_menu 按角色与菜单
    /// NOT EXISTS 去重）。菜单名称与权限前缀先经 SQL 字面量转义，防止单引号破坏语句。
    /// </summary>
    private static string BuildMenuSql(
        string tableName,
        string entityName,
        string moduleName,
        string routeSegment,
        string component,
        string menuPath,
        string permissionPrefix,
        string menuName,
        long parentMenuId)
    {
        // 外部传入的菜单名与权限前缀拼入 SQL 字符串字面量前必须转义单引号。
        var menuNameSql = SqlLiteral(menuName);
        var permission = SqlLiteral(permissionPrefix);
        var comment = $"-- 代码生成菜单：表 {tableName}，实体 {entityName}，模块 {moduleName}";
        var parentId = Math.Max(0, parentMenuId);
        return $$"""
{{comment}}
INSERT INTO sys_menu (create_by, create_time, is_deleted, parent_id, name, type, path, component, permission_code, icon, sort, visible, keep_alive, is_external, status, remark)
SELECT 'system', datetime('now', 'localtime'), 0, {{parentId}}, '{{menuNameSql}}', 2, '{{SqlLiteral(menuPath)}}', '{{SqlLiteral(component)}}', '{{permission}}:list', 'AppstoreOutlined', 99, 1, 1, 0, 1, '代码生成菜单'
WHERE NOT EXISTS (SELECT 1 FROM sys_menu WHERE permission_code = '{{permission}}:list' AND is_deleted = 0);

INSERT INTO sys_menu (create_by, create_time, is_deleted, parent_id, name, type, path, component, permission_code, icon, sort, visible, keep_alive, is_external, status, remark)
SELECT 'system', datetime('now', 'localtime'), 0,
       (SELECT id FROM sys_menu WHERE permission_code = '{{permission}}:list' AND is_deleted = 0 ORDER BY id LIMIT 1),
       '新增', 3, NULL, NULL, '{{permission}}:create', NULL, 1, 0, 0, 0, 1, '代码生成按钮'
WHERE NOT EXISTS (SELECT 1 FROM sys_menu WHERE permission_code = '{{permission}}:create' AND is_deleted = 0);

INSERT INTO sys_menu (create_by, create_time, is_deleted, parent_id, name, type, path, component, permission_code, icon, sort, visible, keep_alive, is_external, status, remark)
SELECT 'system', datetime('now', 'localtime'), 0,
       (SELECT id FROM sys_menu WHERE permission_code = '{{permission}}:list' AND is_deleted = 0 ORDER BY id LIMIT 1),
       '编辑', 3, NULL, NULL, '{{permission}}:update', NULL, 2, 0, 0, 0, 1, '代码生成按钮'
WHERE NOT EXISTS (SELECT 1 FROM sys_menu WHERE permission_code = '{{permission}}:update' AND is_deleted = 0);

INSERT INTO sys_menu (create_by, create_time, is_deleted, parent_id, name, type, path, component, permission_code, icon, sort, visible, keep_alive, is_external, status, remark)
SELECT 'system', datetime('now', 'localtime'), 0,
       (SELECT id FROM sys_menu WHERE permission_code = '{{permission}}:list' AND is_deleted = 0 ORDER BY id LIMIT 1),
       '删除', 3, NULL, NULL, '{{permission}}:delete', NULL, 3, 0, 0, 0, 1, '代码生成按钮'
WHERE NOT EXISTS (SELECT 1 FROM sys_menu WHERE permission_code = '{{permission}}:delete' AND is_deleted = 0);

INSERT INTO sys_role_menu (role_id, menu_id, create_time)
SELECT r.id, m.id, datetime('now', 'localtime')
FROM sys_role r, sys_menu m
WHERE r.code = 'super_admin' AND r.is_deleted = 0
  AND m.is_deleted = 0
  AND m.permission_code IN ('{{permission}}:list', '{{permission}}:create', '{{permission}}:update', '{{permission}}:delete')
  AND NOT EXISTS (SELECT 1 FROM sys_role_menu rm WHERE rm.role_id = r.id AND rm.menu_id = m.id);
""";
    }

    /// <summary>
    /// 将 SQLite 列声明类型映射为生成代码使用的 C# 类型：包含 INT 映射为 long，
    /// 包含 CHAR/CLOB/TEXT 或类型为空映射为 string，包含 REAL/FLOA/DOUB 映射为 double，
    /// 包含 DEC/NUM 映射为 decimal，包含 DATE/TIME 映射为 DateTime，包含 BLOB 映射为 byte[]，
    /// 其余回退为 string；可空值类型统一追加 ?，string 与 byte[] 保持引用类型可空语义不追加。
    /// </summary>
    private static string MapCSharpType(CodeGenColumnDto column)
    {
        var sqlType = (column.DataType ?? string.Empty).ToUpperInvariant();
        string type;
        if (sqlType.Contains("INT"))
        {
            type = "long";
        }
        else if (sqlType.Contains("CHAR") || sqlType.Contains("CLOB") || sqlType.Contains("TEXT") || string.IsNullOrWhiteSpace(sqlType))
        {
            type = "string";
        }
        else if (sqlType.Contains("REAL") || sqlType.Contains("FLOA") || sqlType.Contains("DOUB"))
        {
            type = "double";
        }
        else if (sqlType.Contains("DEC") || sqlType.Contains("NUM"))
        {
            type = "decimal";
        }
        else if (sqlType.Contains("DATE") || sqlType.Contains("TIME"))
        {
            type = "DateTime";
        }
        else if (sqlType.Contains("BLOB"))
        {
            type = "byte[]";
        }
        else
        {
            type = "string";
        }

        // 可空字符串同样追加 ?，避免生成实体与 DTO 在 nullable 启用时出现 CS8618 未初始化警告
        if (column.IsNullable && type != "byte[]")
        {
            type += "?";
        }

        return type;
    }

    /// <summary>
    /// 判断 SQLite 列类型是否属于整型：将类型名统一转大写后检查是否包含 INT 子串，
    /// 用于限制仅整型主键表可生成代码并标记整型主键为自增标识列。
    /// </summary>
    private static bool IsIntegerType(string? dataType)
    {
        var sqlType = (dataType ?? string.Empty).ToUpperInvariant();
        return sqlType.Contains("INT");
    }

    /// <summary>
    /// 从 SQL 类型声明中解析字符串最大长度：用正则提取左括号后的第一段数字，
    /// 仅当成功解析且在 1 到 4000 范围内时返回该长度（用于生成 StringLength 校验特性），否则返回 null。
    /// </summary>
    private static int? ParseStringLength(string? dataType)
    {
        if (string.IsNullOrWhiteSpace(dataType))
        {
            return null;
        }

        var match = Regex.Match(dataType, @"\((\d+)");
        return match.Success && int.TryParse(match.Groups[1].Value, out var length) && length is > 0 and <= 4000
            ? length
            : null;
    }

    /// <summary>
    /// 将任意命名文本转换为 PascalCase 标识符：按非字母数字字符切分，逐段将首字符大写并保留其余字符，
    /// 再拼接为结果；无有效片段返回空字符串，若结果以数字开头则前置字母 T，满足 C# 标识符和实体名规则。
    /// </summary>
    private static string ToPascal(string name)
    {
        var parts = Regex.Split(name.Trim(), "[^A-Za-z0-9]+")
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .ToList();
        if (parts.Count == 0)
        {
            return string.Empty;
        }

        var builder = new StringBuilder();
        foreach (var part in parts)
        {
            builder.Append(char.ToUpperInvariant(part[0]));
            if (part.Length > 1)
            {
                builder.Append(part[1..]);
            }
        }

        var result = builder.ToString();
        if (result.Length > 0 && char.IsDigit(result[0]))
        {
            result = "T" + result;
        }

        return result;
    }

    /// <summary>
    /// 将 PascalCase 属性名转换为 camelCase 前端字段名：把首字符转为小写，其余字符保持不变；
    /// 输入为空时原样返回，用于 Vue 模板、表格 dataIndex、表单绑定和主键 row-key 与后端 JSON 命名对齐。
    /// </summary>
    private static string ToCamel(string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return name;
        }

        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    /// <summary>
    /// 将 PascalCase 实体名转换为 snake_case 权限码片段：连字符、空格、点号转为下划线并合并连续分隔，
    /// 大写字母转小写，且当前面是小写字母或数字时插入下划线以分隔单词边界（如 UserRole 转为 user_role），
    /// 最后去掉首尾下划线；常用于拼接模块:权限动作前缀。
    /// </summary>
    private static string ToSnake(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return string.Empty;
        }

        var builder = new StringBuilder();
        for (var i = 0; i < name.Length; i++)
        {
            var current = name[i];
            if (current is '-' or ' ' or '.')
            {
                if (builder.Length > 0 && builder[^1] != '_')
                {
                    builder.Append('_');
                }

                continue;
            }

            if (char.IsUpper(current))
            {
                if (i > 0 && builder.Length > 0 && builder[^1] != '_' && (char.IsLower(name[i - 1]) || char.IsDigit(name[i - 1])))
                {
                    builder.Append('_');
                }

                builder.Append(char.ToLowerInvariant(current));
            }
            else
            {
                builder.Append(char.ToLowerInvariant(current));
            }
        }

        return builder.ToString().Trim('_');
    }

    /// <summary>
    /// 将 PascalCase 实体名转换为 kebab-case 路由段：遇到大写字母或下划线时在非开头位置插入连字符并转小写，
    /// 其余字符转小写，最后去除首尾连字符；用于生成 URL 路由、Vue 目录名和前端 API 文件名。
    /// </summary>
    private static string ToKebab(string name)
    {
        var builder = new StringBuilder();
        for (var i = 0; i < name.Length; i++)
        {
            var current = name[i];
            if (char.IsUpper(current))
            {
                if (builder.Length > 0 && builder[^1] != '-')
                {
                    builder.Append('-');
                }

                builder.Append(char.ToLowerInvariant(current));
            }
            else if (current == '_')
            {
                if (builder.Length > 0 && builder[^1] != '-')
                {
                    builder.Append('-');
                }
            }
            else
            {
                builder.Append(char.ToLowerInvariant(current));
            }
        }

        return builder.ToString().Trim('-');
    }

    /// <summary>
    /// 转义 C# 字符串字面量内容：把反斜杠替换为双反斜杠、双引号替换为反斜杠加双引号，
    /// 用于生成代码中的表名、列名、菜单名等字符串与特性参数，避免破坏生成源码语法。
    /// </summary>
    private static string EscapeCSharp(string? value)
        => (value ?? string.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"");

    /// <summary>
    /// 转义 JavaScript 单引号字符串内容：反斜杠替换为双反斜杠、单引号替换为反斜杠加单引号，
    /// 用于生成 Vue 表格列标题、字段键等 JS 单引号字面量，避免语法错误。
    /// </summary>
    private static string EscapeJs(string? value)
        => (value ?? string.Empty).Replace("\\", "\\\\").Replace("'", "\\'");

    /// <summary>
    /// 转义生成 Vue 模板中的文本与字符串内容：复用 C# 字符串转义规则处理反斜杠与双引号，
    /// 用于菜单名称、表单标签和弹窗标题等模板文本，避免引号截断代码或标签属性。
    /// </summary>
    private static string EscapeVue(string? value)
        => EscapeCSharp(value);

    /// <summary>
    /// 转义 SQL 字符串字面量：将单引号替换为两个连续单引号，防止菜单名、权限码等外部输入
    /// 在生成的 SQLite 菜单 SQL 中造成语法错误或 SQL 注入。
    /// </summary>
    private static string SqlLiteral(string? value)
        => (value ?? string.Empty).Replace("'", "''");

    /// <summary>
    /// sqlite_master 表名查询结果行模型，仅映射 Name 字段用于提取用户表名称。
    /// </summary>
    private sealed class TableNameRow
    {
        /// <summary>
        /// SQLite 中查询到的表名称。
        /// </summary>
        public string Name { get; set; } = string.Empty;
    }

    /// <summary>
    /// pragma_table_info 字段元数据查询结果行模型，映射列名、声明类型、notnull 标志和主键序号。
    /// </summary>
    private sealed class ColumnRow
    {
        /// <summary>
        /// 数据列名称。
        /// </summary>
        public string Name { get; set; } = string.Empty;
        /// <summary>
        /// SQLite 列声明类型（如 INTEGER、TEXT、VARCHAR(64)），用于映射 C# 类型和解析长度。
        /// </summary>
        public string? DataType { get; set; }
        /// <summary>
        /// notnull 约束标志：0 表示允许为空，非 0 表示非空。
        /// </summary>
        public int NotNullFlag { get; set; }
        /// <summary>
        /// 主键序号：0 表示非主键，大于 0 表示主键（复合主键时每个主键列序号不同）。
        /// </summary>
        public int PrimaryKey { get; set; }
    }

    /// <summary>
    /// 生成模板使用的列模型：在原始列 DTO 基础上附带转换后的 C# 属性名、C# 类型、是否可空、
    /// 是否主键、是否整型主键（生成实体时作为 IsIdentity 标识列）以及解析出的字符串长度，
    /// 供实体、DTO、服务和前端模板共同使用。
    /// </summary>
    private sealed record ColumnModel(
        CodeGenColumnDto Source,
        string PropertyName,
        string CSharpType,
        bool Nullable,
        bool IsPrimaryKey,
        bool IsIdentity,
        int? StringLength);
}
