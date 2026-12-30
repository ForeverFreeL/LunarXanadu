// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/CodeGenService.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

/// <summary>
/// 单表代码生成器：读取 SQLite 表结构，生成实体、DTO、服务、控制器、前端页面、API 与菜单 SQL。
/// </summary>
public class CodeGenService
{
    private static readonly Regex EntityNameRegex = new("^[A-Z][A-Za-z0-9]{1,63}$", RegexOptions.Compiled);
    private static readonly Regex ModuleNameRegex = new("^[a-z][a-z0-9_]{1,31}$", RegexOptions.Compiled);
    private readonly ISqlSugarClient _db;
    private readonly CodeGenSettings _settings;
    private readonly ILogger<CodeGenService> _logger;

    /// <summary>
    /// 构造函数：初始化 CodeGenService 实例及其依赖
    /// </summary>
    public CodeGenService(ISqlSugarClient db, CodeGenSettings settings, ILogger<CodeGenService> logger)
    {
        _db = db;
        _settings = settings;
        _logger = logger;
    }

    /// <summary>
    /// 获取表（CodeGenService.GetTablesAsync）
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
                EntityNameSuggestion = ToPascal(name)
            });
        }

        return result;
    }

    /// <summary>
    /// 获取表格列（CodeGenService.GetColumnsAsync）
    /// </summary>
    public async Task<List<CodeGenColumnDto>> GetColumnsAsync(string tableName)
    {
        var table = await ResolveTableNameAsync(tableName);
        return await GetColumnsInternalAsync(table);
    }

    /// <summary>
    /// 获取历史（CodeGenService.GetHistoryAsync）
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
    /// 生成（CodeGenService.GenerateAsync）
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

        var permissionPrefix = $"{moduleName}:{ToSnake(entityName)}";
        var routeSegment = ToKebab(entityName);
        var vueComponent = $"{moduleName}/{routeSegment}/index";
        var menuPath = $"/{moduleName}/{routeSegment}";
        var apiFileName = $"{moduleName}-{routeSegment}";

        var files = new List<CodeGenFileDto>
        {
            new()
            {
                Path = $"src/backend/LunarXanadu.Generated/Entities/{entityName}.cs",
                Language = "csharp",
                Content = BuildEntity(entityName, tableName, columns, primaryKey)
            },
            new()
            {
                Path = $"src/backend/LunarXanadu.Generated/Dtos/{entityName}Dtos.cs",
                Language = "csharp",
                Content = BuildDtos(entityName, columns, primaryKey)
            },
            new()
            {
                Path = $"src/backend/LunarXanadu.Generated/Services/{entityName}Service.cs",
                Language = "csharp",
                Content = BuildService(entityName, columns, primaryKey)
            },
            new()
            {
                Path = $"src/backend/LunarXanadu.Api/Controllers/{entityName}Controller.cs",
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
            Path = $"sql/{tableName}_menu.sql",
            Language = "sql",
            Content = menuSql
        });

        var history = new SysCodegenHistory
        {
            TableName = tableName,
            EntityName = entityName,
            ModuleName = moduleName,
            FileCount = files.Count,
            CreateBy = currentAccount,
            CreateTime = DateTime.Now
        };
        history.Id = await _db.Insertable(history).ExecuteReturnBigIdentityAsync();

        if (_settings.WriteFiles && !string.IsNullOrWhiteSpace(_settings.OutputPath))
        {
            await WriteFilesAsync(files);
        }

        return new CodeGenResultDto
        {
            TableName = tableName,
            EntityName = entityName,
            ModuleName = moduleName,
            Files = files,
            MenuSql = menuSql,
            HistoryId = history.Id
        };
    }

    /// <summary>
    /// 写入文件（CodeGenService.WriteFilesAsync）
    /// </summary>
    private async Task WriteFilesAsync(IEnumerable<CodeGenFileDto> files)
    {
        var root = Path.GetFullPath(_settings.OutputPath);
        var rootWithSeparator = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        Directory.CreateDirectory(root);
        var count = 0;
        foreach (var file in files)
        {
            var relative = file.Path
                .Replace('/', Path.DirectorySeparatorChar)
                .Replace('\\', Path.DirectorySeparatorChar)
                .TrimStart(Path.DirectorySeparatorChar);
            var fullPath = Path.GetFullPath(Path.Combine(root, relative));
            if (!fullPath.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"代码生成输出路径越界：{file.Path}");
            }

            var directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            await File.WriteAllTextAsync(fullPath, file.Content, new UTF8Encoding(false));
            count++;
        }

        _logger.LogInformation("代码生成文件已写入 OutputPath={OutputPath} FileCount={FileCount}", root, count);
    }

    /// <summary>
    /// 获取表 Names（CodeGenService.GetTableNamesAsync）
    /// </summary>
    private async Task<List<string>> GetTableNamesAsync()
    {
        var rows = await _db.Ado.SqlQueryAsync<TableNameRow>(
            "SELECT name AS Name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' AND name <> 'sys_migration_history' ORDER BY name");
        return rows.Select(x => x.Name).Where(name => !string.IsNullOrWhiteSpace(name)).ToList();
    }

    /// <summary>
    /// 解析表名称（CodeGenService.ResolveTableNameAsync）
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
    /// 获取表格列 Internal（CodeGenService.GetColumnsInternalAsync）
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
            IsPrimaryKey = x.PrimaryKey > 0
        }).ToList();
    }

    /// <summary>
    /// 构建列模型（CodeGenService.BuildColumnModelsAsync）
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
    /// 构建实体（CodeGenService.BuildEntity）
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
    /// 构建 Dtos（CodeGenService.BuildDtos）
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
    /// 构建服务（CodeGenService.BuildService）
    /// </summary>
    private static string BuildService(string entityName, IReadOnlyList<ColumnModel> columns, ColumnModel primaryKey)
    {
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
        builder.AppendLine("namespace LunarXanadu.Generated.Services;");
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
    /// 构建控制器（CodeGenService.BuildController）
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
        builder.AppendLine("using LunarXanadu.Generated.Services;");
        builder.AppendLine();
        builder.AppendLine("namespace LunarXanadu.Api.Controllers;");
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
    /// 构建 Frontend 接口（CodeGenService.BuildFrontendApi）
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
    /// 构建 Frontend 视图（CodeGenService.BuildFrontendView）
    /// </summary>
    private static string BuildFrontendView(
        string entityName,
        IReadOnlyList<ColumnModel> columns,
        string permissionPrefix,
        string apiFileName,
        string menuName)
    {
        var editableColumns = columns.Where(x => !x.IsPrimaryKey).ToList();
        var tableColumns = string.Join(",\n  ", columns.Take(8).Select(c => $"{{ title: '{EscapeJs(c.PropertyName)}', dataIndex: '{ToCamel(c.PropertyName)}', key: '{ToCamel(c.PropertyName)}' }}"));
        var formItems = new StringBuilder();
        foreach (var column in editableColumns)
        {
            var camel = ToCamel(column.PropertyName);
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
        <a-button type="primary" @click="openCreate">新增{{EscapeVue(menuName)}}</a-button>
      </div>
      <a-table row-key="{{ToCamel(columns.First(x => x.IsPrimaryKey).PropertyName)}}" :columns="columns" :data-source="rows" :loading="loading" :pagination="pagination" @change="handleTableChange">
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'actions'">
            <a-button type="link" size="small" @click="openEdit(record)">编辑</a-button>
            <a-button type="link" size="small" danger @click="handleDelete(record)">删除</a-button>
          </template>
        </template>
      </a-table>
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
    /// 构建菜单 SQL（CodeGenService.BuildMenuSql）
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
    /// 映射 C Sharp 类型（CodeGenService.MapCSharpType）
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

        if (column.IsNullable && type is not ("string" or "byte[]"))
        {
            type += "?";
        }

        return type;
    }

    /// <summary>
    /// Is Integer 类型（CodeGenService.IsIntegerType）
    /// </summary>
    private static bool IsIntegerType(string? dataType)
    {
        var sqlType = (dataType ?? string.Empty).ToUpperInvariant();
        return sqlType.Contains("INT");
    }

    /// <summary>
    /// 解析 String Length（CodeGenService.ParseStringLength）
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
    /// 转 Pascal（CodeGenService.ToPascal）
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
    /// 转 Camel（CodeGenService.ToCamel）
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
    /// 转 Snake（CodeGenService.ToSnake）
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
    /// 转 Kebab（CodeGenService.ToKebab）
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
    /// 转义 C Sharp（CodeGenService.EscapeCSharp）
    /// </summary>
    private static string EscapeCSharp(string? value)
        => (value ?? string.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"");

    /// <summary>
    /// 转义 Js（CodeGenService.EscapeJs）
    /// </summary>
    private static string EscapeJs(string? value)
        => (value ?? string.Empty).Replace("\\", "\\\\").Replace("'", "\\'");

    /// <summary>
    /// 转义 Vue（CodeGenService.EscapeVue）
    /// </summary>
    private static string EscapeVue(string? value)
        => EscapeCSharp(value);

    /// <summary>
    /// SQL Literal（CodeGenService.SqlLiteral）
    /// </summary>
    private static string SqlLiteral(string? value)
        => (value ?? string.Empty).Replace("'", "''");

    /// <summary>
    /// TableNameRow：类型定义（src/backend/LunarXanadu.Application/Services/CodeGenService.cs）
    /// </summary>
    private sealed class TableNameRow
    {
        /// <summary>
        /// Name 属性：名称
        /// </summary>
        public string Name { get; set; } = string.Empty;
    }

    /// <summary>
    /// ColumnRow：类型定义（src/backend/LunarXanadu.Application/Services/CodeGenService.cs）
    /// </summary>
    private sealed class ColumnRow
    {
        /// <summary>
        /// Name 属性：名称
        /// </summary>
        public string Name { get; set; } = string.Empty;
        /// <summary>
        /// DataType 属性：数据类型
        /// </summary>
        public string? DataType { get; set; }
        /// <summary>
        /// NotNullFlag 属性：Not Null 标志
        /// </summary>
        public int NotNullFlag { get; set; }
        /// <summary>
        /// PrimaryKey 属性：Primary 密钥
        /// </summary>
        public int PrimaryKey { get; set; }
    }

    /// <summary>
    /// ColumnModel：记录类型（src/backend/LunarXanadu.Application/Services/CodeGenService.cs）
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
