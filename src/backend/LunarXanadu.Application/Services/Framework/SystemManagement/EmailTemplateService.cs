// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/SystemManagement/EmailTemplateService.cs（邮件模板应用服务）
// 主要职责：管理 sys_email_template 邮件模板的分页/详情/按编码查询、创建、更新与逻辑删除，
//           校验模板编码在未删除记录中的唯一性；并提供 {{变量名}} 占位符渲染能力，
//           将模板主题与正文中的变量替换为调用方传入的值（未提供时保留原占位符）。
// ------------------------------------------------------------
using System.Text.RegularExpressions;
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Framework.SystemManagement;

/// <summary>
/// 邮件模板应用服务：维护 sys_email_template 表数据（编码、名称、主题、正文、HTML 标记、启停状态与备注），
/// 创建/更新时强制模板编码在未删除数据中唯一并裁剪必填文本；支持按代码查询模板，
/// 以及将主题/正文中的 {{变量名}} 占位符按传入字典渲染为最终邮件内容。
/// </summary>
public class EmailTemplateService
{
    /// <summary>
    /// 占位符匹配正则：匹配双花括号包裹、允许内侧空格的变量名，变量名仅允许字母、数字、下划线、点与连字符；
    /// 使用 Compiled 提升批量渲染时的匹配性能。
    /// </summary>
    private static readonly Regex PlaceholderRegex = new(@"\{\{\s*([a-zA-Z0-9_.-]+)\s*\}\}", RegexOptions.Compiled);
    /// <summary>SqlSugar 数据库客户端，用于读写 sys_email_template 表。</summary>
    private readonly ISqlSugarClient _db;

    /// <summary>
    /// 构造函数：注入数据库客户端，模板数据全部持久化在 sys_email_template 表中。
    /// </summary>
    public EmailTemplateService(ISqlSugarClient db)
    {
        _db = db;
    }

