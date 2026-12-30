// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/DbViewService.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.Data;
using System.Text.RegularExpressions;
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

/// <summary>
/// DbViewService：应用服务/处理器（src/backend/LunarXanadu.Application/Services/DbViewService.cs）
/// </summary>
public class DbViewService
{
    private static readonly Regex ForbiddenKeywordRegex = new(@"\b(insert|update|delete|drop|alter|create|attach|detach|pragma|vacuum|reindex|replace|trigger)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private readonly ISqlSugarClient _db;

    /// <summary>
    /// 构造函数：初始化 DbViewService 实例及其依赖
    /// </summary>
    public DbViewService(ISqlSugarClient db) => _db = db;

    /// <summary>
    /// 分页查询（DbViewService.GetPageAsync）
    /// </summary>
    public async Task<PageResult<DbViewDto>> GetPageAsync(DbViewQuery query)
    {
        var keyword = query.Keyword?.Trim();
        RefAsync<int> total = 0;
        var list = await _db.Queryable<SysDbView>()
            .Where(x => !x.IsDeleted)
            .WhereIF(query.Status.HasValue, x => x.Status == query.Status!.Value)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x =>
                x.Name.Contains(keyword!) || x.Code.Contains(keyword!) ||
                (x.Description != null && x.Description.Contains(keyword!)))
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);
        return new PageResult<DbViewDto>
        {
            Items = list.Select(ToDto).ToList(),
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

    /// <summary>
    /// 获取（DbViewService.GetAsync）
    /// </summary>
    public async Task<DbViewDto> GetAsync(long id) => ToDto(await FindAsync(id));

    /// <summary>
    /// 创建（DbViewService.CreateAsync）
    /// </summary>
    public async Task<long> CreateAsync(SaveDbViewRequest request, string account)
    {
        var code = request.Code.Trim().ToLowerInvariant();
        if (await _db.Queryable<SysDbView>().AnyAsync(x => x.Code == code && !x.IsDeleted))
            throw new BusinessException("视图编码已存在");
        var sql = NormalizeSql(request.SqlDefinition);
        var viewName = ViewName(code);
        await _db.Ado.ExecuteCommandAsync($"DROP VIEW IF EXISTS {viewName}");
        await _db.Ado.ExecuteCommandAsync($"CREATE VIEW {viewName} AS {sql}");
        var now = DateTime.Now;
        var entity = new SysDbView
        {
            Name = request.Name.Trim(),
            Code = code,
            SqlDefinition = sql,
            Description = request.Description?.Trim(),
            Status = request.Status,
            CreateBy = account,
            CreateTime = now
        };
        try
        {
            return await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
        }
        catch
        {
            await _db.Ado.ExecuteCommandAsync($"DROP VIEW IF EXISTS {viewName}");
            throw;
        }
    }

    /// <summary>
    /// 更新（DbViewService.UpdateAsync）
    /// </summary>
    public async Task UpdateAsync(long id, SaveDbViewRequest request, string account)
    {
        var entity = await FindAsync(id);
        var code = request.Code.Trim().ToLowerInvariant();
        if (await _db.Queryable<SysDbView>().AnyAsync(x => x.Code == code && x.Id != id && !x.IsDeleted))
            throw new BusinessException("视图编码已存在");
        var sql = NormalizeSql(request.SqlDefinition);
        var oldView = ViewName(entity.Code);
        var newView = ViewName(code);
        await _db.Ado.ExecuteCommandAsync($"DROP VIEW IF EXISTS {oldView}");
        if (oldView != newView) await _db.Ado.ExecuteCommandAsync($"DROP VIEW IF EXISTS {newView}");
        await _db.Ado.ExecuteCommandAsync($"CREATE VIEW {newView} AS {sql}");
        entity.Name = request.Name.Trim();
        entity.Code = code;
        entity.SqlDefinition = sql;
        entity.Description = request.Description?.Trim();
        entity.Status = request.Status;
        entity.UpdateBy = account;
        entity.UpdateTime = DateTime.Now;
        await _db.Updateable(entity).ExecuteCommandAsync();
    }

    /// <summary>
    /// 删除（DbViewService.DeleteAsync）
    /// </summary>
    public async Task DeleteAsync(long id, string account)
    {
        var entity = await FindAsync(id);
        await _db.Ado.ExecuteCommandAsync($"DROP VIEW IF EXISTS {ViewName(entity.Code)}");
        await _db.Updateable<SysDbView>()
            .SetColumns(x => new SysDbView { IsDeleted = true, UpdateBy = account, UpdateTime = DateTime.Now })
            .Where(x => x.Id == id && !x.IsDeleted)
            .ExecuteCommandAsync();
    }

    /// <summary>
    /// 预览（DbViewService.PreviewAsync）
    /// </summary>
    public async Task<DbViewPreviewDto> PreviewAsync(long id)
    {
        var entity = await FindAsync(id);
        var viewName = ViewName(entity.Code);
        var dataTable = _db.Ado.GetDataTable($"SELECT * FROM {viewName} LIMIT 100");
        var columns = dataTable.Columns.Cast<DataColumn>().Select(x => x.ColumnName).ToList();
        var rows = new List<Dictionary<string, object?>>();
        foreach (DataRow row in dataTable.Rows)
        {
            var item = new Dictionary<string, object?>();
            foreach (DataColumn column in dataTable.Columns) item[column.ColumnName] = row[column] == DBNull.Value ? null : row[column];
            rows.Add(item);
        }

        return new DbViewPreviewDto { Id = entity.Id, ViewName = viewName, Columns = columns, Rows = rows, ReturnedCount = rows.Count };
    }

    /// <summary>
    /// 查找（DbViewService.FindAsync）
    /// </summary>
    private async Task<SysDbView> FindAsync(long id)
        => await _db.Queryable<SysDbView>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync()
            ?? throw new BusinessException("数据库视图不存在", 404);

    /// <summary>
    /// 视图名称（DbViewService.ViewName）
    /// </summary>
    private static string ViewName(string code) => $"view_{code}";

    /// <summary>
    /// 规范化 SQL（DbViewService.NormalizeSql）
    /// </summary>
    private static string NormalizeSql(string sql)
    {
        var text = (sql ?? string.Empty).Trim();
        while (text.EndsWith(';')) text = text[..^1].TrimEnd();
        if (text.Length == 0) throw new BusinessException("查询 SQL 不能为空");
        if (text.Contains(';') || text.Contains("--") || text.Contains("/*")) throw new BusinessException("视图 SQL 不允许包含多语句或注释");
        if (!Regex.IsMatch(text, @"^(select|with)\b", RegexOptions.IgnoreCase)) throw new BusinessException("视图 SQL 仅支持 SELECT 查询");
        if (ForbiddenKeywordRegex.IsMatch(text)) throw new BusinessException("视图 SQL 包含不允许的关键字");
        return text;
    }

    /// <summary>
    /// 转换为 DTO（DbViewService.ToDto）
    /// </summary>
    private static DbViewDto ToDto(SysDbView x) => new()
    {
        Id = x.Id,
        Name = x.Name,
        Code = x.Code,
        SqlDefinition = x.SqlDefinition,
        Description = x.Description,
        Status = x.Status,
        CreateBy = x.CreateBy,
        CreateTime = x.CreateTime,
        UpdateTime = x.UpdateTime
    };
}
