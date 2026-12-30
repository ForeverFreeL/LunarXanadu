// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Modules/Print/PrintDataSourceService.cs
// 主要职责：解析与查询菜单绑定的数据表/数据库视图元数据：列出可选数据表与视图、读取字段结构、
//           读取菜单绑定数据源与前几条示例数据，以及按主键安全查询打印数据；
//           所有对象名均先校验存在于 sqlite_master 并做标识符转义，防止任意 SQL 注入。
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
/// 打印数据源应用服务：连接菜单数据绑定（数据表或数据库视图）与打印模板设计器/渲染服务，
/// 提供安全的元数据读取与行数据查询能力，不修改任何业务数据。
/// </summary>
public class PrintDataSourceService
{
    /// <summary>SqlSugar 数据库客户端，用于查询 sqlite_master、PRAGMA table_info、菜单元数据与数据源行。</summary>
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
    /// 读取指定数据表或视图的字段元数据：先校验对象存在且类型匹配，再通过 PRAGMA table_info 读取列名、类型、
    /// 是否主键、是否可空、默认值并附加实体注释目录中的中文说明。
    /// </summary>
    public async Task<List<PrintDataSourceFieldDto>> GetFieldsAsync(string type, string name)
    {
        var normalizedType = NormalizeType(type);
        var actualName = await ResolveObjectAsync(normalizedType, name);
        return await ReadColumnsAsync(normalizedType, actualName);
    }

    /// <summary>
    /// 校验菜单数据绑定配置：两者均为空表示解除绑定直接通过；只填一项、类型非法或数据库对象不存在时抛出业务异常。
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
    /// 返回已配置数据源绑定的页面菜单列表（启用与停用均返回，仅过滤未删除），按排序值与主键升序，
    /// 供打印模板编辑时选择绑定菜单；未绑定数据源的菜单不会返回。
    /// </summary>
    public async Task<List<PrintableMenuDto>> GetPrintableMenusAsync()
    {
        var menus = await _db.Queryable<SysMenu>()
            .Where(x => !x.IsDeleted && x.Type == 2 && x.DataSourceName != null && x.DataSourceName != "")
            .OrderBy(x => x.Sort, OrderByType.Asc)
            .OrderBy(x => x.Id, OrderByType.Asc)
            .ToListAsync();
        return menus.Select(x => new PrintableMenuDto
        {
            Id = x.Id,
            Name = x.Name,
            Path = x.Path,
            DataSourceType = x.DataSourceType ?? string.Empty,
            DataSourceName = x.DataSourceName ?? string.Empty
        }).ToList();
    }

    /// <summary>
    /// 查询指定菜单的数据绑定信息：菜单不存在返回 404，未配置完整数据源抛出业务异常；
    /// 返回数据源类型/名称、字段元数据以及最多 3 条示例数据供设计器预览。
    /// </summary>
    public async Task<PrintMenuDataSourceDto> GetMenuDataSourceAsync(long menuId)
    {
        var menu = await _db.Queryable<SysMenu>()
            .Where(x => x.Id == menuId && !x.IsDeleted)
            .FirstAsync()
            ?? throw new BusinessException("菜单不存在或已删除", 404);
        var type = NormalizeType(menu.DataSourceType ?? string.Empty);
        var sourceName = menu.DataSourceName?.Trim() ?? string.Empty;
        if (sourceName.Length == 0)
        {
            throw new BusinessException("该菜单尚未绑定数据表或数据库视图");
        }

        var fields = await ReadColumnsAsync(type, sourceName);
        var sampleRows = await QueryRowsAsync(type, sourceName, null, 3);
        return new PrintMenuDataSourceDto
        {
            MenuId = menu.Id,
            MenuName = menu.Name,
            MenuPath = menu.Path,
            DataSourceType = type,
            DataSourceName = sourceName,
            Fields = fields,
            SampleRows = sampleRows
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

    /// <summary>将数据行中的值转换为打印文本：null 输出空串，DateTime 输出 yyyy-MM-dd HH:mm:ss，其余使用不变区域性字符串。</summary>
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

    /// <summary>SQLite 标识符转义：把双引号替换为两个双引号并包在双引号内；调用前对象名已从 sqlite_master 校验。</summary>
    private static string QuoteIdentifier(string identifier) => "\"" + identifier.Replace("\"", "\"\"") + "\"";
}