    /// <summary>
    /// 分页查询未删除的邮件模板：可按状态过滤，关键字同时模糊匹配模板编码、名称与主题；结果按 Id 倒序返回。
    /// </summary>
    public async Task<PageResult<EmailTemplateDto>> GetPageAsync(EmailTemplateQuery query)
    {
        var keyword = query.Keyword?.Trim();
        RefAsync<int> total = 0;
        var list = await _db.Queryable<SysEmailTemplate>()
            .Where(x => !x.IsDeleted)
            .WhereIF(query.Status.HasValue, x => x.Status == query.Status!.Value)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x =>
                x.Code.Contains(keyword!) ||
                x.Name.Contains(keyword!) ||
                x.Subject.Contains(keyword!))
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);

        return new PageResult<EmailTemplateDto>
        {
            Items = list.Select(ToDto).ToList(),
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

    /// <summary>
    /// 按主键查询单个邮件模板，记录不存在或已逻辑删除时抛出 404 业务异常。
    /// </summary>
    public async Task<EmailTemplateDto> GetAsync(long id) => ToDto(await FindAsync(id));

    /// <summary>
    /// 按业务编码查询未删除的邮件模板（精确匹配），供业务模块按固定模板编码取用模板；不存在时抛出 404 业务异常。
    /// </summary>
    public async Task<EmailTemplateDto> GetByCodeAsync(string code)
    {
        var entity = await _db.Queryable<SysEmailTemplate>()
            .Where(x => !x.IsDeleted && x.Code == code)
            .FirstAsync();
        if (entity is null)
        {
            throw new BusinessException("邮件模板不存在或已删除", 404);
        }

        return ToDto(entity);
    }

    /// <summary>
    /// 创建邮件模板：裁剪编码并校验未删除记录中编码唯一，裁剪名称/主题/正文后落库，
    /// 空白备注归一化为 null，记录创建人与创建时间，返回新模板自增主键。
    /// </summary>
    public async Task<long> CreateAsync(SaveEmailTemplateRequest request, string account)
    {
        var code = request.Code.Trim();
        await EnsureCodeUniqueAsync(code, null);
        var entity = new SysEmailTemplate
        {
            Code = code,
            Name = request.Name.Trim(),
            Subject = request.Subject.Trim(),
            Body = request.Body.Trim(),
            IsHtml = request.IsHtml,
            Status = request.Status,
            Remark = NormalizeText(request.Remark),
            CreateBy = account,
            CreateTime = DateTime.Now
        };
        return await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
    }

    /// <summary>
    /// 更新邮件模板：先校验模板存在，再裁剪编码并校验编码在排除自身后不与其他未删除模板重复，
    /// 覆盖编码、名称、主题、正文、HTML 标记、状态与备注，并记录更新人与更新时间。
    /// </summary>
    public async Task UpdateAsync(long id, SaveEmailTemplateRequest request, string account)
    {
        var entity = await FindAsync(id);
        var code = request.Code.Trim();
        await EnsureCodeUniqueAsync(code, id);
        entity.Code = code;
        entity.Name = request.Name.Trim();
        entity.Subject = request.Subject.Trim();
        entity.Body = request.Body.Trim();
        entity.IsHtml = request.IsHtml;
        entity.Status = request.Status;
        entity.Remark = NormalizeText(request.Remark);
        entity.UpdateBy = account;
        entity.UpdateTime = DateTime.Now;
        await _db.Updateable(entity).ExecuteCommandAsync();
    }

    /// <summary>
    /// 逻辑删除邮件模板：确认模板存在后，仅更新 IsDeleted=true、UpdateBy 与 UpdateTime，
    /// 不物理删除记录，保留历史引用与审计信息。
    /// </summary>
    public async Task DeleteAsync(long id, string account)
    {
        _ = await FindAsync(id);
        if (!DeleteModeContext.UseSoftDelete)
        {
            await _db.Deleteable<SysEmailTemplate>().Where(x => x.Id == id).ExecuteCommandAsync();
            return;
        }
        await _db.Updateable<SysEmailTemplate>()
            .SetColumns(x => new SysEmailTemplate
            {
                IsDeleted = true,
                UpdateBy = account,
                UpdateTime = DateTime.Now
            })
            .Where(x => x.Id == id && !x.IsDeleted)
            .ExecuteCommandAsync();
    }

    /// <summary>
    /// 预览渲染：对请求中直接给出的主题与正文文本应用变量替换，返回渲染后的主题与正文（不落库、不改模板）。
    /// </summary>
    public EmailTemplateRenderDto Render(EmailTemplatePreviewRequest request)
        => new()
        {
            Subject = RenderText(request.Subject, request.Variables),
            Body = RenderText(request.Body, request.Variables)
        };

    /// <summary>
    /// 按已加载的模板 DTO 渲染最终邮件主题与正文，用传入变量字典替换 {{占位符}}；
    /// 渲染结果仅用于本次发送/展示，不修改数据库中的模板定义。
    /// </summary>
    public EmailTemplateRenderDto RenderTemplate(EmailTemplateDto template, Dictionary<string, string>? variables)
        => new()
        {
            Subject = RenderText(template.Subject, variables),
            Body = RenderText(template.Body, variables)
        };

    /// <summary>
    /// 文本占位符替换：用正则匹配 {{变量名}}，若变量字典中存在该键则替换为对应值（值为 null 时替换为空串），
    /// 未提供变量时保留原始占位符文本以便排查缺失字段；变量字典为空时所有占位符原样保留。
    /// </summary>
    private static string RenderText(string text, Dictionary<string, string>? variables)
    {
        var vars = variables ?? [];
        return PlaceholderRegex.Replace(text, match =>
        {
            var key = match.Groups[1].Value;
            return vars.TryGetValue(key, out var value) ? value ?? string.Empty : match.Value;
        });
    }

    /// <summary>
    /// 校验模板编码唯一性：在未删除模板中查找相同 Code，更新场景通过 excludeId 排除自身；
    /// 若已存在则抛出“模板编码已存在”业务异常。
    /// </summary>
    private async Task EnsureCodeUniqueAsync(string code, long? excludeId)
    {
        var exists = await _db.Queryable<SysEmailTemplate>()
            .Where(x => !x.IsDeleted && x.Code == code)
            .WhereIF(excludeId.HasValue, x => x.Id != excludeId!.Value)
            .AnyAsync();
        if (exists)
        {
            throw new BusinessException("模板编码已存在");
        }
    }

    /// <summary>
    /// 按主键查询未删除的邮件模板实体，不存在时抛出 404 业务异常，供查询/更新/删除共用。
    /// </summary>
    private async Task<SysEmailTemplate> FindAsync(long id)
    {
        var entity = await _db.Queryable<SysEmailTemplate>()
            .Where(x => x.Id == id && !x.IsDeleted)
            .FirstAsync();
        if (entity is null)
        {
            throw new BusinessException("邮件模板不存在或已删除", 404);
        }

        return entity;
    }

    /// <summary>
    /// 可选文本归一化：去除首尾空白，空字符串或纯空白统一转为 null，避免数据库中同时出现空串与 NULL 两种空值。
    /// </summary>
    private static string? NormalizeText(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;
    }

    /// <summary>
    /// 将 SysEmailTemplate 实体映射为 EmailTemplateDto，供接口层与渲染流程使用。
    /// </summary>
    private static EmailTemplateDto ToDto(SysEmailTemplate x) => new()
    {
        Id = x.Id,
        Code = x.Code,
        Name = x.Name,
        Subject = x.Subject,
        Body = x.Body,
        IsHtml = x.IsHtml,
        Status = x.Status,
        Remark = x.Remark,
        CreateBy = x.CreateBy,
        CreateTime = x.CreateTime,
        UpdateTime = x.UpdateTime
    };
}
