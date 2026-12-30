// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/FormService.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.Text.Json;
using System.Text.RegularExpressions;
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

/// <summary>
/// FormService：应用服务/处理器（src/backend/LunarXanadu.Application/Services/FormService.cs）
/// </summary>
public class FormService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly HashSet<string> AllowedTypes = ["text", "textarea", "number", "select", "date", "switch"];
    private static readonly Regex KeyRegex = new("^[a-zA-Z][a-zA-Z0-9_]{1,31}$", RegexOptions.Compiled);

    private readonly ISqlSugarClient _db;

    /// <summary>
    /// 构造函数：初始化 FormService 实例及其依赖
    /// </summary>
    public FormService(ISqlSugarClient db) => _db = db;

    /// <summary>
    /// 获取表单分页（FormService.GetFormsPageAsync）
    /// </summary>
    public async Task<PageResult<FormDefDto>> GetFormsPageAsync(FormDefQuery query)
    {
        var keyword = query.Keyword?.Trim();
        RefAsync<int> total = 0;
        var list = await _db.Queryable<SysFormDef>()
            .Where(x => !x.IsDeleted)
            .WhereIF(query.Status.HasValue, x => x.Status == query.Status!.Value)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x =>
                x.Name.Contains(keyword!) || x.Code.Contains(keyword!) ||
                (x.Description != null && x.Description.Contains(keyword!)))
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);
        return new PageResult<FormDefDto>
        {
            Items = list.Select(ToFormDto).ToList(),
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

    /// <summary>
    /// 获取已启用表单（FormService.GetEnabledFormsAsync）
    /// </summary>
    public async Task<List<FormDefDto>> GetEnabledFormsAsync()
    {
        var list = await _db.Queryable<SysFormDef>()
            .Where(x => !x.IsDeleted && x.Status == 1)
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToListAsync();
        return list.Select(ToFormDto).ToList();
    }

    /// <summary>
    /// 获取表单数据（FormService.GetFormAsync）
    /// </summary>
    public async Task<FormDefDto> GetFormAsync(long id) => ToFormDto(await FindFormAsync(id));

    /// <summary>
    /// 创建表单数据（FormService.CreateFormAsync）
    /// </summary>
    public async Task<long> CreateFormAsync(SaveFormDefRequest request, string account)
    {
        var code = request.Code.Trim();
        if (await _db.Queryable<SysFormDef>().AnyAsync(x => x.Code == code && !x.IsDeleted))
            throw new BusinessException("表单编码已存在");
        var schema = ValidateAndNormalizeSchema(request.SchemaJson);
        var entity = new SysFormDef
        {
            Name = request.Name.Trim(),
            Code = code,
            Description = request.Description?.Trim(),
            SchemaJson = JsonSerializer.Serialize(schema, JsonOptions),
            Status = request.Status,
            CreateBy = account,
            CreateTime = DateTime.Now
        };
        return await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
    }

    /// <summary>
    /// 更新表单数据（FormService.UpdateFormAsync）
    /// </summary>
    public async Task UpdateFormAsync(long id, SaveFormDefRequest request, string account)
    {
        var entity = await FindFormAsync(id);
        var code = request.Code.Trim();
        if (await _db.Queryable<SysFormDef>().AnyAsync(x => x.Code == code && x.Id != id && !x.IsDeleted))
            throw new BusinessException("表单编码已存在");
        var schema = ValidateAndNormalizeSchema(request.SchemaJson);
        entity.Name = request.Name.Trim();
        entity.Code = code;
        entity.Description = request.Description?.Trim();
        entity.SchemaJson = JsonSerializer.Serialize(schema, JsonOptions);
        entity.Status = request.Status;
        entity.UpdateBy = account;
        entity.UpdateTime = DateTime.Now;
        await _db.Updateable(entity).ExecuteCommandAsync();
    }

    /// <summary>
    /// 删除表单数据（FormService.DeleteFormAsync）
    /// </summary>
    public async Task DeleteFormAsync(long id, string account)
    {
        _ = await FindFormAsync(id);
        if (await _db.Queryable<SysFormData>().AnyAsync(x => x.FormId == id && !x.IsDeleted))
            throw new BusinessException("该表单已有提交数据，不能删除，可改为停用");
        await _db.Updateable<SysFormDef>()
            .SetColumns(x => new SysFormDef { IsDeleted = true, UpdateBy = account, UpdateTime = DateTime.Now })
            .Where(x => x.Id == id && !x.IsDeleted)
            .ExecuteCommandAsync();
    }

    /// <summary>
    /// 处理 SubmitAsync 相关业务逻辑（FormService.SubmitAsync）
    /// </summary>
    public async Task<FormDataDto> SubmitAsync(long formId, JsonElement data, string account, string userName)
    {
        var form = await FindFormAsync(formId);
        if (form.Status != 1) throw new BusinessException("表单已停用，无法提交");
        var fields = ValidateAndNormalizeSchema(form.SchemaJson);
        var dataJson = SerializeValidatedData(fields, data);
        var now = DateTime.Now;
        var entity = new SysFormData
        {
            FormId = form.Id,
            FormCode = form.Code,
            DataJson = dataJson,
            SubmitBy = string.IsNullOrWhiteSpace(userName) ? account : userName,
            SubmitTime = now,
            CreateBy = account,
            CreateTime = now
        };
        entity.Id = await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
        return ToDataDto(entity, form.Name);
    }

    /// <summary>
    /// 更新数据（FormService.UpdateDataAsync）
    /// </summary>
    public async Task<FormDataDto> UpdateDataAsync(long id, JsonElement data, string account)
    {
        var entity = await _db.Queryable<SysFormData>()
            .Where(x => x.Id == id && !x.IsDeleted)
            .FirstAsync() ?? throw new BusinessException("表单数据不存在", 404);
        var form = await FindFormAsync(entity.FormId);
        if (form.Status != 1) throw new BusinessException("表单已停用，无法修改数据");
        var fields = ValidateAndNormalizeSchema(form.SchemaJson);
        entity.DataJson = SerializeValidatedData(fields, data);
        entity.UpdateBy = account;
        entity.UpdateTime = DateTime.Now;
        await _db.Updateable(entity).ExecuteCommandAsync();
        return ToDataDto(entity, form.Name);
    }

    /// <summary>
    /// 删除数据（FormService.DeleteDataAsync）
    /// </summary>
    public async Task DeleteDataAsync(long id, string account)
    {
        var entity = await _db.Queryable<SysFormData>()
            .Where(x => x.Id == id && !x.IsDeleted)
            .FirstAsync() ?? throw new BusinessException("表单数据不存在", 404);
        await _db.Updateable<SysFormData>()
            .SetColumns(x => new SysFormData { IsDeleted = true, UpdateBy = account, UpdateTime = DateTime.Now })
            .Where(x => x.Id == id && !x.IsDeleted)
            .ExecuteCommandAsync();
    }

    public async Task<(string FileName, byte[] Content)> ExportDataCsvAsync(FormDataQuery query)
    {
        if (!query.FormId.HasValue) throw new BusinessException("导出表单数据必须指定 formId");
        var form = await FindFormAsync(query.FormId.Value);
        var fields = ValidateAndNormalizeSchema(form.SchemaJson);
        var keyword = query.Keyword?.Trim();
        var list = await _db.Queryable<SysFormData>()
            .Where(x => !x.IsDeleted && x.FormId == form.Id)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x =>
                x.FormCode.Contains(keyword!) || x.SubmitBy.Contains(keyword!) || x.DataJson.Contains(keyword!))
            .OrderBy(x => x.Id, OrderByType.Desc)
            .Take(5000)
            .ToListAsync();
        var sb = new System.Text.StringBuilder();
        sb.AppendLine(string.Join(",", new[] { "提交人", "提交时间" }.Concat(fields.Select(f => CsvEscape(f.Label)))));
        foreach (var row in list)
        {
            var values = new List<string> { CsvEscape(row.SubmitBy), row.SubmitTime.ToString("yyyy-MM-dd HH:mm:ss") };
            Dictionary<string, JsonElement>? map = null;
            try
            {
                map = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(row.DataJson, JsonOptions);
            }
            catch (JsonException)
            {
                // 历史异常数据按空值导出。
            }

            foreach (var field in fields)
            {
                var text = string.Empty;
                if (map is not null && map.TryGetValue(field.Key, out var element) && element.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined))
                {
                    text = field.Type == "switch"
                        ? (element.ValueKind == JsonValueKind.True ? "是" : "否")
                        : element.ValueKind == JsonValueKind.String ? element.GetString() ?? string.Empty : element.GetRawText();
                }

                values.Add(CsvEscape(text));
            }

            sb.AppendLine(string.Join(",", values));
        }

        var content = System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        return ($"{form.Code}_data_{DateTime.Now:yyyyMMddHHmmss}.csv", content);
    }

    /// <summary>
    /// Serialize Validated 数据（FormService.SerializeValidatedData）
    /// </summary>
    private static string SerializeValidatedData(List<FormFieldDto> fields, JsonElement data)
    {
        if (data.ValueKind != JsonValueKind.Object) throw new BusinessException("提交数据必须是 JSON 对象");
        var normalized = new Dictionary<string, object?>();
        foreach (var field in fields)
        {
            var hasValue = data.TryGetProperty(field.Key, out var value) && value.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null);
            var isEmpty = !hasValue || value.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(value.GetString())
                || value.ValueKind == JsonValueKind.Array && value.GetArrayLength() == 0;
            if (field.Required && isEmpty) throw new BusinessException($"字段「{field.Label}」不能为空");
            if (isEmpty)
            {
                normalized[field.Key] = null;
                continue;
            }

            switch (field.Type)
            {
                case "number":
                    if (value.ValueKind != JsonValueKind.Number) throw new BusinessException($"字段「{field.Label}」必须是数字");
                    normalized[field.Key] = value.GetDecimal();
                    break;
                case "switch":
                    if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) throw new BusinessException($"字段「{field.Label}」必须是布尔值");
                    normalized[field.Key] = value.GetBoolean();
                    break;
                case "select":
                    if (value.ValueKind != JsonValueKind.String || !(field.Options ?? []).Contains(value.GetString() ?? string.Empty))
                        throw new BusinessException($"字段「{field.Label}」取值不在选项范围内");
                    normalized[field.Key] = value.GetString();
                    break;
                case "date":
                    if (value.ValueKind != JsonValueKind.String || !DateTime.TryParse(value.GetString(), out var dt))
                        throw new BusinessException($"字段「{field.Label}」日期格式不正确");
                    normalized[field.Key] = dt.ToString("yyyy-MM-dd");
                    break;
                default:
                    if (value.ValueKind != JsonValueKind.String) throw new BusinessException($"字段「{field.Label}」必须是文本");
                    var text = value.GetString() ?? string.Empty;
                    if (text.Length > 2000) throw new BusinessException($"字段「{field.Label}」长度不能超过 2000");
                    normalized[field.Key] = text;
                    break;
            }
        }

        return JsonSerializer.Serialize(normalized, JsonOptions);
    }

    /// <summary>
    /// csv 转义（FormService.CsvEscape）
    /// </summary>
    private static string CsvEscape(string? value)
    {
        var text = value ?? string.Empty;
        if (text.Length > 0 && (text[0] is '=' or '+' or '-' or '@' or '\t' or '\r')) text = "'" + text;
        return text.Contains('"') || text.Contains(',') || text.Contains('\n') || text.Contains('\r')
            ? $"\"{text.Replace("\"", "\"\"")}\""
            : text;
    }

    /// <summary>
    /// 转数据 DTO（FormService.ToDataDto）
    /// </summary>
    private static FormDataDto ToDataDto(SysFormData entity, string? formName) => new()
    {
        Id = entity.Id,
        FormId = entity.FormId,
        FormCode = entity.FormCode,
        FormName = formName,
        DataJson = entity.DataJson,
        SubmitBy = entity.SubmitBy,
        SubmitTime = entity.SubmitTime,
        CreateTime = entity.CreateTime
    };

    /// <summary>
    /// 获取数据分页（FormService.GetDataPageAsync）
    /// </summary>
    public async Task<PageResult<FormDataDto>> GetDataPageAsync(FormDataQuery query)
    {
        var keyword = query.Keyword?.Trim();
        RefAsync<int> total = 0;
        var list = await _db.Queryable<SysFormData>()
            .Where(x => !x.IsDeleted)
            .WhereIF(query.FormId.HasValue, x => x.FormId == query.FormId!.Value)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x =>
                x.FormCode.Contains(keyword!) || x.SubmitBy.Contains(keyword!) || x.DataJson.Contains(keyword!))
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);
        var formIds = list.Select(x => x.FormId).Distinct().ToList();
        var forms = formIds.Count == 0
            ? []
            : await _db.Queryable<SysFormDef>().Where(x => formIds.Contains(x.Id)).Select(x => new { x.Id, x.Name }).ToListAsync();
        var formMap = forms.ToDictionary(x => x.Id, x => x.Name);
        return new PageResult<FormDataDto>
        {
            Items = list.Select(x => new FormDataDto
            {
                Id = x.Id,
                FormId = x.FormId,
                FormCode = x.FormCode,
                FormName = formMap.TryGetValue(x.FormId, out var name) ? name : null,
                DataJson = x.DataJson,
                SubmitBy = x.SubmitBy,
                SubmitTime = x.SubmitTime,
                CreateTime = x.CreateTime
            }).ToList(),
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

    /// <summary>
    /// 查找表单数据（FormService.FindFormAsync）
    /// </summary>
    private async Task<SysFormDef> FindFormAsync(long id)
        => await _db.Queryable<SysFormDef>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync()
            ?? throw new BusinessException("表单不存在", 404);

    /// <summary>
    /// 校验 And 规范化结构（FormService.ValidateAndNormalizeSchema）
    /// </summary>
    private static List<FormFieldDto> ValidateAndNormalizeSchema(string schemaJson)
    {
        if (string.IsNullOrWhiteSpace(schemaJson)) throw new BusinessException("表单字段定义不能为空");
        List<FormFieldDto>? fields;
        try
        {
            fields = JsonSerializer.Deserialize<List<FormFieldDto>>(schemaJson, JsonOptions);
        }
        catch (JsonException)
        {
            throw new BusinessException("表单字段定义 JSON 格式不正确");
        }

        if (fields is null || fields.Count == 0) throw new BusinessException("至少需要配置一个表单字段");
        if (fields.Count > 50) throw new BusinessException("表单字段数量不能超过 50");
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in fields)
        {
            field.Key = (field.Key ?? string.Empty).Trim();
            field.Label = (field.Label ?? string.Empty).Trim();
            field.Type = string.IsNullOrWhiteSpace(field.Type) ? "text" : field.Type.Trim().ToLowerInvariant();
            if (!KeyRegex.IsMatch(field.Key)) throw new BusinessException($"字段标识 {field.Key} 格式不正确，需以字母开头，仅含字母、数字、下划线，长度 2-32");
            if (!keys.Add(field.Key)) throw new BusinessException($"字段标识 {field.Key} 重复");
            if (field.Label.Length == 0) throw new BusinessException("字段名称不能为空");
            if (field.Label.Length > 64) throw new BusinessException("字段名称长度不能超过 64");
            if (!AllowedTypes.Contains(field.Type)) throw new BusinessException($"字段 {field.Label} 类型不支持：{field.Type}");
            field.Options = (field.Options ?? []).Select(x => (x ?? string.Empty).Trim()).Where(x => x.Length > 0).Distinct().ToList();
            if (field.Type == "select" && field.Options.Count == 0) throw new BusinessException($"下拉字段 {field.Label} 至少需要一个选项");
            if (field.Options.Count > 50) throw new BusinessException($"字段 {field.Label} 选项数量不能超过 50");
        }

        return fields;
    }

    /// <summary>
    /// 转表单数据 DTO（FormService.ToFormDto）
    /// </summary>
    private static FormDefDto ToFormDto(SysFormDef x) => new()
    {
        Id = x.Id,
        Name = x.Name,
        Code = x.Code,
        Description = x.Description,
        SchemaJson = x.SchemaJson,
        Status = x.Status,
        CreateBy = x.CreateBy,
        CreateTime = x.CreateTime,
        UpdateTime = x.UpdateTime
    };
}
