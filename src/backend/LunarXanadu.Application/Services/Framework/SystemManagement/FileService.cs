// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/SystemManagement/FileService.cs（文件管理应用服务）
// 主要职责：负责系统上传文件的分页检索（含文件夹相对目录关键字匹配）、上传校验（非空、大小上限、扩展名白名单）、
//           生成唯一存储名并通过 IFileStorageProvider 落盘到本地或 MinIO，
//           维护 sys_file 元数据（含文件夹相对目录）与逻辑删除，下载时按租户品牌配置为 txt/csv 追加水印文本，
//           并为 doc/docx/xls/xlsx/zip/rar 提供结构化在线预览解析入口。
// ------------------------------------------------------------
using System.Text;
using Microsoft.Extensions.Logging;
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Framework.SystemManagement;

/// <summary>
/// 文件下载载荷：封装待写出给 HTTP 响应的文件流、MIME 类型与客户端下载文件名。
/// 当文本类文件命中水印配置时，Stream 指向追加水印后的内存流。
/// </summary>
public sealed record FileDownloadInfo(Stream Stream, string ContentType, string DownloadName);

/// <summary>
/// 文件管理应用服务：承载系统文件的上传、分页查询、下载、结构化预览与逻辑删除业务。
/// 上传时按 FileStorageSettings 校验大小与扩展名白名单，使用“yyyyMM/GUID+扩展名”作为存储路径，
/// 通过 IFileStorageProvider（本地磁盘或 MinIO）落地；元数据持久化到 sys_file（含文件夹上传相对目录），
/// 下载时按当前租户品牌配置的水印开关与文本为 txt/csv 追加水印；删除采用逻辑删除并尝试清理物理/对象存储文件。
/// </summary>
public class FileService
{
    /// <summary>SqlSugar 数据库客户端，用于读写 sys_file 文件元数据（水印配置由 BrandingService 统一读取租户品牌表）。</summary>
    private readonly ISqlSugarClient _db;
    /// <summary>文件存储配置：根路径、最大 MB 数、Provider 类型及允许的扩展名白名单。</summary>
    private readonly FileStorageSettings _settings;
    /// <summary>日志记录器，用于记录物理文件/对象存储清理失败等非致命异常。</summary>
    private readonly ILogger<FileService> _logger;
    /// <summary>当前生效的文件存储实现（本地磁盘或 MinIO），负责文件流写入、读取与删除。</summary>
    private readonly IFileStorageProvider _storage;
    /// <summary>业务对象关联服务：文件可选挂接到上游业务单据时校验 biz_type/biz_id 合法性与当前用户访问权限。</summary>
    private readonly BizAssociationService _bizAssociationService;
    /// <summary>租户品牌配置服务：文本/CSV 下载水印开关与水印文本统一来源于当前租户唯一品牌记录。</summary>
    private readonly BrandingService _brandingService;

    /// <summary>
    /// 构造函数：注入数据库客户端、文件存储配置、日志记录器、存储 Provider、业务对象关联服务与品牌配置服务。
    /// 存储 Provider 由运行时按配置动态解析，从而在不修改本服务的情况下切换本地/MinIO 存储。
    /// </summary>
    public FileService(
        ISqlSugarClient db,
        FileStorageSettings settings,
        ILogger<FileService> logger,
        IFileStorageProvider storage,
        BizAssociationService bizAssociationService,
        BrandingService brandingService)
    {
        _db = db;
        _settings = settings;
        _logger = logger;
        _storage = storage;
        _bizAssociationService = bizAssociationService;
        _brandingService = brandingService;
    }

