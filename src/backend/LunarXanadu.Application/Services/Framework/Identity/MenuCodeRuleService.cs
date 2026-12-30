// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/Identity/MenuCodeRuleService.cs
// 主要职责：维护菜单级编码规则配置校验、规则预览与运行时编码生成；读取数据库表/字段元数据，
//           支持 {字段名}、日期格式占位符与 {seq:N} 每日流水号占位符，并将流水号持久化到 sys_code_sequence 保证编码连续不重复。
// ------------------------------------------------------------
using System.Globalization;
using System.Text.RegularExpressions;
using SqlSugar;
using LunarXanadu.Application.Services.Modules.Tools;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Framework.Identity;

/// <summary>
/// 菜单编码规则应用服务：为页面菜单绑定的业务数据表提供编码规则配置校验、示例预览和新增数据时的编码生成能力。
/// 规则模板支持任意自定义文本与占位符组合：{字段名} 读取当前记录对应字段值，{yyyyMMdd} 等日期格式输出当前时间，
/// {seq} 或 {seq:N} 输出按自然日重置的流水号；编辑场景不重新生成编码，确保业务编码在修改记录时保持不变。
/// </summary>
public class MenuCodeRuleService
{
    /// <summary>
    /// 匹配编码规则中花括号占位符的正则表达式，例如 {name}、{yyyyMMdd}、{seq:4}。
    /// </summary>
    private static readonly Regex TokenRegex = new(@"\{([^{}]+)\}", RegexOptions.Compiled);

