// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Modules/Print/PrintDataSourceService.cs
// 主要职责：解析与查询菜单绑定的数据表/数据库视图元数据：列出可选数据表与视图、读取字段结构、
//           读取菜单绑定的主表与多张表体（明细表）数据源及示例数据，按主表记录关联查询表体数据行；
//           所有对象名与字段名均先校验存在于 sqlite_master/表字段并做标识符转义，防止任意 SQL 注入。
// ------------------------------------------------------------
using System.Data;
using System.Globalization;
using SqlSugar;
using LunarXanadu.Application.Common;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Modules.Print;

/// <summary>
/// 打印数据源应用服务：连接菜单多数据绑定（主表 + 多张表体）与打印模板设计器/渲染服务，
/// 提供安全的元数据读取与行数据查询能力，不修改任何业务数据。
/// </summary>
public class PrintDataSourceService
{
    /// <summary>SqlSugar 数据库客户端，用于查询 sqlite_master、pragma_table_info、菜单绑定与数据源行。</summary>
    private readonly ISqlSugarClient _db;

    /// <summary>注入数据库客户端；构造时不查询任何元数据。</summary>
    public PrintDataSourceService(ISqlSugarClient db)
    {
        _db = db;
    }

    /// <summary>
    /// 查询可绑定的数据表或数据库视图列表：校验类型为 table/view，从 sqlite_master 读取名称并统计字段数，
    /// 返回按名称排序的对象列表；隐藏 sqlite_ 系统表与迁移历史表。
    /// </summary>
    public async Task<List<PrintDataSourceObjectDto>> GetObjectsAsync(string type)
    {
        var normalizedType = NormalizeType(type);
        var names = await _db.Ado.SqlQueryAsync<string>(
            "SELECT name FROM sqlite_master WHERE type = @type AND name NOT LIKE 'sqlite_%' AND name <> 'sys_migration_history' ORDER BY name",
            new SugarParameter("@type", normalizedType));
        var result = new List<PrintDataSourceObjectDto>();
        foreach (var name in names)
        {
            var fields = await ReadColumnsAsync(normalizedType, name);
            result.Add(new PrintDataSourceObjectDto { Name = name, Type = normalizedType, ColumnCount = fields.Count });
        }

        return result;
    }

    /// <summary>
    /// 读取指定数据表或视图的字段元数据：先校验对象存在且类型匹配，再通过 pragma_table_info 读取列名、类型、
    /// 是否主键、是否可空并附加实体注释目录中的中文说明。
    /// </summary>
    public async Task<List<PrintDataSourceFieldDto>> GetFieldsAsync(string type, string name)
    {
        var normalizedType = NormalizeType(type);
        var actualName = await ResolveObjectAsync(normalizedType, name);
        return await ReadColumnsAsync(normalizedType, actualName);
    }

    /// <summary>
    /// 校验旧版单表菜单数据绑定：两者均为空表示解除绑定直接通过；只填一项、类型非法或数据库对象不存在时抛出业务异常。
    /// </summary>
    public async Task ValidateMenuBindingAsync(string? type, string? name)
    {
        var normalizedType = type?.Trim().ToLowerInvariant() ?? string.Empty;
        var normalizedName = name?.Trim() ?? string.Empty;
        if (normalizedType.Length == 0 && normalizedName.Length == 0)
        {
            return;
        }

        if (normalizedType.Length == 0 || normalizedName.Length == 0)
        {
            throw new BusinessException("数据源类型与数据源名称必须同时填写");
        }

        normalizedType = NormalizeType(normalizedType);
        _ = await ResolveObjectAsync(normalizedType, normalizedName);
    }