    /// <summary>
    /// 分页查询未删除的文件元数据：关键字按原始文件名模糊匹配，扩展名精确匹配（统一转小写），
    /// 可按 bizType/bizId 多态业务关联字段精确筛选某业务单据的附件，
    /// 结果按 Id 倒序返回并转换为 FileDto。
    /// </summary>
    /// <param name="query">分页与筛选条件，页码/页大小经 Normalized 属性归一化。</param>
    /// <returns>包含当前页文件列表、总条数与分页参数的分页结果。</returns>
    public async Task<PageResult<FileDto>> GetPageAsync(FileQuery query)
    {
        var keyword = query.Keyword?.Trim();
        // 数据库中的 Extension 统一以带点小写形式保存（如 .pdf），查询条件需同样归一化后再精确比较
        var extension = query.Extension?.Trim().ToLowerInvariant();
        // 业务对象类型统一去空白并转小写，与保存时规范化口径保持一致，避免大小写导致查不到关联附件。
        var bizType = query.BizType?.Trim().ToLowerInvariant();
        // 目录筛选路径按上传时的规范化规则处理，过滤该目录及全部下级子目录中的文件（空路径表示全部目录）。
        var directoryPath = NormalizeRelativePath(query.DirectoryPath);
        // 指定业务对象筛选附件时先校验当前用户对该业务对象的访问权限，避免借筛选接口枚举他人业务附件。
        if (!string.IsNullOrWhiteSpace(bizType) && query.BizId.HasValue)
        {
            await _bizAssociationService.EnsureAccessAsync(bizType, query.BizId);
        }

        RefAsync<int> total = 0;

        var list = await _db.Queryable<SysFile>()
            .Where(x => !x.IsDeleted)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x => x.OriginalName.Contains(keyword!)
                || (x.RelativePath != null && x.RelativePath.Contains(keyword!)))
            .WhereIF(!string.IsNullOrWhiteSpace(extension), x => x.Extension == extension)
            .WhereIF(!string.IsNullOrWhiteSpace(bizType), x => x.BizType == bizType)
            .WhereIF(query.BizId.HasValue, x => x.BizId == query.BizId!.Value)
            .WhereIF(!string.IsNullOrWhiteSpace(directoryPath), x => x.RelativePath == directoryPath
                || (x.RelativePath != null && x.RelativePath.StartsWith(directoryPath + "/")))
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

