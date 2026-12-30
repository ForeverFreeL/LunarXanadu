// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/ApiJsonService.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.Data;
using System.Text.Json;
using System.Text.RegularExpressions;
using SqlSugar;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Application.Services;

/// <summary>轻量 APIJSON 兼容查询：支持白名单表的单对象/列表查询、过滤、排序分页、列选择。</summary>
public class ApiJsonService
{
    private static readonly Dictionary<string, string[]> Tables = new(StringComparer.OrdinalIgnoreCase)
    {
        ["sys_notice"] = ["id", "title", "type", "content", "status", "is_pinned", "publish_time", "publish_by", "create_time"],
        ["sys_user"] = ["id", "account", "name", "email", "phone", "gender", "status", "org_id", "last_login_time", "last_login_ip", "create_time"],
        ["sys_role"] = ["id", "code", "name", "sort", "status", "data_scope", "remark", "create_time"],
        ["sys_org"] = ["id", "parent_id", "name", "code", "sort", "leader", "status", "remark", "create_time"],
        ["sys_dict_type"] = ["id", "name", "code", "status", "remark", "create_time"],
        ["sys_dict_data"] = ["id", "type_code", "label", "value", "sort", "status", "is_default", "remark", "create_time"]
    };

    private static readonly Regex ConditionKeyRegex = new(@"^([a-zA-Z_][a-zA-Z0-9_]*)(>=|<=|>|<|!|\$)?$", RegexOptions.Compiled);
    private readonly ISqlSugarClient _db;
    private readonly SecuritySettings _securitySettings;

    /// <summary>
    /// 构造函数：初始化 ApiJsonService 实例及其依赖
    /// </summary>
    public ApiJsonService(ISqlSugarClient db, SecuritySettings securitySettings)
    {
        _db = db;
        _securitySettings = securitySettings;
    }

    /// <summary>
    /// 执行（ApiJsonService.ExecuteAsync）
    /// </summary>
    public async Task<object?> ExecuteAsync(JsonElement request)
    {
        if (request.ValueKind != JsonValueKind.Object) throw new BusinessException("APIJSON 请求体必须是 JSON 对象");
        if (request.TryGetProperty("[]", out var listWrapper))
        {
            if (listWrapper.ValueKind != JsonValueKind.Object) throw new BusinessException("[] 节点必须是对象");
            JsonProperty? tableProperty = null;
            foreach (var property in listWrapper.EnumerateObject())
            {
                if (Tables.ContainsKey(property.Name))
                {
                    tableProperty = property;
                    break;
                }
            }

            if (tableProperty is null) throw new BusinessException("[] 节点缺少允许查询的表名");
            var table = tableProperty.Value.Name.ToLowerInvariant();
            if (tableProperty.Value.Value.ValueKind != JsonValueKind.Object) throw new BusinessException("表查询条件必须是 JSON 对象");
            var count = GetInt(listWrapper, "count", 10);
            var page = GetInt(listWrapper, "page", 0);
            count = Math.Clamp(count, 1, 100);
            page = Math.Max(0, page);
            var (whereSql, parameters, orderSql, columnSql) = BuildQuery(table, tableProperty.Value.Value, count, page * count);
            var rows = QueryRows($"SELECT {columnSql} FROM {table} WHERE {whereSql} ORDER BY {orderSql} LIMIT @limit OFFSET @offset", parameters, count, page * count);
            var totalRows = _db.Ado.SqlQueryAsync<int>($"SELECT COUNT(1) AS Total FROM {table} WHERE {whereSql}", parameters.ToArray()).GetAwaiter().GetResult();
            return new Dictionary<string, object?>
            {
                ["[]"] = rows,
                ["total"] = totalRows.Count > 0 ? totalRows[0] : rows.Count
            };
        }

        JsonProperty? singleProperty = null;
        foreach (var property in request.EnumerateObject())
        {
            if (Tables.ContainsKey(property.Name))
            {
                singleProperty = property;
                break;
            }
        }

        if (singleProperty is null) throw new BusinessException("未找到允许查询的表名（仅支持 sys_notice、sys_user、sys_role、sys_org、sys_dict_type、sys_dict_data）");
        if (singleProperty.Value.Value.ValueKind != JsonValueKind.Object) throw new BusinessException("表查询条件必须是 JSON 对象");
        var singleTable = singleProperty.Value.Name.ToLowerInvariant();
        var (singleWhere, singleParams, singleOrder, singleColumns) = BuildQuery(singleTable, singleProperty.Value.Value, 1, 0);
        var singleRows = QueryRows($"SELECT {singleColumns} FROM {singleTable} WHERE {singleWhere} ORDER BY {singleOrder} LIMIT 1", singleParams, 1, 0);
        return new Dictionary<string, object?> { [singleTable] = singleRows.FirstOrDefault() };
    }

