// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Modules/Tools/ApiJsonService.cs（轻量 APIJSON 兼容查询应用服务）
// 主要职责：解析 APIJSON 风格 JSON 请求，基于白名单表与字段校验构建参数化 SELECT 查询，
// 支持单对象查询、列表分页、条件过滤、列裁剪、排序、租户隔离、软删除过滤及手机号/邮箱脱敏。
// ------------------------------------------------------------
using System.Data;
using System.Text.Json;
using System.Text.RegularExpressions;
using SqlSugar;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Application.Services.Modules.Tools;

/// <summary>
/// 轻量 APIJSON 兼容查询服务：对外提供白名单表的单对象与列表查询能力。
/// 请求中的表名、查询列、排序字段和条件字段都必须命中 <see cref="Tables"/> 白名单；
/// 所有条件值通过 <see cref="SugarParameter"/> 参数化传入，禁止把外部值直接拼入 SQL。
/// 查询固定附加当前租户与未删除条件，并在安全配置开启时对 phone、email 结果做脱敏。
/// </summary>
public class ApiJsonService
{
    /// <summary>
    /// 可查询表白名单及其允许列清单：键为小写表名（匹配时忽略大小写），值为该表允许查询、
    /// 过滤、排序和投影的列集合。当前仅开放公告、用户、角色、机构、字典类型、字典数据六张管理表，
    /// 未列入的表名与列名一律在构建 SQL 前拒绝，以缩小通用查询接口的攻击面。
    /// </summary>
    private static readonly Dictionary<string, string[]> Tables = new(StringComparer.OrdinalIgnoreCase)
    {
        ["sys_notice"] = ["id", "title", "type", "content", "status", "is_pinned", "publish_time", "publish_by", "create_time"],
        ["sys_user"] = ["id", "account", "name", "email", "phone", "gender", "status", "org_id", "last_login_time", "last_login_ip", "create_time"],
        ["sys_role"] = ["id", "code", "name", "sort", "status", "data_scope", "remark", "create_time"],
        ["sys_org"] = ["id", "parent_id", "name", "code", "sort", "leader", "status", "remark", "create_time"],
        ["sys_dict_type"] = ["id", "name", "code", "status", "remark", "create_time"],
        ["sys_dict_data"] = ["id", "type_code", "label", "value", "sort", "status", "is_default", "remark", "create_time"]
    };

    /// <summary>
    /// 白名单表的中文显示名称：供前端可视化查询构造器展示，避免普通用户直接面对数据库表名。
    /// </summary>
    private static readonly Dictionary<string, string> TableLabels = new(StringComparer.OrdinalIgnoreCase)
    {
        ["sys_notice"] = "系统公告",
        ["sys_user"] = "用户",
        ["sys_role"] = "角色",
        ["sys_org"] = "机构",
        ["sys_dict_type"] = "字典类型",
        ["sys_dict_data"] = "字典数据"
    };

    /// <summary>
    /// 白名单表列的中文显示名称：键为表名、值为「列名 → 中文名称」映射，未登记的中文名回退为列名本身，
    /// 供前端可视化查询构造器渲染列选择、排序字段与条件字段下拉。
    /// </summary>
    private static readonly Dictionary<string, Dictionary<string, string>> ColumnLabels = new(StringComparer.OrdinalIgnoreCase)
    {
        ["sys_notice"] = new()
        {
            ["id"] = "公告编号", ["title"] = "公告标题", ["type"] = "公告类型", ["content"] = "公告内容",
            ["status"] = "状态", ["is_pinned"] = "是否置顶", ["publish_time"] = "发布时间",
            ["publish_by"] = "发布人", ["create_time"] = "创建时间"
        },
        ["sys_user"] = new()
        {
            ["id"] = "用户编号", ["account"] = "账号", ["name"] = "姓名", ["email"] = "邮箱",
            ["phone"] = "手机号", ["gender"] = "性别", ["status"] = "状态", ["org_id"] = "所属机构编号",
            ["last_login_time"] = "最后登录时间", ["last_login_ip"] = "最后登录IP", ["create_time"] = "创建时间"
        },
        ["sys_role"] = new()
        {
            ["id"] = "角色编号", ["code"] = "角色编码", ["name"] = "角色名称", ["sort"] = "排序",
            ["status"] = "状态", ["data_scope"] = "数据范围", ["remark"] = "备注", ["create_time"] = "创建时间"
        },
        ["sys_org"] = new()
        {
            ["id"] = "机构编号", ["parent_id"] = "上级机构编号", ["name"] = "机构名称", ["code"] = "机构编码",
            ["sort"] = "排序", ["leader"] = "负责人", ["status"] = "状态", ["remark"] = "备注", ["create_time"] = "创建时间"
        },
        ["sys_dict_type"] = new()
        {
            ["id"] = "类型编号", ["name"] = "类型名称", ["code"] = "类型编码", ["status"] = "状态",
            ["remark"] = "备注", ["create_time"] = "创建时间"
        },
        ["sys_dict_data"] = new()
        {
            ["id"] = "数据编号", ["type_code"] = "字典类型编码", ["label"] = "显示标签", ["value"] = "数据值",
            ["sort"] = "排序", ["status"] = "状态", ["is_default"] = "是否默认", ["remark"] = "备注", ["create_time"] = "创建时间"
        }
    };