    /// <summary>
    /// 校验并规范化菜单多数据源绑定列表：要求名称非空、菜单内唯一且不含英文句点（用于表体字段组合键分隔）；
    /// 有绑定时必须且只能存在一张主表；每个绑定数据源必须在数据库中真实存在且类型匹配；
    /// 表体必须配置与主表关联字段和表体关联字段，且字段分别存在于主表/表体数据源中；排序按提交顺序重排。
    /// </summary>
    /// <param name="input">请求提交的数据绑定列表。</param>
    /// <returns>规范化并校验通过的绑定列表，可空列表表示解除全部绑定。</returns>
    public async Task<List<SaveMenuDataBindingRequest>> NormalizeMenuBindingsAsync(IReadOnlyList<SaveMenuDataBindingRequest>? input)
    {
        if (input is null || input.Count == 0)
        {
            return [];
        }

        var normalized = new List<SaveMenuDataBindingRequest>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var fieldCache = new Dictionary<string, List<PrintDataSourceFieldDto>>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in input)
        {
            var name = (raw.Name ?? string.Empty).Trim();
            if (name.Length == 0)
            {
                throw new BusinessException("数据绑定名称不能为空");
            }

            if (name.Contains('.'))
            {
                throw new BusinessException($"数据绑定名称不能包含英文句点：{name}");
            }

            if (!names.Add(name))
            {
                throw new BusinessException($"数据绑定名称重复：{name}");
            }

            var type = NormalizeType(raw.DataSourceType);
            var sourceName = (raw.DataSourceName ?? string.Empty).Trim();
            if (sourceName.Length == 0)
            {
                throw new BusinessException($"数据绑定「{name}」的数据源名称不能为空");
            }

            // 校验数据源对象真实存在且类型匹配，同时缓存字段清单供关联字段校验复用。
            var fields = await GetFieldsAsync(type, sourceName);
            fieldCache[BindingCacheKey(type, sourceName)] = fields;
            normalized.Add(new SaveMenuDataBindingRequest
            {
                Name = name,
                IsMaster = raw.IsMaster,
                DataSourceType = type,
                DataSourceName = sourceName,
                MasterField = TrimToNull(raw.MasterField),
                DetailField = TrimToNull(raw.DetailField),
                Sort = normalized.Count
            });
        }

        var masters = normalized.Where(x => x.IsMaster).ToList();
        if (masters.Count != 1)
        {
            throw new BusinessException("菜单数据绑定必须且只能包含一张主表");
        }

        var master = masters[0];
        // 主表不保存关联字段，避免前端切换角色后残留无效配置。
        master.MasterField = null;
        master.DetailField = null;
        var masterFields = fieldCache[BindingCacheKey(master.DataSourceType, master.DataSourceName)];
        var masterFieldNames = masterFields.Select(x => x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var detail in normalized.Where(x => !x.IsMaster))
        {
            if (detail.MasterField is null || detail.DetailField is null)
            {
                throw new BusinessException($"表体「{detail.Name}」必须配置主表关联字段和表体关联字段");
            }

            if (!masterFieldNames.Contains(detail.MasterField))
            {
                throw new BusinessException($"表体「{detail.Name}」的主表关联字段不存在：{detail.MasterField}");
            }

            var detailFields = fieldCache[BindingCacheKey(detail.DataSourceType, detail.DataSourceName)];
            if (!detailFields.Any(x => string.Equals(x.Name, detail.DetailField, StringComparison.OrdinalIgnoreCase)))
            {
                throw new BusinessException($"表体「{detail.Name}」的关联字段不存在：{detail.DetailField}");
            }

            // 统一使用表体数据源中真实字段名大小写，确保后续查询条件列名一致。
            detail.DetailField = detailFields.First(x => string.Equals(x.Name, detail.DetailField, StringComparison.OrdinalIgnoreCase)).Name;
        }

