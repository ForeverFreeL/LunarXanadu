// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Modules/Print/PrintTemplateService.cs（打印模板应用服务）
// 主要职责：维护打印模板元数据（名称、编码、HTML 模板内容、备注、启停状态），
// 提供分页/详情/新增/更新/逻辑删除，以及按通配占位符渲染 HTML 模板并返回渲染结果。
// ------------------------------------------------------------
using System.Net;
using System.Text.RegularExpressions;
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Modules.Print;

/// <summary>
/// 打印模板应用服务：负责 sys_print_template 模板定义的增删改查与 HTML 占位符渲染。
/// 模板内容按原样作为 HTML 片段保存和返回，渲染时仅对传入变量做 HTML 转义并替换形如
/// <c>{{ key }}</c> 的占位符，避免变量值被浏览器当作标签或脚本执行；
/// 未提供的占位符保持原样，便于调用方发现缺失变量或交给后续 PDF 转换处理。
/// </summary>
public class PrintTemplateService
{
    /// <summary>
    /// 占位符匹配规则：允许字母、数字、下划线、点和短横线组成的变量名，并容忍花括号内两侧空白，
    /// 用于识别模板中的 <c>{{ key }}</c> 形式并提取第 1 组作为变量名称。
    /// </summary>
    private static readonly Regex PlaceholderRegex = new(@"\{\{\s*([a-zA-Z0-9_.-]+)\s*\}\}", RegexOptions.Compiled);
    /// <summary>
    /// SqlSugar 数据库客户端：读写 sys_print_template 模板定义表，并支撑模板查询与持久化。
    /// </summary>
    private readonly ISqlSugarClient _db;

    /// <summary>
    /// 构造函数：注入数据库访问客户端，用于打印模板元数据的查询和保存。
    /// </summary>
    public PrintTemplateService(ISqlSugarClient db) => _db = db;

    /// <summary>
    /// 分页查询未删除的打印模板定义，支持按启停状态精确筛选，并用关键字模糊匹配模板名称、编码或备注；
    /// 结果按主键倒序返回并映射为打印模板 DTO 分页对象。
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
    /// 按主键查询单个未删除的打印模板定义并映射为 DTO；模板不存在或已逻辑删除时抛出 404 业务异常。
    /// </summary>
    public async Task<PrintTemplateDto> GetAsync(long id) => ToDto(await FindAsync(id));

    /// <summary>
    /// 新建打印模板：去除编码首尾空白并检查未删除模板中的编码唯一性，
    /// 保存名称、编码、去掉首尾空白的 HTML 内容、备注和启停状态，同时记录创建账号与创建时间，
    /// 返回新生成模板主键。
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
    /// 更新指定打印模板：先确认模板存在，再排除自身检查编码唯一性，
    /// 覆盖名称、编码、HTML 内容、备注和状态，并写入修改账号与修改时间。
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
    /// 逻辑删除指定打印模板：确认模板存在后仅将未删除记录标记为已删除，
    /// 并记录操作账号与删除时间，保留历史数据不做物理删除。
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
    /// 按模板主键加载打印模板并用请求中的变量表渲染 HTML：变量名匹配忽略大小写，空值按空字符串处理；
    /// 仅替换能在变量表中找到的占位符，替换值经过 HTML 编码以防变量注入标签或脚本，未匹配的占位符原样保留。
    /// 返回模板编码、模板名称作为标题以及渲染后的 HTML 片段。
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
            // 变量值来自外部输入，必须 HTML 编码后再写入模板；缺失变量保留占位符便于调用方识别。
            return variables.TryGetValue(key, out var value) ? WebUtility.HtmlEncode(value) : match.Value;
        });
        return new PrintRenderResultDto { TemplateCode = entity.Code, Title = entity.Name, Html = html };
    }

    /// <summary>
    /// 按主键查找未删除的打印模板实体，作为读写方法的统一入口；不存在或已删除时抛出 404 业务异常。
    /// </summary>
    private async Task<SysPrintTemplate> FindAsync(long id)
        => await _db.Queryable<SysPrintTemplate>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync()
            ?? throw new BusinessException("打印模板不存在", 404);

    /// <summary>
    /// 将打印模板实体投影为对外 DTO，保留模板内容、备注、状态以及创建/更新时间供管理端展示。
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
