// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/LogArchiveService.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.Text;
using System.Text.Json;
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

/// <summary>
/// LogArchiveService：应用服务/处理器（src/backend/LunarXanadu.Application/Services/LogArchiveService.cs）
/// </summary>
public class LogArchiveService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly ISqlSugarClient _db;
    private readonly LogArchiveSettings _settings;

    /// <summary>
    /// 构造函数：初始化 LogArchiveService 实例及其依赖
    /// </summary>
    public LogArchiveService(ISqlSugarClient db, LogArchiveSettings settings)
    {
        _db = db;
        _settings = settings;
    }

    /// <summary>
    /// 分页查询（LogArchiveService.GetPageAsync）
    /// </summary>
    public async Task<PageResult<LogArchiveDto>> GetPageAsync(LogArchiveQuery query)
    {
        var keyword = query.Keyword?.Trim();
        var logType = query.LogType?.Trim();
        RefAsync<int> total = 0;
        var list = await _db.Queryable<SysLogArchive>()
            .Where(x => !x.IsDeleted)
            .WhereIF(!string.IsNullOrWhiteSpace(logType), x => x.LogType == logType)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x =>
                x.FileName.Contains(keyword!) || x.CreateBy.Contains(keyword!))
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);

        return new PageResult<LogArchiveDto>
        {
            Items = list.Select(ToDto).ToList(),
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

    /// <summary>
    /// 处理 ArchiveAsync 相关业务逻辑（LogArchiveService.ArchiveAsync）
    /// </summary>
    public async Task<LogArchiveDto> ArchiveAsync(ArchiveLogsRequest request, string account, CancellationToken cancellationToken = default)
    {
        var logType = (request.LogType ?? string.Empty).Trim().ToLowerInvariant();
        if (logType is not ("login" or "operation"))
        {
            throw new BusinessException("日志类型仅支持 login 或 operation");
        }

        var cutoff = DateTime.Now.AddDays(-Math.Clamp(request.BeforeDays, 0, 3650));
        var directory = string.IsNullOrWhiteSpace(_settings.OutputPath)
            ? Path.Combine(AppContext.BaseDirectory, "Data", "archives")
            : _settings.OutputPath;
        Directory.CreateDirectory(directory);

        object records;
        int recordCount;
        DateTime? minTime;
        DateTime? maxTime;
        if (logType == "login")
        {
            var list = await _db.Queryable<SysLoginLog>()
                .Where(x => x.LoginTime < cutoff)
                .OrderBy(x => x.Id)
                .ToListAsync();
            records = list;
            recordCount = list.Count;
            minTime = list.Count > 0 ? list.Min(x => x.LoginTime) : null;
            maxTime = list.Count > 0 ? list.Max(x => x.LoginTime) : null;
        }
        else
        {
            var list = await _db.Queryable<SysOperationLog>()
                .Where(x => x.CreateTime < cutoff)
                .OrderBy(x => x.Id)
                .ToListAsync();
            records = list;
            recordCount = list.Count;
            minTime = list.Count > 0 ? list.Min(x => x.CreateTime) : null;
            maxTime = list.Count > 0 ? list.Max(x => x.CreateTime) : null;
        }

        if (recordCount == 0)
        {
            throw new BusinessException("没有符合条件的日志可归档");
        }

        var now = DateTime.Now;
        var fileName = $"{logType}_{now:yyyyMMddHHmmss}_{Guid.NewGuid().ToString("N")[..6]}.json";
        var fullPath = Path.GetFullPath(Path.Combine(directory, fileName));
        var directoryFull = Path.GetFullPath(directory);
        if (!fullPath.StartsWith(directoryFull, StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessException("归档路径不合法");
        }

        var json = JsonSerializer.Serialize(records, JsonOptions);
        await File.WriteAllTextAsync(fullPath, json, Encoding.UTF8, cancellationToken);

        var entity = new SysLogArchive
        {
            LogType = logType,
            FileName = fileName,
            FilePath = fullPath,
            RecordCount = recordCount,
            MinTime = minTime,
            MaxTime = maxTime,
            CreateBy = account,
            CreateTime = now
        };

        await _db.Ado.BeginTranAsync();
        try
        {
            entity.Id = await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
            if (logType == "login")
            {
                await _db.Deleteable<SysLoginLog>().Where(x => x.LoginTime < cutoff).ExecuteCommandAsync();
            }
            else
            {
                await _db.Deleteable<SysOperationLog>().Where(x => x.CreateTime < cutoff).ExecuteCommandAsync();
            }

            await _db.Ado.CommitTranAsync();
        }
        catch
        {
            await _db.Ado.RollbackTranAsync();
            try
            {
                if (File.Exists(fullPath))
                {
                    File.Delete(fullPath);
                }
            }
            catch
            {
                // 清理临时归档文件失败不覆盖原始异常。
            }

            throw;
        }

        return ToDto(entity);
    }

    public async Task<(string FilePath, string FileName)> GetDownloadAsync(long id)
    {
        var entity = await _db.Queryable<SysLogArchive>()
            .Where(x => x.Id == id && !x.IsDeleted)
            .FirstAsync();
        if (entity is null)
        {
            throw new BusinessException("归档记录不存在或已删除", 404);
        }

        var fullPath = Path.GetFullPath(entity.FilePath);
        var root = Path.GetFullPath(string.IsNullOrWhiteSpace(_settings.OutputPath)
            ? Path.Combine(AppContext.BaseDirectory, "Data", "archives")
            : _settings.OutputPath);
        if (!fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !File.Exists(fullPath))
        {
            throw new BusinessException("归档文件不存在或已被清理", 404);
        }

        return (fullPath, entity.FileName);
    }

    /// <summary>
    /// 转换为 DTO（LogArchiveService.ToDto）
    /// </summary>
    private static LogArchiveDto ToDto(SysLogArchive x) => new()
    {
        Id = x.Id,
        LogType = x.LogType,
        FileName = x.FileName,
        RecordCount = x.RecordCount,
        MinTime = x.MinTime,
        MaxTime = x.MaxTime,
        CreateBy = x.CreateBy,
        CreateTime = x.CreateTime
    };
}
