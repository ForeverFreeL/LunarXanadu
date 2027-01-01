// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/SystemManagement/FileStorageProviders.cs（文件存储 Provider 实现）
// 主要职责：为 FileService 提供 IFileStorageProvider 的两种落地实现：
//           LocalStorageProvider 将文件写入配置根目录下的本地磁盘并做路径越界防护；
//           MinioStorageProvider 通过 MinIO 客户端写入/读取/删除对象，并在首次写入时惰性创建 Bucket。
// ------------------------------------------------------------
using System.Net.Http.Headers;
using Microsoft.Extensions.Logging;
using Minio;
using Minio.DataModel.Args;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Application.Services.Framework.SystemManagement;

/// <summary>
/// 本地磁盘存储 Provider：将文件读写到 FileStorageSettings.RootPath 指定的根目录下。
/// 所有存储路径在拼接后都会归一化为绝对路径并校验必须位于根目录内，防止路径穿越；
/// 存储路径中的 `/` 会转换为当前平台目录分隔符。
/// </summary>
public class LocalStorageProvider : IFileStorageProvider
{
    /// <summary>文件存储配置，提供本地存储根目录 RootPath 与 Provider 类型等参数。</summary>
    private readonly FileStorageSettings _settings;
    /// <summary>
    /// 构造函数：注入文件存储配置，后续每次读写都以 RootPath 作为安全根目录。
    /// </summary>
    public LocalStorageProvider(FileStorageSettings settings) => _settings = settings;
    /// <summary>
    /// 当前 Provider 标识，固定为 "local"，会写入 sys_file.provider 字段用于区分文件落地位置。
    /// </summary>
    public string Name => "local";

    /// <summary>
    /// 保存文件到本地磁盘：将相对存储路径映射到 RootPath 下并校验不越界，
    /// 自动创建年月子目录，使用 FileMode.CreateNew 独占创建（同名文件已存在会失败），
    /// 以 8KB 缓冲异步复制输入流内容；contentType 与 length 仅用于接口兼容，本地存储不额外使用。
    /// </summary>
    public async Task SaveAsync(string storagePath, Stream stream, string contentType, long length, CancellationToken cancellationToken = default)
    {
        var root = Path.GetFullPath(_settings.RootPath);
        var fullPath = Path.GetFullPath(Path.Combine(root, storagePath.Replace('/', Path.DirectorySeparatorChar)));
        // 防路径穿越：存储路径必须严格落在根目录前缀之下
        EnsureUnderRoot(fullPath, root);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        // CreateNew 避免意外覆盖已有文件；FileShare.None 保证写入期间不被其他进程读取半成品
        await using var output = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        await stream.CopyToAsync(output, cancellationToken);
    }

    /// <summary>
    /// 打开本地文件只读流：校验路径不越出 RootPath，文件不存在时抛出 404 业务异常；
    /// 以 FileShare.Read 允许并发下载读取，调用方负责释放返回的 FileStream。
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
    /// 删除本地文件：校验路径不越出 RootPath，文件存在则物理删除，不存在时视为幂等成功。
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
    /// 校验归一化后的目标路径是否位于根目录之下：根路径补齐目录分隔符后做前缀比较（Windows 下大小写不敏感），
    /// 不满足则抛出“非法文件路径”业务异常，阻断 ../ 或绝对路径导致的目录逃逸。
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
/// MinIO 对象存储 Provider：通过官方 Minio 客户端访问配置的 Bucket。
/// 负责对象上传、整对象读入内存后返回、对象删除，并在首次写入前以双重检查加信号量方式惰性确认/创建 Bucket，
/// 避免并发首次上传时重复创建 Bucket。
/// </summary>
public class MinioStorageProvider : IFileStorageProvider
{
    /// <summary>文件存储配置：MinIO 端点、访问凭证、SSL 开关、Bucket 名称及 Provider 标识。</summary>
    private readonly FileStorageSettings _settings;
    /// <summary>已按配置构建的 MinIO 客户端，复用连接执行 Put/Get/Remove/Bucket 操作。</summary>
    private readonly IMinioClient _client;
    /// <summary>串行化 Bucket 初始化检查的信号量，避免并发首写时重复执行建桶逻辑。</summary>
    private readonly SemaphoreSlim _bucketLock = new(1, 1);
    /// <summary>Bucket 是否已确认存在（或已创建）的轻量缓存标记，为 true 后跳过后续检查。</summary>
    private bool _bucketChecked;