    /// <summary>
    /// 匹配流水号占位符的正则表达式：seq 或 seq:N，N 表示流水号最小位数。
    /// </summary>
    private static readonly Regex SequenceTokenRegex = new(@"^seq(?::(\d{1,2}))?$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>
    /// 匹配日期时间格式占位符的正则表达式：只允许 y/M/d/H/h/m/s 与常见日期分隔符，避免与普通字段名混淆。
    /// </summary>
    private static readonly Regex DateTokenRegex = new(@"^[yMdHhms:\-/_ .]+$", RegexOptions.Compiled);

    /// <summary>
    /// SqlSugar 数据库访问客户端：查询菜单实体、读取与更新编码流水号记录。
    /// </summary>
    private readonly ISqlSugarClient _db;

    /// <summary>
    /// 代码生成服务：复用其 SQLite 表清单与字段元数据读取能力，保证菜单编码规则选表/选字段口径与代码生成器一致。
    /// </summary>
    private readonly CodeGenService _codeGenService;

    /// <summary>
    /// 构造函数：注入数据库客户端与代码生成服务，用于菜单查询、流水号持久化及表结构元数据读取。
    /// </summary>
    public MenuCodeRuleService(ISqlSugarClient db, CodeGenService codeGenService)
    {
        _db = db;
        _codeGenService = codeGenService;
    }

    /// <summary>
    /// 获取当前数据库可用于编码规则配置的数据表清单（排除 SQLite 系统表与迁移历史表），返回表名、字段数与实体名建议。
    /// </summary>
    public async Task<List<CodeGenTableDto>> GetTablesAsync()
        => await _codeGenService.GetTablesAsync();

    /// <summary>
    /// 获取指定数据表的字段元数据，用于编码规则弹窗选择目标字段与参与拼码的字段；表不存在时由代码生成服务抛出 404 业务异常。
    /// </summary>
    public async Task<List<CodeGenColumnDto>> GetColumnsAsync(string tableName)
        => await _codeGenService.GetColumnsAsync(tableName);

    /// <summary>
    /// 校验菜单请求中的编码规则配置：全部字段均为空表示未启用编码规则，直接通过；
    /// 只要填写任意一项则必须同时提供存在的数据表、属于该表的目标字段、非空规则模板，且选中的字段与规则占位符都必须合法。
    /// </summary>
    public async Task ValidateMenuConfigAsync(string? codeTable, string? codeField, List<string>? codeFields, string? codeRule)
    {
        var tableName = codeTable?.Trim() ?? string.Empty;
        var fieldName = codeField?.Trim() ?? string.Empty;
        var rule = codeRule?.Trim() ?? string.Empty;
        var anyConfig = !string.IsNullOrEmpty(tableName)
            || !string.IsNullOrEmpty(fieldName)
            || !string.IsNullOrEmpty(rule)
            || (codeFields is not null && codeFields.Count > 0);
        if (!anyConfig)
        {
            return;
        }

        if (string.IsNullOrEmpty(tableName))
        {
            throw new BusinessException("配置编码规则时必须选择数据表");
        }

        if (string.IsNullOrEmpty(fieldName))
        {
            throw new BusinessException("配置编码规则时必须选择编码字段");
        }

        if (string.IsNullOrEmpty(rule))
        {
            throw new BusinessException("配置编码规则时必须填写编码规则模板");
        }

        if (rule.Length > 512)
        {
            throw new BusinessException("编码规则长度不能超过 512 个字符");
        }

        // 读取真实表结构，既校验表存在，也校验目标字段与规则中引用的字段都属于该表
        var columns = await _codeGenService.GetColumnsAsync(tableName);
        var columnNames = columns.Select(x => x.ColumnName).ToList();
        if (!columnNames.Contains(fieldName, StringComparer.OrdinalIgnoreCase))
        {
            throw new BusinessException($"编码字段不存在：{fieldName}");
        }

        foreach (var item in codeFields ?? [])
        {
            var selected = item?.Trim() ?? string.Empty;
            if (selected.Length == 0)
            {
                throw new BusinessException("编码规则选中的字段不能为空");
            }

            if (!columnNames.Contains(selected, StringComparer.OrdinalIgnoreCase))
            {
                throw new BusinessException($"编码规则选中的字段不存在：{selected}");
            }
        }

        ValidateRuleTemplate(rule, columnNames);
    }

    /// <summary>
    /// 预览编码规则：校验数据表与规则合法性后，按示例字段值渲染一条编码示例；
    /// 预览使用的流水号固定为 1，不写入 sys_code_sequence，避免占用真实业务流水号。
    /// </summary>
    public async Task<CodeRulePreviewDto> PreviewAsync(CodeRulePreviewRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var tableName = request.TableName?.Trim() ?? string.Empty;
        var rule = request.Rule?.Trim() ?? string.Empty;
        if (tableName.Length == 0)
        {
            throw new BusinessException("请先选择编码规则数据表");
        }

        if (rule.Length == 0)
        {
            throw new BusinessException("请填写编码规则模板");
        }

        if (rule.Length > 512)
        {
            throw new BusinessException("编码规则长度不能超过 512 个字符");
        }

        var columns = await _codeGenService.GetColumnsAsync(tableName);
        var columnNames = columns.Select(x => x.ColumnName).ToList();
        ValidateRuleTemplate(rule, columnNames);
        var values = ToCaseInsensitiveValues(request.FieldValues);
        var preview = RenderRule(rule, columnNames, values, DateTime.Now, 1, "示例");
        return new CodeRulePreviewDto
        {
            Code = preview,
            TableName = tableName
        };
    }

    /// <summary>
    /// 按数据表与目标字段查询已启用的编码规则配置：用于角色等业务表单在打开弹窗时判断该编码字段是否由规则自动生成，
    /// 若存在多个页面菜单绑定同一数据表与字段，取主键最小的启用页面菜单作为规则来源。
    /// </summary>
    public async Task<CodeRuleConfigDto> GetRuleConfigAsync(string tableName, string fieldName)
    {
        var table = tableName?.Trim() ?? string.Empty;
        var field = fieldName?.Trim() ?? string.Empty;
        var menu = await FindRuleMenuAsync(table, field);
        return new CodeRuleConfigDto
        {
            Configured = menu is not null,
            TableName = table,
            FieldName = field,
            Rule = menu?.CodeRule ?? string.Empty
        };
    }

    /// <summary>
    /// 按数据表与目标字段查找启用的编码规则并生成编码：业务服务在新增业务数据时调用，
    /// 未配置对应编码规则时返回 null，由调用方沿用原请求编码或自行校验必填。
    /// </summary>
    public async Task<CodeRuleGenerateDto?> GenerateByTableAsync(string tableName, string fieldName, CodeRuleGenerateRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var menu = await FindRuleMenuAsync(tableName?.Trim() ?? string.Empty, fieldName?.Trim() ?? string.Empty);
        if (menu is null)
        {
            return null;
        }

        return await GenerateForMenuAsync(menu, request);
    }

    /// <summary>
    /// 按菜单配置的编码规则生成业务数据编码：编辑场景（IsEdit=true）直接原样返回现有编码且不占用流水号；
    /// 新增场景（IsEdit=false）读取菜单绑定的数据表与规则，渲染字段/日期/流水号占位符并原子递增当日流水号。
    /// </summary>
    public async Task<CodeRuleGenerateDto> GenerateAsync(long menuId, CodeRuleGenerateRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var menu = await _db.Queryable<SysMenu>()
            .Where(x => x.Id == menuId && !x.IsDeleted)
            .FirstAsync()
            ?? throw new BusinessException("菜单不存在", 404);
        return await GenerateForMenuAsync(menu, request);
    }

    /// <summary>
    /// 查找数据表与字段对应的启用页面菜单编码规则：仅匹配启用且未删除的页面菜单，
    /// 按菜单主键升序取第一条，避免同一数据表配置多条规则时行为不确定。
    /// </summary>
    private async Task<SysMenu?> FindRuleMenuAsync(string tableName, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(tableName) || string.IsNullOrWhiteSpace(fieldName))
        {
            return null;
        }

        return await _db.Queryable<SysMenu>()
            .Where(x => !x.IsDeleted && x.Status == 1 && x.Type == 2)
            .Where(x => x.CodeTable == tableName && x.CodeField == fieldName)
            .Where(x => x.CodeRule != null && x.CodeRule != "")
            .OrderBy(x => x.Id, OrderByType.Asc)
            .FirstAsync();
    }

