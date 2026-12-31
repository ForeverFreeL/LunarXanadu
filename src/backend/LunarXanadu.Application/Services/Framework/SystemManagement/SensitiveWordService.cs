// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/SystemManagement/SensitiveWordService.cs
// 主要职责：维护敏感词库（SysSensitiveWord）的分页查询、详情、增改软删除与去重；
//           向公告、私信等业务提供敏感词检测与替换能力：CheckAsync 返回命中词与掩码文本，
//           EnsureCleanAsync 在内容命中启用敏感词时抛出业务异常以拦截发布/发送。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Framework.SystemManagement;

/// <summary>
/// 敏感词应用服务：管理敏感词词条（词、分类、启用状态、备注）并提供统一的内容合规校验。
/// 只有未软删除且 Status 等于 1（启用）的词条参与匹配；匹配采用 OrdinalIgnoreCase 不区分大小写。
/// 规则为简单子串包含匹配（非 AC 自动机），并先按长度降序做替换，避免短词先替换破坏长词命中；
/// 词条实体继承 EntityBase，查询写入受全局租户过滤器约束。
/// </summary>
public class SensitiveWordService
{
    /// <summary>SqlSugar 数据库访问客户端，用于敏感词词条的查询、写入与软删除。</summary>
    private readonly ISqlSugarClient _db;

    /// <summary>
    /// 注入数据库访问客户端；本服务不缓存词库，每次校验实时读取已启用词条。
    /// </summary>
    public SensitiveWordService(ISqlSugarClient db)
    {
        _db = db;
    }

    /// <summary>
    /// 分页查询未删除敏感词：支持按启用状态精确筛选、按分类精确筛选（分类先 Trim），
    /// 关键字同时模糊匹配敏感词、分类与备注；结果按 Id 倒序（最新维护的在前）分页返回。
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
    /// 按主键查询单个未删除敏感词详情；不存在或已软删除时抛出 404 业务异常。
    /// </summary>
    public async Task<SensitiveWordDto> GetAsync(long id) => ToDto(await FindAsync(id));

    /// <summary>
    /// 新增敏感词：先 Trim 并拒绝空白词条；再校验未删除词条中不存在同名词（重复抛业务异常）；
    /// 分类与备注经 Trim 后空白归一为 null，状态取请求值，记录创建人与创建时间并返回新词条 Id。
    /// 新增词条会立即生效于后续的 CheckAsync/EnsureCleanAsync（服务端无缓存）。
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
    /// 修改敏感词：加载未删除词条（不存在抛 404），校验新词非空且与其它未删除词条不重复
    /// （唯一性校验排除当前词条自身）；随后更新词、分类（空白归一为 null）、启用状态、备注
    /// 及更新人/更新时间。若修改的是启用词条或将其启用/禁用，校验行为对后续内容实时变化。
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
    /// 软删除敏感词：先确认词条存在（不存在抛 404），随后以条件更新方式将 IsDeleted 置为 true
    /// 并写入更新人与更新时间，不物理删除记录；软删除后该词条不再参与内容校验与列表查询。
    /// </summary>
    public async Task DeleteAsync(long id, string account)
    {
        _ = await FindAsync(id);
        if (!DeleteModeContext.UseSoftDelete)
        {
            await _db.Deleteable<SysSensitiveWord>().Where(x => x.Id == id).ExecuteCommandAsync();
            return;
        }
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
    /// 检测文本中的敏感词并生成掩码结果：加载全部未删除且启用的敏感词，按不区分大小写的子串
    /// 包含关系匹配（去重后返回命中列表）；替换时按词长从长到短依次将命中的原词替换为 "***"
    /// （不区分大小写），避免短词先替换导致长词失配或残留；返回原始文本、是否命中、
    /// 命中词列表与替换后的 FilteredText。本方法不抛业务异常，供预览/提示类场景使用。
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
        // 长词优先替换：例如同时命中“测试”和“测试词”时先替换更长的词，避免短词替换后长词无法匹配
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
    /// 合规校验守卫：把标题、内容等多个待检文本过滤空白后用换行符拼接为整体（换行分隔可避免
    /// 一个字段的结尾与另一个字段的开头拼出误命中），整体为空时直接放行；否则加载全部未删除且
    /// 启用的敏感词，找到首个不区分大小写命中的词即抛出业务异常“内容包含敏感词：xxx”，
    /// 用于公告保存/发布、站内消息发送/重发等写入前的统一拦截。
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
    /// 校验敏感词唯一性：在未删除词条中检查是否存在相同 Word（更新时通过 excludeId 排除自身），
    /// 已存在则抛出业务异常“敏感词已存在”；已软删除的同名词条不占用唯一性。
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
    /// 加载未软删除的敏感词实体，供详情/修改/删除复用；不存在或已软删除时抛出 404 业务异常。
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
    /// 规范化可选文本字段：去除首尾空白，空白字符串统一转为 null，避免存入空串。
    /// </summary>
    private static string? NormalizeText(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;
    }

    /// <summary>
    /// 将敏感词实体映射为 SensitiveWordDto，输出词条内容、分类、状态、备注及审计时间字段。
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
