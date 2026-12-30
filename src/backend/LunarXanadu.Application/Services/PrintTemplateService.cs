// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/PrintTemplateService.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.Net;
using System.Text.RegularExpressions;
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

/// <summary>
/// PrintTemplateService：应用服务/处理器（src/backend/LunarXanadu.Application/Services/PrintTemplateService.cs）
/// </summary>
public class PrintTemplateService
{
    private static readonly Regex PlaceholderRegex = new(@"\{\{\s*([a-zA-Z0-9_.-]+)\s*\}\}", RegexOptions.Compiled);
    private readonly ISqlSugarClient _db;

    /// <summary>
    /// 构造函数：初始化 PrintTemplateService 实例及其依赖
    /// </summary>
    public PrintTemplateService(ISqlSugarClient db) => _db = db;

    /// <summary>
    /// 分页查询（PrintTemplateService.GetPageAsync）
    /// </summary>
    public async Task<PageResult<PrintTemplateDto>> GetPageAsync(PrintTemplateQuery query)
    {
        var keyword = query.Keyword?.Trim();
        RefAsync<int> total = 0;
        var list = await _db.Queryable<SysPrintTemplate>()
            .Where(x => !x.IsDeleted)
            .WhereIF(query.Status.HasValue, x => x.Status == query.Status!.Value)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x =>
                x.Name.Contains(keyword!) || x.Code.Contains(keyword!) ||
                (x.Remark != null && x.Remark.Contains(keyword!)))
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);
        return new PageResult<PrintTemplateDto>
        {
            Items = list.Select(ToDto).ToList(),
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

    /// <summary>
    /// 获取（PrintTemplateService.GetAsync）
    /// </summary>
    public async Task<PrintTemplateDto> GetAsync(long id) => ToDto(await FindAsync(id));

    /// <summary>
    /// 创建（PrintTemplateService.CreateAsync）
    /// </summary>
    public async Task<long> CreateAsync(SavePrintTemplateRequest request, string account)
    {
        var code = request.Code.Trim();
        if (await _db.Queryable<SysPrintTemplate>().AnyAsync(x => x.Code == code && !x.IsDeleted))
            throw new BusinessException("模板编码已存在");
        var entity = new SysPrintTemplate
        {
            Name = request.Name.Trim(),
            Code = code,
            Content = request.Content.Trim(),
            Remark = request.Remark?.Trim(),
            Status = request.Status,
            CreateBy = account,
            CreateTime = DateTime.Now
        };
        return await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
    }

    /// <summary>
    /// 更新（PrintTemplateService.UpdateAsync）
    /// </summary>
    public async Task UpdateAsync(long id, SavePrintTemplateRequest request, string account)
    {
        var entity = await FindAsync(id);
        var code = request.Code.Trim();
        if (await _db.Queryable<SysPrintTemplate>().AnyAsync(x => x.Code == code && x.Id != id && !x.IsDeleted))
            throw new BusinessException("模板编码已存在");
        entity.Name = request.Name.Trim();
        entity.Code = code;
        entity.Content = request.Content.Trim();
        entity.Remark = request.Remark?.Trim();
        entity.Status = request.Status;
        entity.UpdateBy = account;
        entity.UpdateTime = DateTime.Now;
        await _db.Updateable(entity).ExecuteCommandAsync();
    }

    /// <summary>
    /// 删除（PrintTemplateService.DeleteAsync）
    /// </summary>
    public async Task DeleteAsync(long id, string account)
    {
        _ = await FindAsync(id);
        await _db.Updateable<SysPrintTemplate>()
            .SetColumns(x => new SysPrintTemplate { IsDeleted = true, UpdateBy = account, UpdateTime = DateTime.Now })
            .Where(x => x.Id == id && !x.IsDeleted)
            .ExecuteCommandAsync();
    }

    /// <summary>
    /// 渲染（PrintTemplateService.RenderAsync）
    /// </summary>
    public async Task<PrintRenderResultDto> RenderAsync(PrintRenderRequest request)
    {
        var entity = await FindAsync(request.TemplateId);
        var variables = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (request.Variables is not null)
        {
            foreach (var item in request.Variables) variables[item.Key] = item.Value ?? string.Empty;
        }

        var html = PlaceholderRegex.Replace(entity.Content, match =>
        {
            var key = match.Groups[1].Value;
            return variables.TryGetValue(key, out var value) ? WebUtility.HtmlEncode(value) : match.Value;
        });
        return new PrintRenderResultDto { TemplateCode = entity.Code, Title = entity.Name, Html = html };
    }

    /// <summary>
    /// 查找（PrintTemplateService.FindAsync）
    /// </summary>
    private async Task<SysPrintTemplate> FindAsync(long id)
        => await _db.Queryable<SysPrintTemplate>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync()
            ?? throw new BusinessException("打印模板不存在", 404);

    /// <summary>
    /// 转换为 DTO（PrintTemplateService.ToDto）
    /// </summary>
    private static PrintTemplateDto ToDto(SysPrintTemplate x) => new()
    {
        Id = x.Id,
        Name = x.Name,
        Code = x.Code,
        Content = x.Content,
        Remark = x.Remark,
        Status = x.Status,
        CreateBy = x.CreateBy,
        CreateTime = x.CreateTime,
        UpdateTime = x.UpdateTime
    };
}
