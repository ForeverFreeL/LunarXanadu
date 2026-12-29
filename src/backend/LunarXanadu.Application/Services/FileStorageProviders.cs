using System.Net.Http.Headers;
using Microsoft.Extensions.Logging;
using Minio;
using Minio.DataModel.Args;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Application.Services;

public class LocalStorageProvider : IFileStorageProvider
{
    private readonly FileStorageSettings _settings;
    public LocalStorageProvider(FileStorageSettings settings) => _settings = settings;
    public string Name => "local";

    public async Task SaveAsync(string storagePath, Stream stream, string contentType, long length, CancellationToken cancellationToken = default)
    {
        var root = Path.GetFullPath(_settings.RootPath);
        var fullPath = Path.GetFullPath(Path.Combine(root, storagePath.Replace('/', Path.DirectorySeparatorChar)));
        EnsureUnderRoot(fullPath, root);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        await using var output = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        await stream.CopyToAsync(output, cancellationToken);
    }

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

    private static void EnsureUnderRoot(string fullPath, string root)
    {
        var rootPrefix = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessException("非法文件路径");
        }
    }
}

public class MinioStorageProvider : IFileStorageProvider
{
    private readonly FileStorageSettings _settings;
    private readonly IMinioClient _client;
    private readonly SemaphoreSlim _bucketLock = new(1, 1);
    private bool _bucketChecked;

    public MinioStorageProvider(FileStorageSettings settings)
    {
        _settings = settings;
        _client = new MinioClient()
            .WithEndpoint(settings.MinioEndpoint)
            .WithCredentials(settings.MinioAccessKey, settings.MinioSecretKey)
            .WithSSL(settings.MinioUseSsl)
            .Build();
    }

    public string Name => string.IsNullOrWhiteSpace(_settings.Provider) ? "minio" : _settings.Provider.ToLowerInvariant();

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

    public async Task DeleteAsync(string storagePath, CancellationToken cancellationToken = default)
    {
        var args = new RemoveObjectArgs()
            .WithBucket(_settings.MinioBucket)
            .WithObject(storagePath);
        await _client.RemoveObjectAsync(args, cancellationToken);
    }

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