    /// <summary>
    /// 构造函数：保存配置并构建 MinIO 客户端。
    /// 兼容带协议头的服务地址（如 http://127.0.0.1:9000 或 https://minio.example.com），自动剥离协议与路径并
    /// 按协议头决定是否启用 SSL（http 关闭、https 开启）；未带协议头时使用原地址并采用 MinioUseSsl 开关。
    /// </summary>
    public MinioStorageProvider(FileStorageSettings settings)
    {
        _settings = settings;
        var endpoint = (settings.MinioEndpoint ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(endpoint))
        {
            throw new BusinessException("MinIO 服务地址不能为空");
        }

        var useSsl = settings.MinioUseSsl;
        if (Uri.TryCreate(endpoint, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            // Minio SDK 的 WithEndpoint 只接受 host[:port]，带 http(s):// 会抛 InvalidEndpointException，
            // 因此从 URL 中提取主机与端口，并由协议头决定 SSL 开关，避免与 MinioUseSsl 配置互相矛盾。
            endpoint = uri.IsDefaultPort ? uri.Host : $"{uri.Host}:{uri.Port}";
            useSsl = uri.Scheme == Uri.UriSchemeHttps;
        }

        _client = new MinioClient()
            .WithEndpoint(endpoint.TrimEnd('/'))
            .WithCredentials(settings.MinioAccessKey, settings.MinioSecretKey)
            .WithSSL(useSsl)
            .Build();
    }

    /// <summary>
    /// 当前 Provider 标识：优先使用配置中的 Provider 名称（转为小写），未配置时回退为 "minio"，
    /// 用于 sys_file.provider 记录文件实际落地存储类型。
    /// </summary>
    public string Name => string.IsNullOrWhiteSpace(_settings.Provider) ? "minio" : _settings.Provider.ToLowerInvariant();

    /// <summary>
    /// 上传对象到 MinIO：先确保目标 Bucket 可用；可定位的流会先重置到起始位置，
    /// 再按 storagePath 作为对象键、传入长度与 MIME 类型执行 PutObject。
    /// </summary>
    public async Task SaveAsync(string storagePath, Stream stream, string contentType, long length, CancellationToken cancellationToken = default)
    {
        await EnsureBucketAsync(cancellationToken);
        // 上传前重置流位置，避免调用方流指针不在开头导致对象内容截断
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
    /// 读取 MinIO 对象：通过回调将对象流完整复制到 MemoryStream 后返回已复位到开头的流。
    /// 这样可先释放 MinIO 网络响应再交给上层（如追加水印）读取；读取失败统一转换为 404 业务异常。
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
    /// 删除 MinIO 中指定对象键的文件。
    /// </summary>
    public async Task DeleteAsync(string storagePath, CancellationToken cancellationToken = default)
    {
        var args = new RemoveObjectArgs()
            .WithBucket(_settings.MinioBucket)
            .WithObject(storagePath);
        await _client.RemoveObjectAsync(args, cancellationToken);
    }

    /// <summary>
    /// 惰性确保 MinIO Bucket 存在：已有检查标记时直接返回；否则在信号量保护下二次检查，
    /// 若 Bucket 不存在则创建，并将 _bucketChecked 置为 true 缓存结果，避免每次上传都请求元数据接口。
    /// 使用 try/finally 保证等待信号量后一定释放。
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
            // 双重检查：等待锁期间其他线程可能已完成建桶
            if (_bucketChecked)
            {
                return;
            }

            // 仅当 Bucket 不存在时才创建，已存在（或由他处预建）则直接复用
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