    /// <summary>
    /// 针对指定菜单渲染或保留编码：编辑场景直接返回调用方传入的原编码且不递增流水号；
    /// 新增场景校验表字段与规则模板，渲染占位符并在存在流水号占位符时原子递增当日流水号后返回新编码。
    /// </summary>
    private async Task<CodeRuleGenerateDto> GenerateForMenuAsync(SysMenu menu, CodeRuleGenerateRequest request)
    {
        if (request.IsEdit)
        {
            // 编辑数据时编码保持不变，不校验模板也不递增流水号，避免修改操作改变已有业务编码
            return new CodeRuleGenerateDto
            {
                Code = request.CurrentCode ?? string.Empty,
                Generated = false,
                TableName = menu.CodeTable,
                FieldName = menu.CodeField
            };
        }

        if (string.IsNullOrWhiteSpace(menu.CodeTable)
            || string.IsNullOrWhiteSpace(menu.CodeField)
            || string.IsNullOrWhiteSpace(menu.CodeRule))
        {
            throw new BusinessException("当前菜单未配置编码规则");
        }

        var columns = await _codeGenService.GetColumnsAsync(menu.CodeTable);
        var columnNames = columns.Select(x => x.ColumnName).ToList();
        if (!columnNames.Contains(menu.CodeField, StringComparer.OrdinalIgnoreCase))
        {
            throw new BusinessException($"编码字段不存在：{menu.CodeField}");
        }

        ValidateRuleTemplate(menu.CodeRule, columnNames);
        var now = DateTime.Now;
        var hasSequence = TokenRegex.Matches(menu.CodeRule)
            .Any(match => TryParseSequenceWidth(match.Groups[1].Value.Trim(), out _));
        var sequence = hasSequence
            ? await NextSequenceAsync(menu.Id, now.ToString("yyyyMMdd", CultureInfo.InvariantCulture))
            : 1;
        var code = RenderRule(menu.CodeRule, columnNames, ToCaseInsensitiveValues(request.FieldValues), now, sequence, string.Empty);
        return new CodeRuleGenerateDto
        {
            Code = code,
            Generated = true,
            TableName = menu.CodeTable,
            FieldName = menu.CodeField
        };
    }

    /// <summary>
    /// 校验编码规则模板：规则长度不超过 512，逐个校验花括号占位符是否合法（流水号位数、日期格式或真实表字段），
    /// 并检查替换占位符后是否残留未闭合花括号，防止运行期生成乱码。
    /// </summary>
    private static void ValidateRuleTemplate(string rule, IReadOnlyCollection<string> columnNames)
    {
        if (rule.Length > 512)
        {
            throw new BusinessException("编码规则长度不能超过 512 个字符");
        }

        var remainder = TokenRegex.Replace(rule, match =>
        {
            var token = match.Groups[1].Value.Trim();
            if (token.Length == 0)
            {
                throw new BusinessException("编码规则中存在空的占位符 {}");
            }

            if (TryParseSequenceWidth(token, out _))
            {
                return string.Empty;
            }

            if (DateTokenRegex.IsMatch(token))
            {
                return string.Empty;
            }

            if (!columnNames.Contains(token, StringComparer.OrdinalIgnoreCase))
            {
                throw new BusinessException($"编码规则中的占位符 {{{token}}} 不存在，请填写表字段名或系统占位符（如 yyyyMMdd、seq:4）");
            }

            return string.Empty;
        });

        if (remainder.Contains('{') || remainder.Contains('}'))
        {
            throw new BusinessException("编码规则的花括号格式不正确，请使用 {字段名}、{yyyyMMdd} 或 {seq:4} 这类占位符");
        }
    }