    /// <summary>
    /// 条件键解析正则：将请求属性名拆为「合法标识符列名 + 可选操作符后缀」，
    /// 操作符仅支持 &gt;=、&lt;=、&gt;、&lt;、!（不等于）和 $（LIKE 包含）；不匹配的键直接拒绝，
    /// 防止把任意 SQL 片段作为条件键传入。
    /// </summary>
    private static readonly Regex ConditionKeyRegex = new(@"^([a-zA-Z_][a-zA-Z0-9_]*)(>=|<=|>|<|!|\$)?$", RegexOptions.Compiled);
    /// <summary>
    /// SqlSugar 数据库客户端：执行参数化的分页查询与 COUNT 统计，并读取原始 DataTable。
    /// </summary>
    private readonly ISqlSugarClient _db;
    /// <summary>
    /// 安全配置：其中 Masking.Enabled 控制查询结果中的手机号和邮箱是否执行脱敏。
    /// </summary>
    private readonly SecuritySettings _securitySettings;

    /// <summary>
    /// 构造函数：注入数据库客户端与安全配置，前者执行白名单参数化查询，后者决定结果脱敏策略。
    /// </summary>
    public ApiJsonService(ISqlSugarClient db, SecuritySettings securitySettings)
    {
        _db = db;
        _securitySettings = securitySettings;
    }

    /// <summary>
    /// 执行 APIJSON 查询请求：请求体必须是 JSON 对象。
    /// 若包含 [] 节点则按列表查询处理，从包装对象中识别第一个白名单表，读取 count/page 并将每页条数限制在 1-100，
    /// 执行分页 SELECT 与同条件 COUNT，返回 { "[]": 行列表, "total": 总数 }；
    /// 否则按单对象查询处理，从顶层识别第一个白名单表，执行 LIMIT 1 查询并返回 { 表名: 首行或 null }。
    /// 表名、条件结构或白名单校验失败时抛出业务异常。
    /// </summary>
    public async Task<object?> ExecuteAsync(JsonElement request)
    {
        if (request.ValueKind != JsonValueKind.Object) throw new BusinessException("APIJSON 请求体必须是 JSON 对象");
        if (request.TryGetProperty("[]", out var listWrapper))
        {
            if (listWrapper.ValueKind != JsonValueKind.Object) throw new BusinessException("[] 节点必须是对象");
            // 受限查询仅支持单表白名单查询：明确拒绝包含多个白名单表的请求，避免静默忽略多余查询节点。
            var matchedTables = listWrapper.EnumerateObject().Where(property => Tables.ContainsKey(property.Name)).ToList();
            if (matchedTables.Count == 0) throw new BusinessException("[] 节点缺少允许查询的表名");
            if (matchedTables.Count > 1) throw new BusinessException("APIJSON 受限查询仅支持单表查询，请每次只传一个白名单业务表对象");
            var tableProperty = matchedTables[0];
            var table = tableProperty.Name.ToLowerInvariant();
            if (tableProperty.Value.ValueKind != JsonValueKind.Object) throw new BusinessException("表查询条件必须是 JSON 对象");
            var count = GetInt(listWrapper, "count", 10);
            var page = GetInt(listWrapper, "page", 0);
            // 强制分页上限与页码下界，避免一次拉取全表或负偏移查询。
            count = Math.Clamp(count, 1, 100);
            page = Math.Max(0, page);
            var (whereSql, parameters, orderSql, columnSql) = BuildQuery(table, tableProperty.Value, count, page * count);
            var rows = QueryRows($"SELECT {columnSql} FROM {table} WHERE {whereSql} ORDER BY {orderSql} LIMIT @limit OFFSET @offset", parameters, count, page * count);
            var totalRows = _db.Ado.SqlQueryAsync<int>($"SELECT COUNT(1) AS Total FROM {table} WHERE {whereSql}", parameters.ToArray()).GetAwaiter().GetResult();
            return new Dictionary<string, object?>
            {
                ["[]"] = rows,
                ["total"] = totalRows.Count > 0 ? totalRows[0] : rows.Count
            };
        }

        var matchedSingleTables = request.EnumerateObject().Where(property => Tables.ContainsKey(property.Name)).ToList();
        if (matchedSingleTables.Count > 1) throw new BusinessException("APIJSON 受限查询仅支持单表查询，请每次只传一个白名单业务表对象");
        if (matchedSingleTables.Count == 0) throw new BusinessException("未找到允许查询的表名（仅支持 sys_notice、sys_user、sys_role、sys_org、sys_dict_type、sys_dict_data）");
        var singleProperty = matchedSingleTables[0];
        if (singleProperty.Value.ValueKind != JsonValueKind.Object) throw new BusinessException("表查询条件必须是 JSON 对象");
        var singleTable = singleProperty.Name.ToLowerInvariant();
        var (singleWhere, singleParams, singleOrder, singleColumns) = BuildQuery(singleTable, singleProperty.Value, 1, 0);
        var singleRows = QueryRows($"SELECT {singleColumns} FROM {singleTable} WHERE {singleWhere} ORDER BY {singleOrder} LIMIT 1", singleParams, 1, 0);
        return new Dictionary<string, object?> { [singleTable] = singleRows.FirstOrDefault() };
    }