        return normalized;
    }

    /// <summary>
    /// 读取指定菜单的有效数据绑定列表：优先读取 sys_menu_data_binding 中未删除记录（主表在前、按 Sort/Id 排序）；
    /// 若尚无绑定记录但菜单表保留旧单表字段，则回退为一条内存中的主表绑定以兼容历史数据。
    /// </summary>
    public async Task<List<SysMenuDataBinding>> GetMenuBindingsAsync(long menuId)
    {
        var bindings = await _db.Queryable<SysMenuDataBinding>()
            .Where(x => x.MenuId == menuId && !x.IsDeleted)
            .OrderBy(x => x.Sort, OrderByType.Asc)
            .OrderBy(x => x.Id, OrderByType.Asc)
            .ToListAsync();
        if (bindings.Count > 0)
        {
            return bindings
                .OrderByDescending(x => x.IsMaster)
                .ThenBy(x => x.Sort)
                .ThenBy(x => x.Id)
                .ToList();
        }

        var menu = await _db.Queryable<SysMenu>().Where(x => x.Id == menuId && !x.IsDeleted).FirstAsync();
        if (menu is null || string.IsNullOrWhiteSpace(menu.DataSourceName) || string.IsNullOrWhiteSpace(menu.DataSourceType))
        {
            return [];
        }

        var type = menu.DataSourceType.Trim().ToLowerInvariant();
        if (type is not ("table" or "view"))
        {
            return [];
        }

        return
        [
            new SysMenuDataBinding
            {
                MenuId = menu.Id,
                Name = "主表",
                IsMaster = true,
                DataSourceType = type,
                DataSourceName = menu.DataSourceName.Trim(),
                Sort = 0
            }
        ];
    }

    /// <summary>
    /// 返回已配置数据源绑定的页面菜单列表（启用与停用均返回，仅过滤未删除），按排序值与主键升序，
    /// 供打印模板编辑时选择绑定菜单；旧单表主表字段或新绑定表任一生效都会返回。
    /// </summary>
    public async Task<List<PrintableMenuDto>> GetPrintableMenusAsync()
    {
        var menus = await _db.Queryable<SysMenu>()
            .Where(x => !x.IsDeleted && x.Type == 2 && x.DataSourceName != null && x.DataSourceName != "")
            .OrderBy(x => x.Sort, OrderByType.Asc)
            .OrderBy(x => x.Id, OrderByType.Asc)
            .ToListAsync();
        var boundMenuIds = (await _db.Queryable<SysMenuDataBinding>()
                .Where(x => !x.IsDeleted)
                .Select(x => x.MenuId)
                .Distinct()
                .ToListAsync())
            .ToHashSet();
        var unlisted = await _db.Queryable<SysMenu>()
            .Where(x => !x.IsDeleted && x.Type == 2 && (x.DataSourceName == null || x.DataSourceName == ""))
            .OrderBy(x => x.Sort, OrderByType.Asc)
            .OrderBy(x => x.Id, OrderByType.Asc)
            .ToListAsync();
        menus.AddRange(unlisted.Where(x => boundMenuIds.Contains(x.Id)));

        var result = new List<PrintableMenuDto>();
        foreach (var menu in menus.OrderBy(x => x.Sort).ThenBy(x => x.Id))
        {
            var bindings = await GetMenuBindingsAsync(menu.Id);
            var master = bindings.FirstOrDefault(x => x.IsMaster) ?? bindings.FirstOrDefault();
            if (master is null)
            {
                continue;
            }

            result.Add(new PrintableMenuDto
            {
                Id = menu.Id,
                Name = menu.Name,
                Path = menu.Path,
                DataSourceType = master.DataSourceType,
                DataSourceName = master.DataSourceName,
                BindingCount = bindings.Count
            });
        }

        return result;
    }

    /// <summary>
    /// 查询指定菜单的数据绑定信息：返回全部绑定（主表在前、表体按排序）的字段元数据与最多 3 条示例数据；
    /// 顶层旧单表字段保留主表数据以兼容旧打印模板与旧接口调用，Bindings 供新版设计器分组展示字段。
    /// </summary>
    public async Task<PrintMenuDataSourceDto> GetMenuDataSourceAsync(long menuId)
    {
        var menu = await _db.Queryable<SysMenu>()
            .Where(x => x.Id == menuId && !x.IsDeleted)
            .FirstAsync()
            ?? throw new BusinessException("菜单不存在或已删除", 404);
        var bindings = await GetMenuBindingsAsync(menuId);
        if (bindings.Count == 0)
        {
            throw new BusinessException("该菜单尚未绑定数据表或数据库视图");
        }

        var bindingDtos = new List<PrintMenuBindingSourceDto>();
        foreach (var binding in bindings)
        {
            var fields = await GetFieldsAsync(binding.DataSourceType, binding.DataSourceName);
            var sampleRows = await QueryRowsAsync(binding.DataSourceType, binding.DataSourceName, null, 3);
            bindingDtos.Add(new PrintMenuBindingSourceDto
            {
                Name = binding.Name,
                IsMaster = binding.IsMaster,
                DataSourceType = binding.DataSourceType,
                DataSourceName = binding.DataSourceName,
                MasterField = binding.MasterField,
                DetailField = binding.DetailField,
                Fields = fields,
                SampleRows = sampleRows
            });
        }

        var master = bindingDtos.FirstOrDefault(x => x.IsMaster) ?? bindingDtos[0];
        return new PrintMenuDataSourceDto
        {
            MenuId = menu.Id,
            MenuName = menu.Name,
            MenuPath = menu.Path,
            DataSourceType = master.DataSourceType,
            DataSourceName = master.DataSourceName,
            Fields = master.Fields,
            SampleRows = master.SampleRows,
            Bindings = bindingDtos
        };
    }

    /// <summary>
    /// 按数据源查询打印数据行：传入 recordId 时按主键查询单条记录（无主键或记录不存在抛业务异常）；
    /// 未传 recordId 时取前 limit 条（最多 50 条）用于预览或批量打印；返回列名到值的字典列表。
    /// </summary>
    public async Task<List<Dictionary<string, object?>>> QueryRowsAsync(string type, string name, long? recordId, int limit = 50)
    {
        var normalizedType = NormalizeType(type);
        var actualName = await ResolveObjectAsync(normalizedType, name);
        DataTable table;
        if (recordId.HasValue)
        {
            var fields = await ReadColumnsAsync(normalizedType, actualName);
            var primaryKey = fields.FirstOrDefault(x => x.IsPrimaryKey)?.Name;
            if (string.IsNullOrEmpty(primaryKey))
            {
                throw new BusinessException($"数据源 {actualName} 没有主键，无法按记录 ID 打印");
            }

            table = await _db.Ado.GetDataTableAsync(
                $"SELECT * FROM {QuoteIdentifier(actualName)} WHERE {QuoteIdentifier(primaryKey)} = @id LIMIT 1",
                new SugarParameter("@id", recordId.Value));
            if (table.Rows.Count == 0)
            {
                throw new BusinessException($"未找到记录：{recordId.Value}", 404);
            }
        }
        else
        {
            var safeLimit = Math.Clamp(limit, 1, 50);
            table = await _db.Ado.GetDataTableAsync(
                $"SELECT * FROM {QuoteIdentifier(actualName)} LIMIT @limit",
                new SugarParameter("@limit", safeLimit));
        }

        return ReadRows(table);
    }

    /// <summary>
    /// 按主表记录查询表体（明细表）关联数据行：读取表体绑定中的主表字段值作为查询参数，
    /// 在表体数据源中按表体关联字段等值匹配查询最多 limit 条；主表字段值为空或未找到时返回空列表。
    /// </summary>
    /// <param name="binding">表体绑定数据源信息。</param>
    /// <param name="masterRow">主表记录字典，键为字段名。</param>
    /// <param name="limit">最多返回行数，范围 1-50。</param>
    /// <returns>关联表体数据行列表。</returns>
    public async Task<List<Dictionary<string, object?>>> QueryRelatedRowsAsync(
        PrintMenuBindingSourceDto binding,
        Dictionary<string, object?> masterRow,
        int limit = 50)
    {
        if (binding.IsMaster || string.IsNullOrWhiteSpace(binding.MasterField) || string.IsNullOrWhiteSpace(binding.DetailField))
        {
            return [];
        }

        string? masterField = null;
        foreach (var key in masterRow.Keys)
        {
            if (string.Equals(key, binding.MasterField, StringComparison.OrdinalIgnoreCase))
            {
                masterField = key;
                break;
            }
        }

        if (masterField is null || masterRow[masterField] is null || masterRow[masterField] is DBNull)
        {
            return [];
        }

        var normalizedType = NormalizeType(binding.DataSourceType);
        var actualName = await ResolveObjectAsync(normalizedType, binding.DataSourceName);
        var fields = await ReadColumnsAsync(normalizedType, actualName);
        var detailField = fields.FirstOrDefault(x =>
            string.Equals(x.Name, binding.DetailField, StringComparison.OrdinalIgnoreCase))?.Name;
        if (string.IsNullOrEmpty(detailField))
        {
            throw new BusinessException($"表体「{binding.Name}」的关联字段不存在：{binding.DetailField}");
        }

        var safeLimit = Math.Clamp(limit, 1, 50);
        var table = await _db.Ado.GetDataTableAsync(
            $"SELECT * FROM {QuoteIdentifier(actualName)} WHERE {QuoteIdentifier(detailField)} = @value LIMIT @limit",
            new SugarParameter("@value", masterRow[masterField]!),
            new SugarParameter("@limit", safeLimit));
        return ReadRows(table);
    }

    /// <summary>将数据库字段值转换为打印文本：null 输出空串，DateTime 输出 yyyy-MM-dd HH:mm:ss，布尔输出是否，其余使用不变区域性字符串。</summary>
    public static string FormatValue(object? value)
        => value switch
        {
            null => string.Empty,
            DateTime dateTime => dateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            bool boolean => boolean ? "是" : "否",
            byte[] bytes => $"[二进制 {bytes.Length} 字节]",
            _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty
        };

    /// <summary>校验并规范化数据源类型：仅接受 table 与 view，其他取值抛出业务异常。</summary>
    private static string NormalizeType(string? type)
    {
        var normalized = type?.Trim().ToLowerInvariant() ?? string.Empty;
        if (normalized is "table" or "view")
        {
            return normalized;
        }

        throw new BusinessException("数据源类型仅支持 table（数据表）或 view（数据库视图）");
    }

    /// <summary>在 sqlite_master 中校验对象存在且类型匹配，返回实际对象名；不存在时抛出业务异常。</summary>
    private async Task<string> ResolveObjectAsync(string normalizedType, string? name)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            throw new BusinessException("数据源名称不能为空");
        }

        var matches = await _db.Ado.SqlQueryAsync<string>(
            "SELECT name FROM sqlite_master WHERE type = @type AND name = @name LIMIT 1",
            new SugarParameter("@type", normalizedType), new SugarParameter("@name", trimmed));
        if (matches.Count == 0)
        {
            var label = normalizedType == "view" ? "数据库视图" : "数据表";
            throw new BusinessException($"未找到{label}：{trimmed}");
        }

        return matches[0];
    }

    /// <summary>
    /// 通过 pragma_table_info 表值函数读取指定数据表/视图的列定义并映射为字段元数据列表；
    /// 不读取 default_value 列，避免 SQLite 适配器把混合类型默认值按首行推断为 blob 导致读取失败。
    /// </summary>
    private async Task<List<PrintDataSourceFieldDto>> ReadColumnsAsync(string type, string actualName)
    {
        var table = await _db.Ado.GetDataTableAsync(
            "SELECT name, type, \"notnull\" AS not_null, pk FROM pragma_table_info(@name)",
            new SugarParameter("@name", actualName));
        var fields = new List<PrintDataSourceFieldDto>();
        foreach (DataRow row in table.Rows)
        {
            var name = Convert.ToString(row["name"], CultureInfo.InvariantCulture) ?? string.Empty;
            fields.Add(new PrintDataSourceFieldDto
            {
                Name = name,
                DataType = Convert.ToString(row["type"], CultureInfo.InvariantCulture) ?? string.Empty,
                IsPrimaryKey = Convert.ToInt32(row["pk"], CultureInfo.InvariantCulture) > 0,
                IsNullable = Convert.ToInt32(row["not_null"], CultureInfo.InvariantCulture) == 0,
                DefaultValue = null,
                Comment = SchemaCommentCatalog.GetColumnComment(actualName, name)
            });
        }

        return fields;
    }

    /// <summary>将 DataTable 转换为大小写不敏感的字段字典列表，空值统一转为 null。</summary>
    private static List<Dictionary<string, object?>> ReadRows(DataTable table)
    {
        var rows = new List<Dictionary<string, object?>>();
        foreach (DataRow row in table.Rows)
        {
            var item = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            foreach (DataColumn column in table.Columns)
            {
                var value = row[column];
                item[column.ColumnName] = value is DBNull ? null : value;
            }

            rows.Add(item);
        }

        return rows;
    }

    /// <summary>生成字段缓存键：类型+对象名组合，大小写不敏感。</summary>
    private static string BindingCacheKey(string type, string name) => $"{type}:{name}";

    /// <summary>空白文本归一为 null，其余去除首尾空白。</summary>
    private static string? TrimToNull(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>SQLite 标识符转义：把双引号替换为两个双引号并包在双引号内；调用前对象名已从 sqlite_master 校验。</summary>
    private static string QuoteIdentifier(string identifier) => "\"" + identifier.Replace("\"", "\"\"") + "\"";
}
