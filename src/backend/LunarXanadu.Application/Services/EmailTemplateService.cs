using System.Text.RegularExpressions;
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

public class EmailTemplateService
{
    private static readonly Regex PlaceholderRegex = new(@"\{\{\s*([a-zA-Z0-9_.-]+)\s*\}\}", RegexOptions.Compiled);
    private readonly ISqlSugarClient _db;

    public EmailTemplateService(ISqlSugarClient db)
    {
        _db = db;
    }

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

    public async Task<EmailTemplateDto> GetAsync(long id) => ToDto(await FindAsync(id));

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

    public async Task DeleteAsync(long id, string account)
    {
        _ = await FindAsync(id);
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

    public EmailTemplateRenderDto Render(EmailTemplatePreviewRequest request)
        => new()
        {
            Subject = RenderText(request.Subject, request.Variables),
            Body = RenderText(request.Body, request.Variables)
        };

    public EmailTemplateRenderDto RenderTemplate(EmailTemplateDto template, Dictionary<string, string>? variables)
        => new()
        {
            Subject = RenderText(template.Subject, variables),
            Body = RenderText(template.Body, variables)
        };

    private static string RenderText(string text, Dictionary<string, string>? variables)
    {
        var vars = variables ?? [];
        return PlaceholderRegex.Replace(text, match =>
        {
            var key = match.Groups[1].Value;
            return vars.TryGetValue(key, out var value) ? value ?? string.Empty : match.Value;
        });
    }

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

    private static string? NormalizeText(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;
    }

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
