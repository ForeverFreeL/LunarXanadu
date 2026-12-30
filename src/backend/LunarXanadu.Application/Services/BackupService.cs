// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/BackupService.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using Microsoft.Data.Sqlite;
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

/// <summary>
/// BackupService：应用服务/处理器（src/backend/LunarXanadu.Application/Services/BackupService.cs）
/// </summary>
public class BackupService
{
    private readonly ISqlSugarClient _db;
    private readonly BackupSettings _settings;

    /// <summary>
    /// 构造函数：初始化 BackupService 实例及其依赖
    /// </summary>
    public BackupService(ISqlSugarClient db, BackupSettings settings)
    {
        _db = db;
        _settings = settings;
    }

    /// <summary>
    /// 分页查询（BackupService.GetPageAsync）
    /// </summary>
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
    /// 创建（BackupService.CreateAsync）
    /// </summary>
    public async Task<DbBackupDto> CreateAsync(CreateDbBackupRequest request, string account)
    {
        EnsureSqlite();
        var directory = GetRootDirectory();
        Directory.CreateDirectory(directory);
        var now = DateTime.Now;
        var fileName = $"lunarxanadu_{now:yyyyMMddHHmmss}_{Guid.NewGuid().ToString("N")[..6]}.db3";
        var fullPath = Path.GetFullPath(Path.Combine(directory, fileName));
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
            await using var source = new SqliteConnection(connectionString);
            await using var target = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = fullPath,
                Mode = SqliteOpenMode.ReadWriteCreate,
                Pooling = false
            }.ToString());
            await source.OpenAsync();
            await target.OpenAsync();
            source.BackupDatabase(target);
        }
        catch
        {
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
                // 清理失败文件不影响原始异常。
            }

            throw;
        }

        entity.SizeBytes = new FileInfo(fullPath).Length;
        await _db.Updateable(entity).ExecuteCommandAsync();
        return ToDto(entity);
    }

    public async Task<(string FilePath, string FileName)> GetDownloadAsync(long id)
    {
        var entity = await FindAsync(id);
        var fullPath = Path.GetFullPath(entity.FilePath);
        EnsureUnderRoot(fullPath, GetRootDirectory());
        if (!File.Exists(fullPath))
        {
            throw new BusinessException("备份文件不存在或已被清理", 404);
        }

        return (fullPath, entity.FileName);
    }

    /// <summary>
    /// 处理 RestoreAsync 相关业务逻辑（BackupService.RestoreAsync）
    /// </summary>
    public async Task RestoreAsync(long id)
    {
        EnsureSqlite();
        var entity = await FindAsync(id);
        var backupPath = Path.GetFullPath(entity.FilePath);
        EnsureUnderRoot(backupPath, GetRootDirectory());
        if (!File.Exists(backupPath))
        {
            throw new BusinessException("备份文件不存在或已被清理", 404);
        }

        var connectionString = _db.CurrentConnectionConfig.ConnectionString;
        await using var source = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = backupPath,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false
        }.ToString());
        await using var target = new SqliteConnection(connectionString);
        await source.OpenAsync();
        await target.OpenAsync();
        source.BackupDatabase(target);
    }

    /// <summary>
    /// 删除（BackupService.DeleteAsync）
    /// </summary>
    public async Task DeleteAsync(long id)
    {
        var entity = await FindAsync(id);
        await _db.Updateable<SysDbBackup>()
            .SetColumns(x => new SysDbBackup
            {
                IsDeleted = true,
                UpdateTime = DateTime.Now
            })
            .Where(x => x.Id == id && !x.IsDeleted)
            .ExecuteCommandAsync();
        try
        {
            var fullPath = Path.GetFullPath(entity.FilePath);
            EnsureUnderRoot(fullPath, GetRootDirectory());
            if (File.Exists(fullPath))
            {
                File.Delete(fullPath);
            }
        }
        catch
        {
            // 物理文件清理失败不影响记录软删除。
        }
    }

    /// <summary>
    /// 查找（BackupService.FindAsync）
    /// </summary>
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
    /// 确保 Sqlite（BackupService.EnsureSqlite）
    /// </summary>
    private void EnsureSqlite()
    {
        if (_db.CurrentConnectionConfig.DbType != DbType.Sqlite)
        {
            throw new BusinessException("当前数据库备份恢复仅支持 SQLite");
        }
    }

    /// <summary>
    /// 获取根 Directory（BackupService.GetRootDirectory）
    /// </summary>
    private string GetRootDirectory() => Path.GetFullPath(_settings.OutputPath);

    /// <summary>
    /// 确保 Under 根（BackupService.EnsureUnderRoot）
    /// </summary>
    private static void EnsureUnderRoot(string fullPath, string root)
    {
        var rootPrefix = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessException("非法备份路径");
        }
    }

    /// <summary>
    /// 转换为 DTO（BackupService.ToDto）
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
