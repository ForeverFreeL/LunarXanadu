// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/SensitiveWordService.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

/// <summary>
/// SensitiveWordService：应用服务/处理器（src/backend/LunarXanadu.Application/Services/SensitiveWordService.cs）
/// </summary>
public class SensitiveWordService
{
    private readonly ISqlSugarClient _db;

    /// <summary>
    /// 构造函数：初始化 SensitiveWordService 实例及其依赖
    /// </summary>
    public SensitiveWordService(ISqlSugarClient db)
    {
        _db = db;
    }

    /// <summary>
    /// 分页查询（SensitiveWordService.GetPageAsync）
    /// </summary>
    public async Task<PageResult<SensitiveWordDto>> GetPageAsync(SensitiveWordQuery query)
    {
        var keyword = query.Keyword?.Trim();
        var category = query.Category?.Trim();
        RefAsync<int> total = 0;
        var list = await _db.Queryable<SysSensitiveWord>()
            .Where(x => !x.IsDeleted)
            .WhereIF(query.Status.HasValue, x => x.Status == query.Status!.Value)
            .WhereIF(!string.IsNullOrWhiteSpace(category), x => x.Category == category)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x =>
                x.Word.Contains(keyword!) ||
                (x.Category != null && x.Category.Contains(keyword!)) ||
                (x.Remark != null && x.Remark.Contains(keyword!)))
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);

        return new PageResult<SensitiveWordDto>
        {
            Items = list.Select(ToDto).ToList(),
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

    /// <summary>
    /// 获取（SensitiveWordService.GetAsync）
    /// </summary>
    public async Task<SensitiveWordDto> GetAsync(long id) => ToDto(await FindAsync(id));

    /// <summary>
    /// 创建（SensitiveWordService.CreateAsync）
    /// </summary>
    public async Task<long> CreateAsync(SaveSensitiveWordRequest request, string account)
    {
        var word = request.Word.Trim();
        if (word.Length == 0)
        {
            throw new BusinessException("敏感词不能为空");
        }

        await EnsureWordUniqueAsync(word, null);
        var entity = new SysSensitiveWord
        {
            Word = word,
            Category = NormalizeText(request.Category),
            Status = request.Status,
            Remark = NormalizeText(request.Remark),
            CreateBy = account,
            CreateTime = DateTime.Now
        };
        return await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
    }

    /// <summary>
    /// 更新（SensitiveWordService.UpdateAsync）
    /// </summary>
    public async Task UpdateAsync(long id, SaveSensitiveWordRequest request, string account)
    {
        var entity = await FindAsync(id);
        var word = request.Word.Trim();
        if (word.Length == 0)
        {
            throw new BusinessException("敏感词不能为空");
        }

        await EnsureWordUniqueAsync(word, id);
        entity.Word = word;
        entity.Category = NormalizeText(request.Category);
        entity.Status = request.Status;
        entity.Remark = NormalizeText(request.Remark);
        entity.UpdateBy = account;
        entity.UpdateTime = DateTime.Now;
        await _db.Updateable(entity).ExecuteCommandAsync();
    }

    /// <summary>
    /// 删除（SensitiveWordService.DeleteAsync）
    /// </summary>
    public async Task DeleteAsync(long id, string account)
    {
        _ = await FindAsync(id);
        await _db.Updateable<SysSensitiveWord>()
            .SetColumns(x => new SysSensitiveWord
            {
                IsDeleted = true,
                UpdateBy = account,
                UpdateTime = DateTime.Now
            })
            .Where(x => x.Id == id && !x.IsDeleted)
            .ExecuteCommandAsync();
    }

    /// <summary>
    /// 检查（SensitiveWordService.CheckAsync）
    /// </summary>
    public async Task<SensitiveCheckResultDto> CheckAsync(string text)
    {
        var words = await _db.Queryable<SysSensitiveWord>()
            .Where(x => !x.IsDeleted && x.Status == 1)
            .OrderBy(x => x.Id, OrderByType.Desc)
            .Select(x => x.Word)
            .ToListAsync();

        var matched = words
            .Where(w => !string.IsNullOrWhiteSpace(w) && text.Contains(w, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var filtered = text;
        foreach (var word in matched.OrderByDescending(x => x.Length))
        {
            filtered = filtered.Replace(word, "***", StringComparison.OrdinalIgnoreCase);
        }

        return new SensitiveCheckResultDto
        {
            Text = text,
            Hit = matched.Count > 0,
            MatchedWords = matched,
            FilteredText = filtered
        };
    }

    /// <summary>
    /// 确保 Clean（SensitiveWordService.EnsureCleanAsync）
    /// </summary>
    public async Task EnsureCleanAsync(params string?[] texts)
    {
        var content = string.Join("\n", texts.Where(x => !string.IsNullOrWhiteSpace(x)));
        if (content.Length == 0)
        {
            return;
        }

        var words = await _db.Queryable<SysSensitiveWord>()
            .Where(x => !x.IsDeleted && x.Status == 1)
            .Select(x => x.Word)
            .ToListAsync();
        var hit = words.FirstOrDefault(w =>
            !string.IsNullOrWhiteSpace(w) && content.Contains(w, StringComparison.OrdinalIgnoreCase));
        if (hit is not null)
        {
            throw new BusinessException($"内容包含敏感词：{hit}");
        }
    }

    /// <summary>
    /// 确保 Word Unique（SensitiveWordService.EnsureWordUniqueAsync）
    /// </summary>
    private async Task EnsureWordUniqueAsync(string word, long? excludeId)
    {
        var exists = await _db.Queryable<SysSensitiveWord>()
            .Where(x => !x.IsDeleted && x.Word == word)
            .WhereIF(excludeId.HasValue, x => x.Id != excludeId!.Value)
            .AnyAsync();
        if (exists)
        {
            throw new BusinessException("敏感词已存在");
        }
    }

    /// <summary>
    /// 查找（SensitiveWordService.FindAsync）
    /// </summary>
    private async Task<SysSensitiveWord> FindAsync(long id)
    {
        var entity = await _db.Queryable<SysSensitiveWord>()
            .Where(x => x.Id == id && !x.IsDeleted)
            .FirstAsync();
        if (entity is null)
        {
            throw new BusinessException("敏感词不存在或已删除", 404);
        }

        return entity;
    }

    /// <summary>
    /// 规范化 Text（SensitiveWordService.NormalizeText）
    /// </summary>
    private static string? NormalizeText(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;
    }

    /// <summary>
    /// 转换为 DTO（SensitiveWordService.ToDto）
    /// </summary>
    private static SensitiveWordDto ToDto(SysSensitiveWord x) => new()
    {
        Id = x.Id,
        Word = x.Word,
        Category = x.Category,
        Status = x.Status,
        Remark = x.Remark,
        CreateBy = x.CreateBy,
        CreateTime = x.CreateTime,
        UpdateTime = x.UpdateTime
    };
}