    /// <summary>
    /// 获取当前租户文件目录树总览：读取全部未删除文件的 relative_path 元数据，按斜杠拆分路径构建多级目录树，
    /// 每个节点统计直属文件数与包含子目录的累计文件数；单文件上传无相对目录的文件仅计入全部文件总数。
    /// </summary>
    /// <returns>包含未删除文件总数与顶级目录节点（递归 children）的目录树总览。</returns>
    public async Task<FileDirectoryOverviewDto> GetDirectoryOverviewAsync()
    {
        // 仅读取 relative_path 一列用于聚合目录，避免加载完整文件实体；空值表示单文件上传未归入文件夹。
        var relativePaths = await _db.Queryable<SysFile>()
            .Where(x => !x.IsDeleted)
            .Select(x => x.RelativePath)
            .ToListAsync();

        var directCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var path in relativePaths)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                continue;
            }

            directCounts[path] = directCounts.TryGetValue(path, out var current) ? current + 1 : 1;
        }

        var nodeMap = new Dictionary<string, FileDirectoryNodeDto>(StringComparer.Ordinal);
        var rootNodes = new List<FileDirectoryNodeDto>();

        foreach (var (path, fileCount) in directCounts)
        {
            var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
            var parentPath = string.Empty;
            var currentPath = string.Empty;
            for (var index = 0; index < segments.Length; index++)
            {
                currentPath = index == 0 ? segments[index] : $"{currentPath}/{segments[index]}";
                if (!nodeMap.TryGetValue(currentPath, out var node))
                {
                    node = new FileDirectoryNodeDto
                    {
                        Name = segments[index],
                        Path = currentPath,
                        ParentPath = parentPath
                    };
                    nodeMap[currentPath] = node;
                    if (parentPath.Length == 0)
                    {
                        rootNodes.Add(node);
                    }
                    else if (nodeMap.TryGetValue(parentPath, out var parentNode))
                    {
                        parentNode.Children.Add(node);
                    }
                }

                // 每条目录路径上的文件数向前传播到所有祖先节点，形成便于展示的累计文件数。
                node.TotalFileCount += fileCount;
                parentPath = currentPath;
            }

            if (nodeMap.TryGetValue(path, out var leafNode))
            {
                leafNode.DirectFileCount += fileCount;
            }
        }

        SortDirectoryNodes(rootNodes);
        return new FileDirectoryOverviewDto
        {
            TotalFileCount = relativePaths.Count,
            Directories = rootNodes
        };
    }

    /// <summary>
    /// 递归按目录名称排序目录树，保证同级目录在前端树控件中顺序稳定且忽略大小写。
    /// </summary>
    private static void SortDirectoryNodes(List<FileDirectoryNodeDto> nodes)
    {
        nodes.Sort((left, right) => string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase));
        foreach (var node in nodes)
        {
            SortDirectoryNodes(node.Children);
        }
    }

    /// <summary>
    /// 上传文件：依次校验文件大小（1 B ~ MaxSizeMb）、文件名非空与长度截断、扩展名必须存在且在配置白名单内；
    /// 校验通过后以“yyyyMM/32位GUID+小写扩展名”生成存储路径写入当前存储 Provider，
    /// 再向 sys_file 插入元数据并回填下载 URL `/api/system/files/{id}/download`。
    /// 任一步失败都会尽力清理已写入的存储文件，避免产生孤儿文件。
    /// </summary>
    /// <param name="stream">上传文件内容流，透传给存储 Provider 写入。</param>
    /// <param name="fileName">客户端提供的原始文件名，仅取文件名部分，去除目录路径。</param>
    /// <param name="contentType">客户端声明的 MIME 类型，缺省回退为 application/octet-stream。</param>
    /// <param name="length">文件字节数，用于非空、上限校验以及写入 MinIO 时声明对象大小。</param>
    /// <param name="currentAccount">当前操作账号，写入 CreateBy 便于审计。</param>
    /// <param name="bizType">可选关联业务对象类型（例如 form_data），与 bizId 同时填写并校验访问权限。</param>
    /// <param name="bizId">可选关联业务对象主键，与 bizType 同时填写。</param>
    /// <param name="relativePath">可选文件夹上传保留的父级目录相对路径，仅作元数据存储，不参与底层存储路径拼接。</param>
    /// <returns>已落库并补齐下载地址的文件 DTO。</returns>
    public async Task<FileDto> UploadAsync(
        Stream stream,
        string fileName,
        string? contentType,
        long length,
        string currentAccount,
        string? bizType = null,
        long? bizId = null,
        string? relativePath = null)
    {
        // 禁止空文件：长度为 0 或负数直接视为非法上传
        if (length <= 0)
        {
            throw new BusinessException("文件不能为空");
        }

        // 在写入存储前完成业务关联字段规范化和访问校验，避免存储已落盘后才发现越权或参数非法。
        var (normalizedBizType, normalizedBizId) = _bizAssociationService.NormalizeOptionalLink(bizType, bizId);
        if (normalizedBizType is not null && normalizedBizId.HasValue)
        {
            await _bizAssociationService.EnsureAccessAsync(normalizedBizType, normalizedBizId);
        }

        // 配置值做下限保护（至少 1 MB），并按 MB 换算为字节后与声明长度比较
        var maxBytes = Math.Max(1, _settings.MaxSizeMb) * 1024L * 1024L;
        if (length > maxBytes)
        {
            throw new BusinessException($"文件大小不能超过 {_settings.MaxSizeMb} MB");
        }

        // 仅保留文件名部分，防止客户端传入 ../ 等路径片段影响展示或存储路径生成
        var originalName = Path.GetFileName(fileName ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(originalName))
        {
            throw new BusinessException("文件名不能为空");
        }

        // sys_file.original_name 字段长度为 256，这里截断到 240 为扩展名与数据库编码留出余量
        if (originalName.Length > 240)
        {
            originalName = originalName[..240];
        }

        // 统一转为带点小写扩展名，与白名单及查询条件保持同一比较口径
        var extension = Path.GetExtension(originalName).ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(extension))
        {
            throw new BusinessException("文件必须包含扩展名");
        }

        // 通过扩展名白名单限制可上传类型，避免可执行文件或脚本等高风险类型进入存储
        var allowed = _settings.AllowedExtensions
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim().ToLowerInvariant())
            .ToHashSet();
        if (!allowed.Contains(extension))
        {
            throw new BusinessException("不支持的文件类型");
        }

        // 使用 GUID 作为存储名而非原始文件名：规避重名覆盖、特殊字符及路径注入，扩展名仍保留用于后续识别
        var storedName = Guid.NewGuid().ToString("N") + extension;
        // 按年月分目录存放，避免单目录文件过多并便于按时间归档清理
        var relativeDir = DateTime.Now.ToString("yyyyMM");
        var storagePath = $"{relativeDir}/{storedName}";
        // Markdown 文件统一使用 text/markdown 类型保存（浏览器可能传空、text/plain 或 application/octet-stream），
        // 其余类型保持客户端声明值，缺省回退 application/octet-stream。
        var contentTypeValue = extension == ".md"
            ? "text/markdown; charset=utf-8"
            : string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType;

        try
        {
            await _storage.SaveAsync(storagePath, stream, contentTypeValue, length);
        }
        catch
        {
            // 写入失败时尝试清理可能产生的半成品对象/文件，再原样抛出异常
            await TryDeleteStorageAsync(storagePath);
            throw;
        }

        var entity = new SysFile
        {
            OriginalName = originalName,
            StoredName = storedName,
            Extension = extension,
            Size = length,
            ContentType = contentTypeValue,
            StoragePath = storagePath,
            Url = string.Empty,
            Provider = _storage.Name,
            BizType = normalizedBizType,
            BizId = normalizedBizId,
            RelativePath = NormalizeRelativePath(relativePath),
            CreateBy = currentAccount,
            CreateTime = DateTime.Now
        };

        try
        {
            // 先插入获取自增 Id，再回填依赖 Id 的下载路由地址并更新记录
            entity.Id = await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
            entity.Url = $"/api/system/files/{entity.Id}/download";
            await _db.Updateable(entity).ExecuteCommandAsync();
        }
        catch
        {
            // 元数据落库失败时回滚已写入的存储文件，保持数据库与存储的一致性
            await TryDeleteStorageAsync(storagePath);
            throw;
        }

        return ToDto(entity);
    }

    /// <summary>
    /// 获取文件下载信息：校验文件记录存在且未删除后，通过存储 Provider 打开只读流；
    /// 若文件为 .txt 或 .csv 且系统配置 system.watermark.enabled=true，则读取全文并在末尾追加
    /// `[watermark: 水印文本]`（未配置文本时默认 LunarXanadu）后以内存流返回。
    /// 水印仅在下载阶段动态拼接，不修改存储中的原始文件。
    /// </summary>
    /// <param name="id">sys_file 主键。</param>
    /// <returns>下载流、内容类型（空值回退 application/octet-stream）与原始文件名。</returns>
    public async Task<FileDownloadInfo> GetDownloadAsync(long id)
    {
        var entity = await GetEntityAsync(id);
        // 下载已关联业务对象的文件前复核来源业务对象访问权限，阻断越权下载他人业务附件。
        await EnsureLinkedBizAccessAsync(entity);
        Stream stream = await _storage.OpenReadAsync(entity.StoragePath);
        // 仅对纯文本/CSV 追加水印，二进制格式直接追加文本会破坏文件内容
        if (entity.Extension is ".txt" or ".csv")
        {
            // 水印开关与文本统一读取当前租户品牌配置（每个租户唯一一条），不再分散读取系统配置表。
            var branding = await _brandingService.GetCurrentAsync();
            if (branding.WatermarkEnabled)
            {
                // 水印文本为空或仅空白时回退品牌名称，再为空回退默认产品名，避免输出空水印
                var watermark = string.IsNullOrWhiteSpace(branding.WatermarkText)
                    ? branding.BrandName
                    : branding.WatermarkText;
                if (string.IsNullOrWhiteSpace(watermark))
                {
                    watermark = "LunarXanadu";
                }

                var original = stream;
                string content;
                // 以 UTF-8（自动检测 BOM）读取原始内容；leaveOpen=true 配合外层 using 统一释放原始流
                using (original)
                using (var reader = new StreamReader(original, Encoding.UTF8, true, 4096, leaveOpen: true))
                {
                    content = await reader.ReadToEndAsync();
                }

                // 将追加水印后的完整文本放入 MemoryStream，调用方读取后随响应释放
                stream = new MemoryStream(Encoding.UTF8.GetBytes($"{content}\n[watermark: {watermark}]"));
            }
        }

        return new FileDownloadInfo(
            stream,
            string.IsNullOrWhiteSpace(entity.ContentType) ? "application/octet-stream" : entity.ContentType,
            entity.OriginalName);
    }

    /// <summary>
    /// 获取文件结构化在线预览：校验文件存在且未删除、复核业务关联访问权限后，读取原始文件内容交由 FilePreviewBuilder 解析。
    /// Office（doc/docx/xls/xlsx）与压缩包（zip/rar）返回结构化内容，便于前端在弹窗中只读展示；
    /// 图片、PDF、文本、CSV、Markdown 等类型由前端直接通过下载接口读取 Blob 渲染，不经过该方法。
    /// </summary>
    /// <param name="id">sys_file 主键。</param>
    /// <returns>结构化预览模型；解析失败时抛出业务异常由统一异常处理返回提示。</returns>
    public async Task<FilePreviewDto> GetPreviewAsync(long id)
    {
        var entity = await GetEntityAsync(id);
        // 预览同样属于读取文件内容，必须复核文件所关联业务对象的访问权限，避免越权查看附件。
        await EnsureLinkedBizAccessAsync(entity);

        byte[] bytes;
        using (var source = await _storage.OpenReadAsync(entity.StoragePath))
        using (var memory = new MemoryStream())
        {
            // 上传时已受 MaxSizeMb 限制，这里整体读入内存便于 Office/压缩包解析器多次定位读取。
            await source.CopyToAsync(memory);
            bytes = memory.ToArray();
        }

        try
        {
            return FilePreviewBuilder.Build(entity.Extension.ToLowerInvariant(), bytes);
        }
        catch (BusinessException)
        {
            throw;
        }
        catch (Exception ex)
        {
            // 结构化解析异常不应暴露内部堆栈细节，记录日志后统一转为可读业务提示。
            _logger.LogWarning(ex, "解析文件预览失败: FileId={FileId}, Extension={Extension}", entity.Id, entity.Extension);
            throw new BusinessException("文件预览解析失败，文件可能已损坏或格式不受支持");
        }
    }

    /// <summary>
    /// 逻辑删除文件：将 sys_file 记录标记 IsDeleted=true 并写入更新人与时间，
    /// 随后尽力删除存储 Provider 中的物理/对象文件；存储删除失败只记录警告，不回滚逻辑删除。
    /// </summary>
    /// <param name="id">待删除文件主键。</param>
    /// <param name="currentAccount">当前操作账号，用于审计字段 UpdateBy。</param>
    public async Task DeleteAsync(long id, string currentAccount)
    {
        var entity = await GetEntityAsync(id);
        // 删除已关联业务对象的文件前复核来源业务对象访问权限，避免越权删除他人业务附件。
        await EnsureLinkedBizAccessAsync(entity);
        if (!DeleteModeContext.UseSoftDelete)
        {
            await _db.Deleteable<SysFile>().Where(x => x.Id == id).ExecuteCommandAsync();
            // 物理删除记录时同步清理存储对象，清理失败仅记录警告不影响主流程
            await TryDeleteStorageAsync(entity.StoragePath);
            return;
        }
        entity.IsDeleted = true;
        entity.UpdateBy = currentAccount;
        entity.UpdateTime = DateTime.Now;
        await _db.Updateable(entity).ExecuteCommandAsync();
    }

    /// <summary>
    /// 容错删除存储文件：调用当前存储 Provider 删除指定存储路径，任何异常仅记录警告日志而不向上抛出。
    /// 用于上传/落库失败后的清理与逻辑删除后的物理清理场景。
    /// </summary>
    private async Task TryDeleteStorageAsync(string storagePath)
    {
        try
        {
            await _storage.DeleteAsync(storagePath);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "删除存储文件失败: {Path}", storagePath);
        }
    }

    /// <summary>
    /// 校验当前用户是否有权访问文件关联的业务对象：未关联业务对象（biz_type/biz_id 为空）时直接放行，
    /// 已关联时复用 BizAssociationService 的解析器权限规则（表单/支付数据范围、审批参与、公告状态），
    /// 防止拥有文件权限的用户越权下载或删除挂接在他人业务单据上的附件。
    /// </summary>
    private async Task EnsureLinkedBizAccessAsync(SysFile entity)
    {
        if (string.IsNullOrWhiteSpace(entity.BizType) || !entity.BizId.HasValue)
        {
            return;
        }

        await _bizAssociationService.EnsureAccessAsync(entity.BizType, entity.BizId);
    }

    /// <summary>
    /// 按主键查询未逻辑删除的文件记录，不存在时抛出 404 业务异常，供下载与删除共用。
    /// </summary>
    private async Task<SysFile> GetEntityAsync(long id)
    {
        var entity = await _db.Queryable<SysFile>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync();
        if (entity is null)
        {
            throw new BusinessException("文件不存在", 404);
        }

        return entity;
    }

    /// <summary>
    /// 规范化文件夹上传携带的父级目录相对路径：统一使用正斜杠、去除首尾空白与空目录段，
    /// 丢弃 "." 与 ".." 段并移除控制字符，超过 512 字符时截断；结果为空字符串时返回 null。
    /// 该值仅用于界面展示与关键字检索，不会参与底层存储路径拼接。
    /// </summary>
    private static string? NormalizeRelativePath(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var segments = raw.Replace('\\', '/')
            .Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Select(segment => new string(segment.Trim().Where(ch => !char.IsControl(ch)).ToArray()))
            .Where(segment => segment.Length > 0 && segment is not "." and not "..")
            .ToArray();
        if (segments.Length == 0)
        {
            return null;
        }

        var normalized = string.Join('/', segments);
        return normalized.Length > 512 ? normalized[..512] : normalized;
    }

    /// <summary>
    /// 本地路径越界校验：确保目标绝对路径位于指定根目录前缀之下（大小写不敏感），
    /// 防止通过 ../ 或绝对路径拼接逃逸根目录；当前文件 IO 已由存储 Provider 承担同类校验，此方法供本地路径安全校验复用。
    /// </summary>
    private static void EnsureUnderRoot(string fullPath, string root)
    {
        var rootPrefix = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessException("非法文件路径");
        }
    }

    /// <summary>
    /// 容错删除本地物理文件：文件存在则删除，删除异常记录警告日志后吞并，避免清理失败中断业务流程。
    /// </summary>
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

    /// <summary>
    /// 将 SysFile 实体映射为对外 FileDto，仅暴露文件展示与下载所需字段，不泄露 StoragePath/StoredName 等存储细节。
    /// </summary>
    private static FileDto ToDto(SysFile entity) => new()
    {
        Id = entity.Id,
        OriginalName = entity.OriginalName,
        Extension = entity.Extension,
        Size = entity.Size,
        ContentType = entity.ContentType,
        Url = entity.Url,
        Provider = entity.Provider,
        BizType = entity.BizType,
        BizId = entity.BizId,
        RelativePath = entity.RelativePath,
        CreateBy = entity.CreateBy,
        CreateTime = entity.CreateTime
    };
}
