// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Modules/Tools/DbViewService.cs（数据库视图应用服务）
// 主要职责：维护受控数据库视图元数据（名称、编码、只读 SQL 定义、描述、状态），
// 将 SQL 定义同步创建/替换/删除为名为 view_{code} 的物理数据库视图，并提供最多 100 行的预览查询。
// ------------------------------------------------------------
using System.Data;
using System.Text.RegularExpressions;
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Modules.Tools;

/// <summary>
/// 数据库视图应用服务：负责视图元数据的分页、详情、新增、更新、逻辑删除与数据预览，
/// 并在保存时同步维护数据库中的物理视图 view_{code}。
/// 由于视图 SQL 来自管理端输入，所有写入数据库前都会经过只读白名单校验，仅允许单条
/// SELECT 或 WITH 查询，拒绝多语句、SQL 注释及写操作/管理类关键字。
/// </summary>
public class DbViewService
{
    /// <summary>
    /// 危险 SQL 关键字黑名单正则：以单词边界匹配 insert、update、delete、drop、alter、create、
    /// attach、detach、pragma、vacuum、reindex、replace、trigger 等写操作或数据库管理命令，
    /// 用于在视图定义阶段拦截非只读语句（忽略大小写）。
    /// </summary>
    private static readonly Regex ForbiddenKeywordRegex = new(@"\b(insert|update|delete|drop|alter|create|attach|detach|pragma|vacuum|reindex|replace|trigger)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    /// <summary>
    /// SqlSugar 数据库客户端：负责 sys_db_view 元数据读写，以及执行物理视图的 DROP/CREATE 与预览查询。
    /// </summary>
    private readonly ISqlSugarClient _db;

    /// <summary>
    /// 构造函数：注入数据库客户端，供视图元数据持久化、物理视图同步和预览查询使用。
    /// </summary>
    public DbViewService(ISqlSugarClient db) => _db = db;

    /// <summary>
    /// 分页查询未删除的数据库视图元数据，支持按状态精确筛选，并用关键字模糊匹配视图名称、编码或描述；
    /// 结果按主键倒序返回为视图 DTO 分页对象。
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
    /// 按主键查询未删除的数据库视图元数据并转为 DTO；视图不存在或已逻辑删除时抛出 404 业务异常。
    /// </summary>
    public async Task<DbViewDto> GetAsync(long id) => ToDto(await FindAsync(id));

    /// <summary>
    /// 新建数据库视图：编码统一转小写并检查未删除记录中的唯一性，经只读安全校验后规范化 SQL，
    /// 先删除同名物理视图 view_{code} 再按该 SQL 创建数据库视图，最后保存元数据并返回主键。
    /// 若元数据入库失败，会补偿删除刚创建的物理视图后再抛出异常，避免残留无主视图。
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
            // 元数据落库失败时清理已创建的物理视图，避免数据库对象与元数据表不一致。
            await _db.Ado.ExecuteCommandAsync($"DROP VIEW IF EXISTS {viewName}");
            throw;
        }
    }

    /// <summary>
    /// 更新数据库视图：加载现有元数据并校验新编码在未删除记录中唯一（排除自身），
    /// 经 SQL 安全校验后先删除旧编码对应的物理视图；若编码变更还会清理新编码可能残留的视图，
    /// 再按新 SQL 创建 view_{code} 并更新元数据及修改审计字段。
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
        // 编码变更时清理目标编码下可能残留的同名视图，避免 CREATE VIEW 冲突。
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
    /// 删除数据库视图：先按编码删除数据库中的物理视图 view_{code}，
    /// 再将元数据记录逻辑删除并写入删除操作人和时间；元数据不存在时返回 404 业务异常。
    /// </summary>
    public async Task DeleteAsync(long id, string account)
    {
        var entity = await FindAsync(id);
        await _db.Ado.ExecuteCommandAsync($"DROP VIEW IF EXISTS {ViewName(entity.Code)}");
        if (!DeleteModeContext.UseSoftDelete)
        {
            await _db.Deleteable<SysDbView>().Where(x => x.Id == id).ExecuteCommandAsync();
            return;
        }
        await _db.Updateable<SysDbView>()
            .SetColumns(x => new SysDbView { IsDeleted = true, UpdateBy = account, UpdateTime = DateTime.Now })
            .Where(x => x.Id == id && !x.IsDeleted)
            .ExecuteCommandAsync();
    }

    /// <summary>
    /// 预览指定数据库视图的数据：对物理视图 view_{code} 执行最多返回 100 行的 SELECT * 查询，
    /// 将列名、按列名组织的行数据（数据库空值转为 null）以及实际返回行数封装为预览结果。
    /// </summary>
    public async Task<DbViewPreviewDto> PreviewAsync(long id)
    {
        var entity = await FindAsync(id);
        var viewName = ViewName(entity.Code);
        // 仅预览前 100 行，避免无界查询拖垮数据库或接口响应。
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
    /// 按主键查找未删除的数据库视图元数据；不存在或已逻辑删除时抛出 404 业务异常。
    /// </summary>
    private async Task<SysDbView> FindAsync(long id)
        => await _db.Queryable<SysDbView>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync()
            ?? throw new BusinessException("数据库视图不存在", 404);

    /// <summary>
    /// 根据视图编码生成物理视图名称，统一使用 view_ 前缀以隔离业务表并便于识别生成对象。
    /// </summary>
    private static string ViewName(string code) => $"view_{code}";

    /// <summary>
    /// 规范化并校验视图 SQL 定义：去除首尾空白和末尾分号，拒绝空 SQL、包含分号的多语句、
    /// 单行/多行注释，要求语句以 SELECT 或 WITH 开头，并拦截写操作及管理类关键字，
    /// 通过后返回可直接拼接到 CREATE VIEW 的只读查询 SQL。
    /// </summary>
    private static string NormalizeSql(string sql)
    {
        var text = (sql ?? string.Empty).Trim();
        // 先剥离末尾分号，兼容用户习惯输入的语句结束符；随后仍包含分号则说明存在多语句拼接。
        while (text.EndsWith(';')) text = text[..^1].TrimEnd();
        if (text.Length == 0) throw new BusinessException("查询 SQL 不能为空");
        // 注释可能掩盖后续恶意语句或绕过关键字检查，因此一律禁止。
        if (text.Contains(';') || text.Contains("--") || text.Contains("/*")) throw new BusinessException("视图 SQL 不允许包含多语句或注释");
        if (!Regex.IsMatch(text, @"^(select|with)\b", RegexOptions.IgnoreCase)) throw new BusinessException("视图 SQL 仅支持 SELECT 查询");
        if (ForbiddenKeywordRegex.IsMatch(text)) throw new BusinessException("视图 SQL 包含不允许的关键字");
        return text;
    }

    /// <summary>
    /// 将数据库视图实体映射为外部 DTO，包含元数据、SQL 定义及创建/更新时间。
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
