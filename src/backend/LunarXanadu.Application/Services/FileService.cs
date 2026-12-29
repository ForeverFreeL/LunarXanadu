using Microsoft.Extensions.Logging;
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

public sealed record FileDownloadInfo(string FilePath, string ContentType, string DownloadName);

public class FileService
{
    private readonly ISqlSugarClient _db;
    private readonly FileStorageSettings _settings;
    private readonly ILogger<FileService> _logger;

    public FileService(ISqlSugarClient db, FileStorageSettings settings, ILogger<FileService> logger)
    {
        _db = db;
        _settings = settings;
        _logger = logger;
    }

    public async Task<PageResult<FileDto>> GetPageAsync(FileQuery query)
    {
        var keyword = query.Keyword?.Trim();
        var extension = query.Extension?.Trim().ToLowerInvariant();
        RefAsync<int> total = 0;

        var list = await _db.Queryable<SysFile>()
            .Where(x => !x.IsDeleted)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x => x.OriginalName.Contains(keyword!))
            .WhereIF(!string.IsNullOrWhiteSpace(extension), x => x.Extension == extension)
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);

        return new PageResult<FileDto>
        {
            Items = list.Select(ToDto).ToList(),
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

    public async Task<FileDto> UploadAsync(Stream stream, string fileName, string? contentType, long length, string currentAccount)
    {
        if (length <= 0)
        {
            throw new BusinessException("文件不能为空");
        }

        var maxBytes = Math.Max(1, _settings.MaxSizeMb) * 1024L * 1024L;
        if (length > maxBytes)
        {
            throw new BusinessException($"文件大小不能超过 {_settings.MaxSizeMb} MB");
        }

        var originalName = Path.GetFileName(fileName ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(originalName))
        {
            throw new BusinessException("文件名不能为空");
        }

        if (originalName.Length > 240)
        {
            originalName = originalName[..240];
        }

        var extension = Path.GetExtension(originalName).ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(extension))
        {
            throw new BusinessException("文件必须包含扩展名");
        }

        var allowed = _settings.AllowedExtensions
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim().ToLowerInvariant())
            .ToHashSet();
        if (!allowed.Contains(extension))
        {
            throw new BusinessException("不支持的文件类型");
        }

        var storedName = Guid.NewGuid().ToString("N") + extension;
        var relativeDir = DateTime.Now.ToString("yyyyMM");
        var root = Path.GetFullPath(_settings.RootPath);
        var fullPath = Path.GetFullPath(Path.Combine(root, relativeDir, storedName));
        EnsureUnderRoot(fullPath, root);

        var directory = Path.GetDirectoryName(fullPath)!;
        Directory.CreateDirectory(directory);

        try
        {
            await using var fileStream = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
            await stream.CopyToAsync(fileStream);
        }
        catch
        {
            TryDeleteFile(fullPath);
            throw;
        }

        var entity = new SysFile
        {
            OriginalName = originalName,
            StoredName = storedName,
            Extension = extension,
            Size = length,
            ContentType = string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType,
            StoragePath = $"{relativeDir}/{storedName}",
            Url = string.Empty,
            Provider = "local",
            CreateBy = currentAccount,
            CreateTime = DateTime.Now
        };

        try
        {
            entity.Id = await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
            entity.Url = $"/api/system/files/{entity.Id}/download";
            await _db.Updateable(entity).ExecuteCommandAsync();
        }
        catch
        {
            TryDeleteFile(fullPath);
            throw;
        }

        return ToDto(entity);
    }

    public async Task<FileDownloadInfo> GetDownloadAsync(long id)
    {
        var entity = await GetEntityAsync(id);
        var root = Path.GetFullPath(_settings.RootPath);
        var fullPath = Path.GetFullPath(Path.Combine(root, entity.StoragePath.Replace('/', Path.DirectorySeparatorChar)));
        EnsureUnderRoot(fullPath, root);

        if (!File.Exists(fullPath))
        {
            throw new BusinessException("文件不存在或已被删除", 404);
        }

        return new FileDownloadInfo(
            fullPath,
            string.IsNullOrWhiteSpace(entity.ContentType) ? "application/octet-stream" : entity.ContentType,
            entity.OriginalName);
    }

    public async Task DeleteAsync(long id, string currentAccount)
    {
        var entity = await GetEntityAsync(id);
        var root = Path.GetFullPath(_settings.RootPath);
        var fullPath = Path.GetFullPath(Path.Combine(root, entity.StoragePath.Replace('/', Path.DirectorySeparatorChar)));
        EnsureUnderRoot(fullPath, root);

        entity.IsDeleted = true;
        entity.UpdateBy = currentAccount;
        entity.UpdateTime = DateTime.Now;
        await _db.Updateable(entity).ExecuteCommandAsync();

        TryDeleteFile(fullPath);
    }

    private async Task<SysFile> GetEntityAsync(long id)
    {
        var entity = await _db.Queryable<SysFile>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync();
        if (entity is null)
        {
            throw new BusinessException("文件不存在", 404);
        }

        return entity;
    }

    private static void EnsureUnderRoot(string fullPath, string root)
    {
        var rootPrefix = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessException("非法文件路径");
        }
    }

    private void TryDeleteFile(string fullPath)
    {
        try
        {
            if (File.Exists(fullPath))
            {
                File.Delete(fullPath);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "删除物理文件失败: {Path}", fullPath);
        }
    }

    private static FileDto ToDto(SysFile entity) => new()
    {
        Id = entity.Id,
        OriginalName = entity.OriginalName,
        Extension = entity.Extension,
        Size = entity.Size,
        ContentType = entity.ContentType,
        Url = entity.Url,
        Provider = entity.Provider,
        CreateBy = entity.CreateBy,
        CreateTime = entity.CreateTime
    };
}