    /// <summary>
    /// 渲染编码规则：将占位符替换为流水号、当前日期时间或字段值，未匹配到字段值时使用指定兜底文本；
    /// 规则中的普通文字、分隔符等原样保留，实现完全自定义的编码格式。
    /// </summary>
    private static string RenderRule(
        string rule,
        IReadOnlyCollection<string> columnNames,
        IReadOnlyDictionary<string, string?> fieldValues,
        DateTime now,
        int sequence,
        string missingFieldFallback)
    {
        return TokenRegex.Replace(rule, match =>
        {
            var token = match.Groups[1].Value.Trim();
            if (TryParseSequenceWidth(token, out var width))
            {
                return sequence.ToString(CultureInfo.InvariantCulture).PadLeft(width, '0');
            }

            if (DateTokenRegex.IsMatch(token))
            {
                return now.ToString(token, CultureInfo.InvariantCulture);
            }

            var columnName = columnNames.FirstOrDefault(name => string.Equals(name, token, StringComparison.OrdinalIgnoreCase));
            if (columnName is null)
            {
                return string.Empty;
            }

            if (fieldValues.TryGetValue(columnName, out var value) && !string.IsNullOrEmpty(value))
            {
                return value;
            }

            return missingFieldFallback;
        });
    }

    /// <summary>
    /// 解析流水号占位符：seq 默认 4 位，seq:N 指定 1-12 位；位数越界或非数字时抛出业务异常。
    /// </summary>
    private static bool TryParseSequenceWidth(string token, out int width)
    {
        width = 4;
        var match = SequenceTokenRegex.Match(token);
        if (!match.Success)
        {
            return false;
        }

        if (match.Groups[1].Success)
        {
            if (!int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out width)
                || width < 1
                || width > 12)
            {
                throw new BusinessException("流水号占位符位数需在 1-12 之间，例如 {seq:4}");
            }
        }

        return true;
    }

    /// <summary>
    /// 获取下一个每日流水号：在事务中按 menuId + yyyyMMdd 查询 sys_code_sequence，存在则加 1，不存在则插入初始值 1，
    /// 事务提交成功后返回本次占用序号；异常时回滚并继续抛出，避免流水号跳号或重复。
    /// </summary>
    private async Task<int> NextSequenceAsync(long menuId, string sequenceKey)
    {
        await _db.Ado.BeginTranAsync();
        try
        {
            var values = await _db.Ado.SqlQueryAsync<int>(
                "SELECT current_value FROM sys_code_sequence WHERE menu_id = @MenuId AND sequence_key = @SequenceKey",
                new { MenuId = menuId, SequenceKey = sequenceKey });
            var next = (values.Count > 0 ? values[0] : 0) + 1;
            if (values.Count > 0)
            {
                await _db.Ado.ExecuteCommandAsync(
                    "UPDATE sys_code_sequence SET current_value = @NextValue, update_time = @Now WHERE menu_id = @MenuId AND sequence_key = @SequenceKey",
                    new { NextValue = next, Now = DateTime.Now, MenuId = menuId, SequenceKey = sequenceKey });
            }
            else
            {
                await _db.Ado.ExecuteCommandAsync(
                    "INSERT INTO sys_code_sequence (menu_id, sequence_key, current_value, update_time) VALUES (@MenuId, @SequenceKey, @NextValue, @Now)",
                    new { MenuId = menuId, SequenceKey = sequenceKey, NextValue = next, Now = DateTime.Now });
            }

            await _db.Ado.CommitTranAsync();
            return next;
        }
        catch
        {
            await _db.Ado.RollbackTranAsync();
            throw;
        }
    }

    /// <summary>
    /// 将请求中的字段值字典复制为大小写不敏感的字典，保证前端传入字段名大小写与数据库列名不一致时仍可正确取值。
    /// </summary>
    private static Dictionary<string, string?> ToCaseInsensitiveValues(Dictionary<string, string?>? values)
    {
        var result = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        if (values is null)
        {
            return result;
        }

        foreach (var pair in values)
        {
            if (!string.IsNullOrWhiteSpace(pair.Key))
            {
                result[pair.Key.Trim()] = pair.Value;
            }
        }

        return result;
    }
}