    private (string Where, List<SugarParameter> Parameters, string Order, string Columns) BuildQuery(string table, JsonElement options, int limit, int offset)
    {
        var allowedColumns = Tables[table];
        var columnOption = options.TryGetProperty("@column", out var colEl) && colEl.ValueKind == JsonValueKind.String ? colEl.GetString() : null;
        var selectedColumns = string.IsNullOrWhiteSpace(columnOption)
            ? allowedColumns
            : columnOption.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(x => x.ToLowerInvariant()).ToArray();
        if (selectedColumns.Any(c => !allowedColumns.Contains(c, StringComparer.OrdinalIgnoreCase)))
            throw new BusinessException($"查询列不在允许范围：{table}");

        var orderOption = options.TryGetProperty("@order", out var orderEl) && orderEl.ValueKind == JsonValueKind.String ? orderEl.GetString() : null;
        var orderColumn = "id";
        var orderDir = "DESC";
        if (!string.IsNullOrWhiteSpace(orderOption))
        {
            var trimmed = orderOption.Trim();
            var desc = trimmed.EndsWith('-');
            var column = trimmed.TrimEnd('-', '+').ToLowerInvariant();
            if (!allowedColumns.Contains(column, StringComparer.OrdinalIgnoreCase)) throw new BusinessException($"排序字段不在允许范围：{column}");
            orderColumn = column;
            orderDir = desc || !trimmed.EndsWith('+') ? "DESC" : "ASC";
        }

        var where = "tenant_id = @tenantId AND is_deleted = 0";
        var parameters = new List<SugarParameter> { new("@tenantId", TenantContext.CurrentTenantId) };
        var index = 0;
        foreach (var property in options.EnumerateObject())
        {
            if (property.Name.StartsWith('@')) continue;
            var match = ConditionKeyRegex.Match(property.Name);
            if (!match.Success) throw new BusinessException($"不支持的条件键：{property.Name}");
            var column = match.Groups[1].Value.ToLowerInvariant();
            if (!allowedColumns.Contains(column, StringComparer.OrdinalIgnoreCase)) throw new BusinessException($"查询字段不在允许范围：{column}");
            var op = match.Groups[2].Value;
            var parameterName = $"@p{index++}";
            if (property.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array or JsonValueKind.Undefined)
                throw new BusinessException($"条件值仅支持字符串/数字/布尔：{property.Name}");
            var value = property.Value.ValueKind switch
            {
                JsonValueKind.String => property.Value.GetString(),
                JsonValueKind.Number => property.Value.TryGetInt64(out var longValue) ? (object)longValue : property.Value.GetDecimal(),
                JsonValueKind.True => 1,
                JsonValueKind.False => 0,
                JsonValueKind.Null => null,
                _ => property.Value.GetRawText()
            };
            switch (op)
            {
                case ">":
                    where += $" AND {column} > {parameterName}";
                    parameters.Add(new SugarParameter(parameterName, value));
                    break;
                case ">=":
                    where += $" AND {column} >= {parameterName}";
                    parameters.Add(new SugarParameter(parameterName, value));
                    break;
                case "<":
                    where += $" AND {column} < {parameterName}";
                    parameters.Add(new SugarParameter(parameterName, value));
                    break;
                case "<=":
                    where += $" AND {column} <= {parameterName}";
                    parameters.Add(new SugarParameter(parameterName, value));
                    break;
                case "!":
                    where += $" AND {column} != {parameterName}";
                    parameters.Add(new SugarParameter(parameterName, value));
                    break;
                case "$":
                    where += $" AND {column} LIKE {parameterName}";
                    parameters.Add(new SugarParameter(parameterName, $"%{value}%"));
                    break;
                default:
                    if (value is null)
                    {
                        where += $" AND {column} IS NULL";
                    }
                    else
                    {
                        where += $" AND {column} = {parameterName}";
                        parameters.Add(new SugarParameter(parameterName, value));
                    }
                    break;
            }
        }

        return (where, parameters, $"{orderColumn} {orderDir}", string.Join(", ", selectedColumns.Select(c => allowedColumns.First(x => string.Equals(x, c, StringComparison.OrdinalIgnoreCase)))));
    }

    /// <summary>
    /// 查询表格数据（ApiJsonService.QueryRows）
    /// </summary>
    private List<Dictionary<string, object?>> QueryRows(string sql, List<SugarParameter> parameters, int limit, int offset)
    {
        var queryParameters = new List<SugarParameter>(parameters)
        {
            new("@limit", limit),
            new("@offset", offset)
        };
        var table = _db.Ado.GetDataTable(sql, queryParameters.ToArray());
        var rows = new List<Dictionary<string, object?>>();
        foreach (DataRow row in table.Rows)
        {
            var item = new Dictionary<string, object?>();
            foreach (DataColumn column in table.Columns)
            {
                var value = row[column] == DBNull.Value ? null : row[column];
                if (_securitySettings.Masking.Enabled && value is string text)
                {
                    if (string.Equals(column.ColumnName, "phone", StringComparison.OrdinalIgnoreCase)) value = PiiMasker.MaskPhone(text);
                    else if (string.Equals(column.ColumnName, "email", StringComparison.OrdinalIgnoreCase)) value = PiiMasker.MaskEmail(text);
                }

                item[column.ColumnName] = value;
            }

            rows.Add(item);
        }

        return rows;
    }

    /// <summary>
    /// 获取 Int（ApiJsonService.GetInt）
    /// </summary>
    private static int GetInt(JsonElement element, string name, int fallback)
        => element.TryGetProperty(name, out var value) && value.TryGetInt32(out var number) ? number : fallback;
}
