// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/Monitor/BackupService.cs
// 主要职责：负责 SQLite 数据库的在线备份、备份文件下载路径解析与从备份恢复，
//           并维护 sys_db_backup 备份记录；所有物理文件操作都会校验目标路径
//           必须位于配置的备份根目录内，防止路径穿越读写目录外文件。
// ------------------------------------------------------------
using Microsoft.Data.Sqlite;
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Framework.Monitor;

/// <summary>
/// 数据库备份应用服务：基于 SQLite 在线备份 API 将当前业务数据库复制为 .db3 备份文件，
/// 提供备份记录分页查询、下载路径获取、从指定备份恢复数据库以及软删除备份等能力。
/// 仅支持 SQLite 数据库，且所有磁盘读写都被限制在 <see cref="BackupSettings.OutputPath"/> 根目录内。
/// </summary>
public class BackupService
{
    /// <summary>SqlSugar 数据库客户端，用于维护备份记录并读取当前 SQLite 连接串。</summary>
    private readonly ISqlSugarClient _db;

    /// <summary>备份配置，其中 OutputPath 指定备份文件的存储根目录。</summary>
    private readonly BackupSettings _settings;

    /// <summary>
    /// 注入数据库客户端与备份配置；构造阶段不访问磁盘，备份目录在创建备份时按需创建。
    /// </summary>
    public BackupService(ISqlSugarClient db, BackupSettings settings)
    {
        _db = db;
        _settings = settings;
    }

