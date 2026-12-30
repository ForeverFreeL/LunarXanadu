// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/FileStorageProviders.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.Net.Http.Headers;
using Microsoft.Extensions.Logging;
using Minio;
using Minio.DataModel.Args;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Application.Services;

/// <summary>
/// LocalStorageProvider：应用服务/处理器（src/backend/LunarXanadu.Application/Services/FileStorageProviders.cs）
/// </summary>
public class LocalStorageProvider : IFileStorageProvider
{
    private readonly FileStorageSettings _settings;
    /// <summary>
    /// 构造函数：初始化 LocalStorageProvider 实例及其依赖
    /// </summary>
    public LocalStorageProvider(FileStorageSettings settings) => _settings = settings;
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    public string Name => "local";

    /// <summary>
    /// 保存（LocalStorageProvider.SaveAsync）
    /// </summary>
    public async Task SaveAsync(string storagePath, Stream stream, string contentType, long length, CancellationToken cancellationToken = default)
    {
        var root = Path.GetFullPath(_settings.RootPath);
        var fullPath = Path.GetFullPath(Path.Combine(root, storagePath.Replace('/', Path.DirectorySeparatorChar)));
        EnsureUnderRoot(fullPath, root);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        await using var output = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        await stream.CopyToAsync(output, cancellationToken);
    }

    /// <summary>
    /// 打开读取（LocalStorageProvider.OpenReadAsync）
    /// </summary>
    public Task<Stream> OpenReadAsync(string storagePath, CancellationToken cancellationToken = default)
    {
        var root = Path.GetFullPath(_settings.RootPath);
        var fullPath = Path.GetFullPath(Path.Combine(root, storagePath.Replace('/', Path.DirectorySeparatorChar)));
        EnsureUnderRoot(fullPath, root);
        if (!File.Exists(fullPath))
        {
            throw new BusinessException("文件不存在或已被删除", 404);
        }

        return Task.FromResult<Stream>(new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true));
    }

    /// <summary>
    /// 删除（LocalStorageProvider.DeleteAsync）
    /// </summary>
    public Task DeleteAsync(string storagePath, CancellationToken cancellationToken = default)
    {
        var root = Path.GetFullPath(_settings.RootPath);
        var fullPath = Path.GetFullPath(Path.Combine(root, storagePath.Replace('/', Path.DirectorySeparatorChar)));
        EnsureUnderRoot(fullPath, root);
        if (File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// 确保 Under 根（LocalStorageProvider.EnsureUnderRoot）
    /// </summary>
    private static void EnsureUnderRoot(string fullPath, string root)
    {
        var rootPrefix = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessException("非法文件路径");
        }
    }
}

/// <summary>
/// MinioStorageProvider：应用服务/处理器（src/backend/LunarXanadu.Application/Services/FileStorageProviders.cs）
/// </summary>
public class MinioStorageProvider : IFileStorageProvider
{
    private readonly FileStorageSettings _settings;
    private readonly IMinioClient _client;
    private readonly SemaphoreSlim _bucketLock = new(1, 1);
    private bool _bucketChecked;

    /// <summary>
    /// 构造函数：初始化 MinioStorageProvider 实例及其依赖
    /// </summary>
    public MinioStorageProvider(FileStorageSettings settings)
    {
        _settings = settings;
        _client = new MinioClient()
            .WithEndpoint(settings.MinioEndpoint)
            .WithCredentials(settings.MinioAccessKey, settings.MinioSecretKey)
            .WithSSL(settings.MinioUseSsl)
            .Build();
    }

    /// <summary>
    /// Name 属性：名称
    /// </summary>
    public string Name => string.IsNullOrWhiteSpace(_settings.Provider) ? "minio" : _settings.Provider.ToLowerInvariant();

    /// <summary>
    /// 保存（MinioStorageProvider.SaveAsync）
    /// </summary>
    public async Task SaveAsync(string storagePath, Stream stream, string contentType, long length, CancellationToken cancellationToken = default)
    {
        await EnsureBucketAsync(cancellationToken);
        if (stream.CanSeek)
        {
            stream.Position = 0;
        }

        var args = new PutObjectArgs()
            .WithBucket(_settings.MinioBucket)
            .WithObject(storagePath)
            .WithStreamData(stream)
            .WithObjectSize(length)
            .WithContentType(string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType);
        await _client.PutObjectAsync(args, cancellationToken);
    }

    /// <summary>
    /// 打开读取（MinioStorageProvider.OpenReadAsync）
    /// </summary>
    public async Task<Stream> OpenReadAsync(string storagePath, CancellationToken cancellationToken = default)
    {
        var memory = new MemoryStream();
        var args = new GetObjectArgs()
            .WithBucket(_settings.MinioBucket)
            .WithObject(storagePath)
            .WithCallbackStream((stream, ct) => stream.CopyToAsync(memory, ct));
        try
        {
            await _client.GetObjectAsync(args, cancellationToken);
        }
        catch (Exception ex)
        {
            throw new BusinessException($"读取对象存储文件失败：{ex.Message}", 404);
        }

        memory.Position = 0;
        return memory;
    }

    /// <summary>
    /// 删除（MinioStorageProvider.DeleteAsync）
    /// </summary>
    public async Task DeleteAsync(string storagePath, CancellationToken cancellationToken = default)
    {
        var args = new RemoveObjectArgs()
            .WithBucket(_settings.MinioBucket)
            .WithObject(storagePath);
        await _client.RemoveObjectAsync(args, cancellationToken);
    }

    /// <summary>
    /// 确保 Bucket（MinioStorageProvider.EnsureBucketAsync）
    /// </summary>
    private async Task EnsureBucketAsync(CancellationToken cancellationToken)
    {
        if (_bucketChecked)
        {
            return;
        }

        await _bucketLock.WaitAsync(cancellationToken);
        try
        {
            if (_bucketChecked)
            {
                return;
            }

            var existsArgs = new BucketExistsArgs().WithBucket(_settings.MinioBucket);
            if (!await _client.BucketExistsAsync(existsArgs, cancellationToken))
            {
                var makeArgs = new MakeBucketArgs().WithBucket(_settings.MinioBucket);
                await _client.MakeBucketAsync(makeArgs, cancellationToken);
            }

            _bucketChecked = true;
        }
        finally
        {
            _bucketLock.Release();
        }
    }
}
