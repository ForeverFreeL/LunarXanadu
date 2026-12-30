// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/Monitor/LogArchiveService.cs
// 主要职责：负责将超过保留时间窗口的登录日志、操作日志导出为 JSON 归档文件，
//           维护 sys_log_archive 归档记录并在事务中清理已归档的原始日志；
//           同时提供归档记录分页查询与归档文件下载路径解析，并对归档目录做路径边界校验。
// ------------------------------------------------------------
using System.Text;
using System.Text.Json;
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Framework.Monitor;

/// <summary>
/// 日志归档应用服务：按“早于指定天数”的时间窗口批量导出登录日志或操作日志为 JSON 文件，
/// 将归档文件元数据保存到 sys_log_archive，并在同一数据库事务中删除已归档的原始日志；
/// 同时提供归档记录分页查询、归档文件下载路径解析，以及归档目录的路径越界校验。
/// </summary>
public class LogArchiveService
{
    /// <summary>归档 JSON 序列化配置：采用 Web 命名风格并缩进输出，便于人工查阅与后续导入。</summary>
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    /// <summary>SqlSugar 数据库客户端，用于读写登录日志、操作日志及归档记录。</summary>
    private readonly ISqlSugarClient _db;

    /// <summary>日志归档配置，OutputPath 指定归档文件输出目录，未配置时回落到程序目录下的 Data/archives。</summary>
    private readonly LogArchiveSettings _settings;

    /// <summary>
    /// 注入数据库客户端与归档配置；构造阶段不访问磁盘，归档目录在首次归档时创建。
    /// </summary>
    public LogArchiveService(ISqlSugarClient db, LogArchiveSettings settings)
    {
        _db = db;
        _settings = settings;
    }

    /// <summary>
    /// 分页查询未删除的日志归档记录：支持按日志类型（login/operation）精确筛选，
    /// 以及按归档文件名或创建人关键字模糊搜索，结果按主键倒序返回并映射为 DTO。
    /// </summary>
    /// <param name="query">分页、日志类型与关键字查询条件。</param>
    /// <returns>当前页归档记录及总条数。</returns>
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
    /// 将超过保留时间窗口的指定类型日志归档为 JSON 文件：校验日志类型仅允许 login 或 operation，
    /// 将 BeforeDays 限制在 0 至 3650 天内并计算截止时间 cutoff；按主键顺序读取截止时间之前的
    /// 登录日志或操作日志，序列化后写入归档目录下带时间戳与随机后缀的 .json 文件；
    /// 随后写入 sys_log_archive 记录，并在同一事务中删除已归档的原始日志。
    /// 没有可归档数据时抛出业务异常；写文件或事务失败时会清理半成品归档文件。
    /// </summary>
    /// <param name="request">归档请求，包含日志类型与“归档多少天之前”的窗口天数。</param>
    /// <param name="account">执行归档操作的操作人账号，记录到归档创建人字段。</param>
    /// <param name="cancellationToken">写入归档文件时使用的取消令牌。</param>
    /// <returns>新建日志归档记录的 DTO。</returns>
    public async Task<LogArchiveDto> ArchiveAsync(ArchiveLogsRequest request, string account, CancellationToken cancellationToken = default)
    {
        // 统一去除空白并转小写，仅接受 login 与 operation 两种受支持的日志类型。
        var logType = (request.LogType ?? string.Empty).Trim().ToLowerInvariant();
        if (logType is not ("login" or "operation"))
        {
            throw new BusinessException("日志类型仅支持 login 或 operation");
        }

        // 计算归档时间窗口：仅归档早于 N 天前的日志，窗口天数限制在 0~3650 天防止异常参数。
        var cutoff = DateTime.Now.AddDays(-Math.Clamp(request.BeforeDays, 0, 3650));
        // 未配置归档目录时默认放在程序目录下的 Data/archives，确保部署后可直接使用。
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
            // 登录日志以 LoginTime 判定归档窗口，按主键升序导出以便归档内容顺序稳定。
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
            // 操作日志以 CreateTime 判定归档窗口，同样按主键升序导出。
            var list = await _db.Queryable<SysOperationLog>()
                .Where(x => x.CreateTime < cutoff)
                .OrderBy(x => x.Id)
                .ToListAsync();
            records = list;
            recordCount = list.Count;
            minTime = list.Count > 0 ? list.Min(x => x.CreateTime) : null;
            maxTime = list.Count > 0 ? list.Max(x => x.CreateTime) : null;
        }

        // 没有过期日志时不生成空归档文件，直接提示调用方无数据可归档。
        if (recordCount == 0)
        {
            throw new BusinessException("没有符合条件的日志可归档");
        }

        var now = DateTime.Now;
        // 归档文件名包含日志类型、归档时间与随机后缀，避免同名覆盖并便于识别。
        var fileName = $"{logType}_{now:yyyyMMddHHmmss}_{Guid.NewGuid().ToString("N")[..6]}.json";
        var fullPath = Path.GetFullPath(Path.Combine(directory, fileName));
        var directoryFull = Path.GetFullPath(directory);
        // 确认生成的归档路径位于归档目录内，防止路径拼接越界写入。
        if (!fullPath.StartsWith(directoryFull, StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessException("归档路径不合法");
        }

        var json = JsonSerializer.Serialize(records, JsonOptions);
        // 先把归档内容落盘为 UTF-8 JSON 文件，再进入数据库事务，确保删除原始日志前归档文件已经生成。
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

        // 归档记录写入与原始日志删除放在同一事务中，任一失败则回滚数据库变更并清理已写归档文件。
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
                // 清理临时归档文件失败不覆盖原始异常，避免掩盖事务失败原因。
            }

            throw;
        }

        return ToDto(entity);
    }

    /// <summary>
    /// 解析指定归档的下载信息：查询未删除的归档记录，重新规范化文件路径并校验其位于归档根目录内，
    /// 同时要求物理归档文件仍然存在；记录不存在或文件缺失时抛出 404 业务异常。
    /// </summary>
    /// <param name="id">归档记录主键。</param>
    /// <returns>归档文件的绝对路径与展示用文件名。</returns>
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
        // 计算归档根目录的规范化路径，用于防止数据库中的 FilePath 指向目录外文件。
        var root = Path.GetFullPath(string.IsNullOrWhiteSpace(_settings.OutputPath)
            ? Path.Combine(AppContext.BaseDirectory, "Data", "archives")
            : _settings.OutputPath);
        // 只有路径位于归档目录内且文件实际存在时才允许下载。
        if (!fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !File.Exists(fullPath))
        {
            throw new BusinessException("归档文件不存在或已被清理", 404);
        }

        return (fullPath, entity.FileName);
    }

    /// <summary>
    /// 将日志归档实体映射为对外 DTO，仅返回归档元数据而不暴露服务器物理路径。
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