    /// <summary>
    /// 返回当前 APIJSON 查询允许使用的白名单元数据：按 <see cref="Tables"/> 注册顺序输出每张表及其允许列，
    /// 每项包含表名（name）、中文名称（label）和列清单（columns，含列名 name 与中文名称 label）。
    /// 该信息仅包含白名单内表与列，供前端可视化查询构造器生成下拉选项，不涉及任何业务数据。
    /// </summary>
    public object GetSchema()
    {
        var tables = new List<Dictionary<string, object?>>();
        foreach (var (table, columns) in Tables)
        {
            var labels = ColumnLabels.TryGetValue(table, out var map) ? map : new Dictionary<string, string>();
            tables.Add(new Dictionary<string, object?>
            {
                ["name"] = table,
                ["label"] = TableLabels.TryGetValue(table, out var tableLabel) ? tableLabel : table,
                ["columns"] = columns.Select(column => new Dictionary<string, object?>
                {
                    ["name"] = column,
                    ["label"] = labels.TryGetValue(column, out var columnLabel) ? columnLabel : column
                }).ToList()
            });
        }

        return new Dictionary<string, object?> { ["tables"] = tables };
    }

    /// <summary>
    /// 根据表名与表查询选项构建安全 SQL 片段：
    /// 解析 @column（缺省取全部白名单列，否则逐列校验）和 @order（默认 id DESC，允许列名后跟 - 表示降序、+ 表示升序，其余默认降序）；
    /// 固定拼接租户条件 tenant_id = @tenantId 与 is_deleted = 0，跳过 @ 开头的控制指令，
    /// 将普通属性按条件键正则解析为列名与操作符，并校验列名必须属于该表白名单；
    /// 比较值仅允许标量或 null，统一转换为 SugarParameter 参数化传入（$ 生成 LIKE %值%，null 生成 IS NULL）。
    /// 返回 WHERE 子句、参数列表、ORDER BY 子句和规范化列清单。
    /// </summary>
    private (string Where, List<SugarParameter> Parameters, string Order, string Columns) BuildQuery(string table, JsonElement options, int limit, int offset)
    {
        var allowedColumns = Tables[table];
        var columnOption = options.TryGetProperty("@column", out var colEl) && colEl.ValueKind == JsonValueKind.String ? colEl.GetString() : null;
        var selectedColumns = string.IsNullOrWhiteSpace(columnOption)
            ? allowedColumns
            : columnOption.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(x => x.ToLowerInvariant()).ToArray();
        // 列投影同样执行白名单校验，防止通过 @column 读取密码哈希等未开放字段。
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

        // 强制租户隔离和软删除过滤，避免通用查询接口越权读取其他租户或已删除数据。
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
            // 条件值只接收标量，复杂对象/数组/未定义值直接拒绝，避免类型歧义和注入载体。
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
                        // null 无法使用 = 比较，转为 IS NULL，且无需追加参数。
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

        // 列名只从白名单原值中取回，确保最终 SELECT 列表大小写与数据库列一致。
        return (where, parameters, $"{orderColumn} {orderDir}", string.Join(", ", selectedColumns.Select(c => allowedColumns.First(x => string.Equals(x, c, StringComparison.OrdinalIgnoreCase)))));
    }

    /// <summary>
    /// 执行已完成安全构建的查询 SQL，并把分页参数追加到参数列表后读取 DataTable：
    /// 将 DBNull 转为 null 组装为按列名索引的字典行；当安全配置开启脱敏时，
    /// 对 phone 列调用手机号脱敏、对 email 列调用邮箱脱敏，其他列原样返回。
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
                // 脱敏在结果集出库后按列名执行，确保原始手机号/邮箱不直接返回给前端。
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
    /// 从 JSON 对象中读取指定名称的 int 属性，数值可解析为 int 时返回该值，缺失或类型不符时返回默认值。
    /// 用于解析分页包装节点的 count 与 page 参数。
    /// </summary>
    private static int GetInt(JsonElement element, string name, int fallback)
        => element.TryGetProperty(name, out var value) && value.TryGetInt32(out var number) ? number : fallback;
}