    /// <summary>
    /// 按关键字分页查询未删除的数据库备份记录：关键字会同时匹配文件名、备注与创建人，
    /// 结果按主键倒序返回并映射为不包含服务器物理路径的 DTO。
    /// </summary>
    /// <param name="query">分页与关键字查询条件，页码和页大小由 Normalized 属性归一化。</param>
    /// <returns>当前页备份记录及总条数。</returns>
    public async Task<PageResult<DbBackupDto>> GetPageAsync(DbBackupQuery query)
    {
        var keyword = query.Keyword?.Trim();
        RefAsync<int> total = 0;
        var list = await _db.Queryable<SysDbBackup>()
            .Where(x => !x.IsDeleted)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x =>
                x.FileName.Contains(keyword!) ||
                (x.Remark != null && x.Remark.Contains(keyword!)) ||
                x.CreateBy.Contains(keyword!))
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);

        return new PageResult<DbBackupDto>
        {
            Items = list.Select(ToDto).ToList(),
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

    /// <summary>
    /// 为当前 SQLite 数据库创建一份完整备份：先确保备份根目录存在，并生成带时间戳与随机后缀的
    /// .db3 文件名、校验目标路径未越出根目录；随后写入 sys_db_backup 记录，再通过 SQLite 在线备份 API
    /// 将当前连接对应的数据库复制到目标文件，成功后把实际文件字节数回写到记录中。
    /// 若复制过程失败，会删除刚插入的记录并尽力清理残留文件，最后重新抛出原始异常。
    /// </summary>
    /// <param name="request">创建备份请求，仅使用其中的可选备注信息。</param>
    /// <param name="account">执行备份操作的操作人账号，记录到创建人字段。</param>
    /// <returns>新建备份记录的 DTO。</returns>
    public async Task<DbBackupDto> CreateAsync(CreateDbBackupRequest request, string account)
    {
        // 备份依赖 SQLite 的在线备份 API，非 SQLite 数据库直接拒绝。
        EnsureSqlite();
        var directory = GetRootDirectory();
        Directory.CreateDirectory(directory);
        var now = DateTime.Now;
        // 时间戳保证可读性，6 位随机串降低同一秒内并发备份时文件名碰撞的概率。
        var fileName = $"lunarxanadu_{now:yyyyMMddHHmmss}_{Guid.NewGuid().ToString("N")[..6]}.db3";
        var fullPath = Path.GetFullPath(Path.Combine(directory, fileName));
        // 确认拼接后的备份路径仍位于配置根目录下，防止目录穿越写入越界位置。
        EnsureUnderRoot(fullPath, directory);

        var entity = new SysDbBackup
        {
            FileName = fileName,
            FilePath = fullPath,
            SizeBytes = 0,
            Remark = string.IsNullOrWhiteSpace(request.Remark) ? null : request.Remark.Trim(),
            CreateBy = account,
            CreateTime = now
        };
        entity.Id = await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();

        try
        {
            var connectionString = _db.CurrentConnectionConfig.ConnectionString;
            // 源库使用当前业务连接串，目标库以独立非连接池连接创建，避免池化连接占用备份文件。
            await using var source = new SqliteConnection(connectionString);
            await using var target = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = fullPath,
                Mode = SqliteOpenMode.ReadWriteCreate,
                Pooling = false
            }.ToString());
            await source.OpenAsync();
            await target.OpenAsync();
            // SQLite 在线备份会复制一致性数据库快照，可在业务运行期间安全执行。
            source.BackupDatabase(target);
        }
        catch
        {
            // 物理备份失败时回滚刚插入的记录，避免留下指向不存在文件的元数据。
            await _db.Deleteable<SysDbBackup>().Where(x => x.Id == entity.Id).ExecuteCommandAsync();
            try
            {
                if (File.Exists(fullPath))
                {
                    File.Delete(fullPath);
                }
            }
            catch
            {
                // 删除半成品备份文件失败时仅忽略清理错误，确保原始备份异常向上抛出。
            }

            throw;
        }

        entity.SizeBytes = new FileInfo(fullPath).Length;
        await _db.Updateable(entity).ExecuteCommandAsync();
        return ToDto(entity);
    }

    /// <summary>
    /// 解析指定备份的下载信息：校验备份记录存在且未删除，重新规范化文件路径并确认其位于
    /// 备份根目录内，同时要求物理文件仍然存在；记录或文件缺失时抛出 404 业务异常。
    /// 仅返回路径与文件名，不直接读取文件内容，由调用方完成流式下载。
    /// </summary>
    /// <param name="id">备份记录主键。</param>
    /// <returns>备份文件的绝对路径与展示用文件名。</returns>
    public async Task<(string FilePath, string FileName)> GetDownloadAsync(long id)
    {
        var entity = await FindAsync(id);
        var fullPath = Path.GetFullPath(entity.FilePath);
        // 对数据库中的 FilePath 再次做根目录校验，防止被篡改的记录指向目录外文件。
        EnsureUnderRoot(fullPath, GetRootDirectory());
        if (!File.Exists(fullPath))
        {
            throw new BusinessException("备份文件不存在或已被清理", 404);
        }

        return (fullPath, entity.FileName);
    }

    /// <summary>
    /// 使用指定备份恢复当前 SQLite 数据库：校验当前数据库类型与备份路径合法性后，
    /// 以只读、非连接池连接打开备份文件作为源库，再通过 SQLite 在线备份 API 将备份内容
    /// 覆盖回写当前业务数据库连接对应的目标库；恢复操作不会修改 sys_db_backup 记录。
    /// </summary>
    /// <param name="id">要用于恢复的备份记录主键。</param>
    public async Task RestoreAsync(long id)
    {
        // 仅 SQLite 支持在线备份恢复，避免误操作其他数据库类型。
        EnsureSqlite();
        var entity = await FindAsync(id);
        var backupPath = Path.GetFullPath(entity.FilePath);
        // 恢复源文件必须位于受控备份根目录内，防止读取任意服务器文件覆盖数据库。
        EnsureUnderRoot(backupPath, GetRootDirectory());
        if (!File.Exists(backupPath))
        {
            throw new BusinessException("备份文件不存在或已被清理", 404);
        }

        var connectionString = _db.CurrentConnectionConfig.ConnectionString;
        // 备份源以只读方式打开，确保恢复过程不会反向修改备份文件。
        await using var source = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = backupPath,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false
        }.ToString());
        await using var target = new SqliteConnection(connectionString);
        await source.OpenAsync();
        await target.OpenAsync();
        // 将备份快照反向复制到当前数据库连接对应的目标库。
        source.BackupDatabase(target);
    }

    /// <summary>
    /// 软删除指定备份记录：将记录的 IsDeleted 置为 true 并更新修改时间，随后尽力删除磁盘上的
    /// 物理备份文件；物理文件清理前会做根目录校验，且文件删除失败不会回滚软删除状态。
    /// </summary>
    /// <param name="id">要删除的备份记录主键。</param>
    public async Task DeleteAsync(long id)
    {
        var entity = await FindAsync(id);
        if (!DeleteModeContext.UseSoftDelete)
        {
            await _db.Deleteable<SysDbBackup>().Where(x => x.Id == id).ExecuteCommandAsync();
        }
        else
        {
            await _db.Updateable<SysDbBackup>()
                .SetColumns(x => new SysDbBackup
                {
                    IsDeleted = true,
                    UpdateTime = DateTime.Now
                })
                .Where(x => x.Id == id && !x.IsDeleted)
                .ExecuteCommandAsync();
        }
        try
        {
            var fullPath = Path.GetFullPath(entity.FilePath);
            // 删除物理文件前同样校验路径边界，避免误删备份目录之外的任意文件。
            EnsureUnderRoot(fullPath, GetRootDirectory());
            if (File.Exists(fullPath))
            {
                File.Delete(fullPath);
            }
        }
        catch
        {
            // 物理文件清理失败不影响记录软删除，避免因磁盘问题阻断业务删除。
        }
    }

    /// <summary>
    /// 按主键查询未删除的备份记录；记录不存在或已被软删除时抛出 404 业务异常。
    /// </summary>
    /// <param name="id">备份记录主键。</param>
    /// <returns>有效的备份实体。</returns>
    private async Task<SysDbBackup> FindAsync(long id)
    {
        var entity = await _db.Queryable<SysDbBackup>()
            .Where(x => x.Id == id && !x.IsDeleted)
            .FirstAsync();
        if (entity is null)
        {
            throw new BusinessException("备份记录不存在或已删除", 404);
        }

        return entity;
    }

    /// <summary>
    /// 校验当前数据库连接是否为 SQLite；备份与恢复依赖 SQLite 在线备份 API，
    /// 其他数据库类型会直接抛出业务异常。
    /// </summary>
    private void EnsureSqlite()
    {
        if (_db.CurrentConnectionConfig.DbType != DbType.Sqlite)
        {
            throw new BusinessException("当前数据库备份恢复仅支持 SQLite");
        }
    }

    /// <summary>
    /// 获取备份配置 OutputPath 的规范化绝对路径，作为备份文件读写的安全根目录。
    /// </summary>
    private string GetRootDirectory() => Path.GetFullPath(_settings.OutputPath);

    /// <summary>
    /// 校验目标文件的绝对路径必须位于备份根目录内部：为根路径补齐结尾目录分隔符后做
    /// 忽略大小写的前缀匹配，若不满足则抛出业务异常，用于防御路径穿越。
    /// </summary>
    /// <param name="fullPath">已经过 Path.GetFullPath 规范化的目标文件路径。</param>
    /// <param name="root">已经过 Path.GetFullPath 规范化的备份根目录。</param>
    private static void EnsureUnderRoot(string fullPath, string root)
    {
        // 补上结尾分隔符后再比较，避免 /backups 误匹配 /backups-other 这类同前缀目录。
        var rootPrefix = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessException("非法备份路径");
        }
    }

    /// <summary>
    /// 将备份实体映射为对外 DTO，仅暴露文件元数据，不包含服务器物理路径等敏感信息。
    /// </summary>
    private static DbBackupDto ToDto(SysDbBackup x) => new()
    {
        Id = x.Id,
        FileName = x.FileName,
        SizeBytes = x.SizeBytes,
        Remark = x.Remark,
        CreateBy = x.CreateBy,
        CreateTime = x.CreateTime
    };
}
