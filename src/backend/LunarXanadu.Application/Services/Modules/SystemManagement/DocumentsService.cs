// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Modules/SystemManagement/DocumentsService.cs（文档中心应用服务）
// 主要职责：维护文档分类树与修改记录、标签、文档记录（草稿/发布/回收站/批量操作）、
//           按用户/角色/组织授权文档权限、分享链接与访问密码、访问日志与统计报表，并复用文件服务输出下载内容。
// ------------------------------------------------------------
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;
using LunarXanadu.Application.Services.Framework.SystemManagement;

namespace LunarXanadu.Application.Services.Modules.SystemManagement;

/// <summary>
/// 文档中心应用服务：负责分类、标签、文档元数据、权限、分享与统计。
/// 文档内容文件复用 sys_file 与 FileService 上传/下载能力；删除文档进入回收站（IsDeleted），
/// 非管理员仅可见本人上传或被明确授权的已发布文档。
/// </summary>
public class DocumentService
{
    /// <summary>数据库客户端。</summary>
    private readonly ISqlSugarClient _db;
    /// <summary>当前登录用户上下文：提供用户编号、账号、姓名与超级管理员标记。</summary>
    private readonly ICurrentUser _currentUser;
    /// <summary>文件服务：下载文件内容与删除物理文件复用。</summary>
    private readonly FileService _fileService;
    /// <summary>密码哈希器：分享访问密码仅保存不可逆哈希。</summary>
    private readonly IPasswordHasher _passwordHasher;
    /// <summary>日志记录器。</summary>
    private readonly ILogger<DocumentService> _logger;

    /// <summary>构造函数：注入数据库、当前用户、文件服务、密码哈希器与日志记录器。</summary>
    public DocumentService(
        ISqlSugarClient db,
        ICurrentUser currentUser,
        FileService fileService,
        IPasswordHasher passwordHasher,
        ILogger<DocumentService> logger)
    {
        _db = db;
        _currentUser = currentUser;
        _fileService = fileService;
        _passwordHasher = passwordHasher;
        _logger = logger;
    }

    /// <summary>当前用户主键。</summary>
    private long UserId => _currentUser.UserId ?? 0;
    /// <summary>当前用户账号。</summary>
    private string Account => string.IsNullOrWhiteSpace(_currentUser.Account) ? "system" : _currentUser.Account;
    /// <summary>当前用户显示姓名。</summary>
    private string DisplayName => string.IsNullOrWhiteSpace(_currentUser.Name) ? Account : _currentUser.Name;

    /// <summary>文档访问权限计算结果：区分所有者/管理员与显式权限聚合结果。</summary>
    private sealed class DocAccess
    {
        /// <summary>是否所有者或超级管理员。</summary>
        public bool Full { get; set; }
        /// <summary>是否可查看。</summary>
        public bool View { get; set; }
        /// <summary>是否可下载。</summary>
        public bool Download { get; set; }
        /// <summary>是否可编辑。</summary>
        public bool Edit { get; set; }
        /// <summary>是否可删除。</summary>
        public bool Delete { get; set; }
        /// <summary>是否可分享。</summary>
        public bool Share { get; set; }
    }

    /// <summary>
    /// 确保当前租户存在默认文档分类：在租户没有任何分类时按“办公/Excel/PPT/图片/PDF/影音/其他”创建默认分类。
    /// </summary>
    private async Task EnsureDefaultCategoriesAsync()
    {
        var exists = await _db.Queryable<SysDocCategory>().AnyAsync(x => !x.IsDeleted);
        if (exists) return;
        var defaults = new (string Name, string Code, string Color)[]
        {
            ("办公", "office", "#1677ff"), ("Excel", "excel", "#52c41a"), ("PPT", "ppt", "#fa8c16"),
            ("图片", "image", "#eb2f96"), ("PDF", "pdf", "#f5222d"), ("影音", "media", "#722ed1"), ("其他", "other", "#8c8c8c")
        };
        var now = DateTime.Now;
        var index = 1;
        var entities = defaults.Select(item => new SysDocCategory
        {
            ParentId = 0, Name = item.Name, Code = item.Code, Color = item.Color, SortNo = index++, Description = "默认分类",
            CreateBy = "system", CreateTime = now
        }).ToList();
        await _db.Insertable(entities).ExecuteCommandAsync();
    }

    /// <summary>
    /// 查询当前租户文档分类树：同时计算每个分类（含子分类）下未删除文档数量。
    /// </summary>
    /// <returns>树形分类列表。</returns>
    public async Task<List<DocCategoryDto>> GetCategoryTreeAsync()
    {
        await EnsureDefaultCategoriesAsync();
        var categories = await _db.Queryable<SysDocCategory>().Where(x => !x.IsDeleted)
            .OrderBy(x => x.SortNo).OrderBy(x => x.Id).ToListAsync();
        var docs = await _db.Queryable<SysDocItem>().Where(x => !x.IsDeleted && x.CategoryId != null)
            .Select(x => new { x.CategoryId }).ToListAsync();
        var directCounts = docs.GroupBy(x => x.CategoryId!.Value).ToDictionary(g => g.Key, g => g.Count());
        var dtos = categories.Select(x => new DocCategoryDto
        {
            Id = x.Id, ParentId = x.ParentId, Name = x.Name, Code = x.Code, Color = x.Color, SortNo = x.SortNo, Description = x.Description
        }).ToList();
        var map = dtos.ToDictionary(x => x.Id);
        // 将直接数量向父级累加，使目录节点显示包含子分类后的总数量。
        foreach (var category in categories)
        {
            if (!directCounts.TryGetValue(category.Id, out var count)) continue;
            var current = category;
            var guard = 0;
            while (current is not null && guard++ < 30 && map.TryGetValue(current.Id, out var dto))
            {
                dto.DocCount += count;
                current = current.ParentId > 0 && map.TryGetValue(current.ParentId, out _)
                    ? categories.FirstOrDefault(x => x.Id == current.ParentId)
                    : null;
            }
        }

        var roots = dtos.Where(x => x.ParentId == 0 || !map.ContainsKey(x.ParentId)).ToList();
        foreach (var dto in dtos)
        {
            if (dto.ParentId == 0 || !map.ContainsKey(dto.ParentId)) continue;
            map[dto.ParentId].Children.Add(dto);
        }

        return roots;
    }

    /// <summary>
    /// 新增文档分类：校验编码同租户唯一、父分类存在，写入分类并记录创建修改日志。
    /// </summary>
    public async Task<long> CreateCategoryAsync(SaveDocCategoryRequest request)
    {
        var name = request.Name.Trim();
        var code = request.Code.Trim();
        if (request.ParentId > 0 && !await _db.Queryable<SysDocCategory>().AnyAsync(x => x.Id == request.ParentId && !x.IsDeleted))
            throw new BusinessException("父分类不存在");
        if (await _db.Queryable<SysDocCategory>().AnyAsync(x => x.Code == code && !x.IsDeleted))
            throw new BusinessException("分类编码已存在");
        var now = DateTime.Now;
        var entity = new SysDocCategory
        {
            ParentId = request.ParentId, Name = name, Code = code, Color = request.Color?.Trim(), SortNo = request.SortNo,
            Description = request.Description?.Trim(), CreateBy = Account, CreateTime = now
        };
        entity.Id = await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
        await AddCategoryLogAsync(entity.Id, "create", $"创建分类：{name}（{code}）", now);
        return entity.Id;
    }

    /// <summary>
    /// 编辑文档分类：校验分类存在、父分类不能为自身或子孙、编码唯一后保存并记录修改日志。
    /// </summary>
    public async Task UpdateCategoryAsync(long id, SaveDocCategoryRequest request)
    {
        var entity = await _db.Queryable<SysDocCategory>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync()
            ?? throw new BusinessException("分类不存在", 404);
        if (request.ParentId == id) throw new BusinessException("父分类不能为自身");
        if (request.ParentId > 0)
        {
            if (!await _db.Queryable<SysDocCategory>().AnyAsync(x => x.Id == request.ParentId && !x.IsDeleted))
                throw new BusinessException("父分类不存在");
            var all = await _db.Queryable<SysDocCategory>().Where(x => !x.IsDeleted).ToListAsync();
            var current = all.FirstOrDefault(x => x.Id == request.ParentId);
            var guard = 0;
            while (current is not null && guard++ < 30)
            {
                if (current.Id == id) throw new BusinessException("父分类不能为自身的子分类");
                current = current.ParentId > 0 ? all.FirstOrDefault(x => x.Id == current.ParentId) : null;
            }
        }

        var code = request.Code.Trim();
        if (await _db.Queryable<SysDocCategory>().AnyAsync(x => x.Id != id && x.Code == code && !x.IsDeleted))
            throw new BusinessException("分类编码已存在");
        entity.ParentId = request.ParentId;
        entity.Name = request.Name.Trim();
        entity.Code = code;
        entity.Color = request.Color?.Trim();
        entity.SortNo = request.SortNo;
        entity.Description = request.Description?.Trim();
        entity.UpdateBy = Account;
        entity.UpdateTime = DateTime.Now;
        await _db.Updateable(entity).ExecuteCommandAsync();
        await AddCategoryLogAsync(entity.Id, "update", $"编辑分类：{entity.Name}（{entity.Code}）", entity.UpdateTime.Value);
    }

    /// <summary>
    /// 删除文档分类：存在子分类或关联未删除文档时拒绝删除，否则逻辑删除并记录删除日志。
    /// </summary>
    public async Task DeleteCategoryAsync(long id)
    {
        var entity = await _db.Queryable<SysDocCategory>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync()
            ?? throw new BusinessException("分类不存在", 404);
        if (await _db.Queryable<SysDocCategory>().AnyAsync(x => x.ParentId == id && !x.IsDeleted))
            throw new BusinessException("存在子分类，无法删除");
        if (await _db.Queryable<SysDocItem>().AnyAsync(x => x.CategoryId == id))
            throw new BusinessException("分类下存在文档（含回收站），无法删除");
        entity.IsDeleted = true;
        entity.UpdateBy = Account;
        entity.UpdateTime = DateTime.Now;
        await _db.Updateable(entity).ExecuteCommandAsync();
        await AddCategoryLogAsync(entity.Id, "delete", $"删除分类：{entity.Name}", entity.UpdateTime.Value);
    }

    /// <summary>
    /// 查询指定分类的修改记录，按时间倒序返回。
    /// </summary>
    public async Task<List<DocCategoryLogDto>> GetCategoryLogsAsync(long categoryId)
    {
        var logs = await _db.Queryable<SysDocCategoryLog>()
            .Where(x => x.CategoryId == categoryId && !x.IsDeleted)
            .OrderBy(x => x.CreateTime, OrderByType.Desc)
            .Take(100)
            .ToListAsync();
        return logs.Select(x => new DocCategoryLogDto
        {
            Id = x.Id, CategoryId = x.CategoryId, Action = x.Action, Detail = x.Detail, OperatorName = x.OperatorName, CreateTime = x.CreateTime
        }).ToList();
    }

    /// <summary>写入分类修改记录。</summary>
    private async Task AddCategoryLogAsync(long categoryId, string action, string detail, DateTime time)
    {
        await _db.Insertable(new SysDocCategoryLog
        {
            CategoryId = categoryId, Action = action, Detail = detail, OperatorName = DisplayName,
            CreateBy = Account, CreateTime = time
        }).ExecuteCommandAsync();
    }

    /// <summary>查询全部文档标签，按使用次数倒序返回。</summary>
    public async Task<List<DocTagDto>> GetTagsAsync()
    {
        var tags = await _db.Queryable<SysDocTag>().Where(x => !x.IsDeleted)
            .OrderBy(x => x.UseCount, OrderByType.Desc).OrderBy(x => x.Id).ToListAsync();
        return tags.Select(ToTagDto).ToList();
    }

    /// <summary>新增标签：校验名称唯一。</summary>
    public async Task<long> CreateTagAsync(SaveDocTagRequest request)
    {
        var name = request.Name.Trim();
        if (await _db.Queryable<SysDocTag>().AnyAsync(x => x.Name == name && !x.IsDeleted))
            throw new BusinessException("标签名称已存在");
        var entity = new SysDocTag { Name = name, Color = request.Color?.Trim(), UseCount = 0, CreateBy = Account, CreateTime = DateTime.Now };
        return await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
    }

    /// <summary>编辑标签：校验名称唯一后更新名称与颜色。</summary>
    public async Task UpdateTagAsync(long id, SaveDocTagRequest request)
    {
        var entity = await _db.Queryable<SysDocTag>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync()
            ?? throw new BusinessException("标签不存在", 404);
        var name = request.Name.Trim();
        if (await _db.Queryable<SysDocTag>().AnyAsync(x => x.Id != id && x.Name == name && !x.IsDeleted))
            throw new BusinessException("标签名称已存在");
        entity.Name = name;
        entity.Color = request.Color?.Trim();
        entity.UpdateBy = Account;
        entity.UpdateTime = DateTime.Now;
        await _db.Updateable(entity).ExecuteCommandAsync();
    }

    /// <summary>删除标签：逻辑删除标签并清理文档标签关联，重算使用次数。</summary>
    public async Task DeleteTagAsync(long id)
    {
        var entity = await _db.Queryable<SysDocTag>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync()
            ?? throw new BusinessException("标签不存在", 404);
        entity.IsDeleted = true;
        entity.UpdateBy = Account;
        entity.UpdateTime = DateTime.Now;
        await _db.Updateable(entity).ExecuteCommandAsync();
        var rels = await _db.Queryable<SysDocTagRel>().Where(x => x.TagId == id && !x.IsDeleted).ToListAsync();
        if (rels.Count > 0)
        {
            foreach (var rel in rels)
            {
                rel.IsDeleted = true;
                rel.UpdateBy = Account;
                rel.UpdateTime = DateTime.Now;
            }

            await _db.Updateable(rels).ExecuteCommandAsync();
        }
    }

    /// <summary>将标签实体映射为 DTO。</summary>
    private static DocTagDto ToTagDto(SysDocTag x) => new() { Id = x.Id, Name = x.Name, Color = x.Color, UseCount = x.UseCount };

    /// <summary>
    /// 查询当前用户可见文档集合的主键集合：超级管理员返回 null 表示不过滤；普通用户根据上传人本人与
    /// 用户/角色/组织结构授权记录计算可见文档主键，并只返回已发布文档（本人上传不受发布状态限制）。
    /// </summary>
    private async Task<HashSet<long>?> GetAccessibleDocIdsAsync()
    {
        if (_currentUser.IsSuperAdmin) return null;
        var userId = UserId;
        var orgId = _currentUser.OrgId;
        var roleIds = await _db.Queryable<SysUserRole>().Where(x => x.UserId == userId).Select(x => x.RoleId).ToListAsync();
        var perms = await _db.Queryable<SysDocPermission>().Where(x => !x.IsDeleted).ToListAsync();
        var allowedDocIds = perms.Where(p => p.CanView == 1 && (
                (p.SubjectType == "user" && p.SubjectId == userId)
                || (p.SubjectType == "role" && roleIds.Contains(p.SubjectId))
                || (p.SubjectType == "org" && orgId.HasValue && p.SubjectId == orgId.Value)))
            .Select(p => p.DocId).Distinct().ToList();
        var ownDocIds = await _db.Queryable<SysDocItem>().Where(x => x.UploaderId == userId).Select(x => x.Id).ToListAsync();
        var all = new HashSet<long>(allowedDocIds);
        foreach (var id in ownDocIds) all.Add(id);
        return all;
    }

    /// <summary>计算当前用户对指定文档的操作权限。</summary>
    private async Task<DocAccess> GetAccessAsync(SysDocItem doc)
    {
        if (_currentUser.IsSuperAdmin || doc.UploaderId == UserId)
            return new DocAccess { Full = true, View = true, Download = true, Edit = true, Delete = true, Share = true };
        if (doc.Status != 1) return new DocAccess();
        var userId = UserId;
        var orgId = _currentUser.OrgId;
        var roleIds = await _db.Queryable<SysUserRole>().Where(x => x.UserId == userId).Select(x => x.RoleId).ToListAsync();
        var perms = await _db.Queryable<SysDocPermission>().Where(x => x.DocId == doc.Id && !x.IsDeleted).ToListAsync();
        var matched = perms.Where(p =>
            (p.SubjectType == "user" && p.SubjectId == userId)
            || (p.SubjectType == "role" && roleIds.Contains(p.SubjectId))
            || (p.SubjectType == "org" && orgId.HasValue && p.SubjectId == orgId.Value)).ToList();
        return new DocAccess
        {
            View = matched.Any(x => x.CanView == 1),
            Download = matched.Any(x => x.CanDownload == 1),
            Edit = matched.Any(x => x.CanEdit == 1),
            Delete = matched.Any(x => x.CanDelete == 1),
            Share = matched.Any(x => x.CanShare == 1)
        };
    }

    /// <summary>根据文档访问权限与 DTO 映射填充操作权限标记。</summary>
    private static void ApplyAccess(DocItemDto dto, DocAccess access)
    {
        dto.CanEdit = access.Edit;
        dto.CanDelete = access.Delete;
        dto.CanDownload = access.Download;
        dto.CanShare = access.Share;
        dto.CanManagePermission = access.Full;
    }

    /// <summary>
    /// 分页查询文档列表：支持回收站、关键字、分类（含子分类）、标签、状态与文件类型筛选；
    /// 普通用户只能查询本人上传或获得查看授权的文档，且他人文档仅已发布可见。
    /// </summary>
    public async Task<PageResult<DocItemDto>> GetDocumentsAsync(DocItemQuery query)
    {
        var keyword = query.Keyword?.Trim();
        var accessibleIds = await GetAccessibleDocIdsAsync();
        var accessibleList = accessibleIds?.ToList();
        List<long>? filterIds = null;
        if (query.CategoryId.HasValue)
        {
            var categories = await _db.Queryable<SysDocCategory>().Where(x => !x.IsDeleted).ToListAsync();
            var target = new HashSet<long> { query.CategoryId.Value };
            var changed = true;
            while (changed)
            {
                changed = false;
                foreach (var cat in categories.Where(x => target.Contains(x.ParentId)))
                {
                    if (target.Add(cat.Id)) changed = true;
                }
            }

            filterIds = await _db.Queryable<SysDocItem>().Where(x => x.CategoryId != null && target.Contains(x.CategoryId!.Value))
                .Select(x => x.Id).ToListAsync();
            if (filterIds.Count == 0) return EmptyDocPage(query);
        }

        if (query.TagId.HasValue)
        {
            var tagDocIds = await _db.Queryable<SysDocTagRel>().Where(x => !x.IsDeleted && x.TagId == query.TagId.Value)
                .Select(x => x.DocId).ToListAsync();
            if (tagDocIds.Count == 0) return EmptyDocPage(query);
            filterIds = filterIds is null ? tagDocIds : filterIds.Intersect(tagDocIds).ToList();
            if (filterIds.Count == 0) return EmptyDocPage(query);
        }

        RefAsync<int> total = 0;
        var rows = await _db.Queryable<SysDocItem>()
            .Where(x => x.IsDeleted == query.Recycle)
            .WhereIF(filterIds is not null, x => filterIds!.Contains(x.Id))
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x => x.Title.Contains(keyword!) || x.DocNo.Contains(keyword!) || x.FileName.Contains(keyword!))
            .WhereIF(query.Status.HasValue, x => x.Status == query.Status!.Value)
            .WhereIF(!string.IsNullOrWhiteSpace(query.FileType), x => x.FileType == query.FileType!.Trim().ToLower())
            .WhereIF(accessibleList is not null && !query.Recycle, x => x.UploaderId == UserId || (x.Status == 1 && accessibleList!.Contains(x.Id)))
            .WhereIF(accessibleList is not null && query.Recycle, x => x.UploaderId == UserId)
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);
        var items = await ToDocDtosAsync(rows, includeAccess: true);
        return new PageResult<DocItemDto>
        {
            Items = items, Total = total, PageIndex = query.NormalizedPageIndex, PageSize = query.NormalizedPageSize
        };
    }

    /// <summary>筛选条件无命中时返回空分页结果。</summary>
    private static PageResult<DocItemDto> EmptyDocPage(DocItemQuery query) => new()
    {
        Items = [], Total = 0, PageIndex = query.NormalizedPageIndex, PageSize = query.NormalizedPageSize
    };

    /// <summary>批量将文档实体转换为 DTO 并补充分类名称、标签与当前用户权限。</summary>
    private async Task<List<DocItemDto>> ToDocDtosAsync(List<SysDocItem> rows, bool includeAccess)
    {
        if (rows.Count == 0) return [];
        var categoryIds = rows.Where(x => x.CategoryId.HasValue).Select(x => x.CategoryId!.Value).Distinct().ToList();
        var categoryMap = categoryIds.Count == 0 ? new Dictionary<long, string>() :
            (await _db.Queryable<SysDocCategory>().Where(x => categoryIds.Contains(x.Id) && !x.IsDeleted).ToListAsync()).ToDictionary(x => x.Id, x => x.Name);
        var docIds = rows.Select(x => x.Id).ToList();
        var rels = await _db.Queryable<SysDocTagRel>().Where(x => docIds.Contains(x.DocId) && !x.IsDeleted).ToListAsync();
        var tagIds = rels.Select(x => x.TagId).Distinct().ToList();
        var tags = tagIds.Count == 0 ? [] : await _db.Queryable<SysDocTag>().Where(x => tagIds.Contains(x.Id) && !x.IsDeleted).ToListAsync();
        var tagMap = tags.ToDictionary(x => x.Id, ToTagDto);
        var result = new List<DocItemDto>();
        foreach (var row in rows)
        {
            var dto = new DocItemDto
            {
                Id = row.Id, DocNo = row.DocNo, Title = row.Title, Description = row.Description, CategoryId = row.CategoryId,
                CategoryName = row.CategoryId.HasValue && categoryMap.TryGetValue(row.CategoryId.Value, out var name) ? name : null,
                FileId = row.FileId, FileName = row.FileName, FileSize = row.FileSize, Extension = row.Extension, FileType = row.FileType,
                Status = row.Status, UploaderId = row.UploaderId, UploaderName = row.UploaderName, Remark = row.Remark,
                CreateTime = row.CreateTime, UpdateTime = row.UpdateTime, IsDeleted = row.IsDeleted,
                Tags = rels.Where(r => r.DocId == row.Id && tagMap.ContainsKey(r.TagId)).Select(r => tagMap[r.TagId]).ToList()
            };
            if (includeAccess) ApplyAccess(dto, await GetAccessAsync(row));
            result.Add(dto);
        }

        return result;
    }

    /// <summary>查询单个文档详情：校验可见权限并记录一次查看访问日志。</summary>
    public async Task<DocItemDto> GetDocumentAsync(long id)
    {
        var doc = await FindDocAsync(id);
        var access = await GetAccessAsync(doc);
        if (!access.View) throw new BusinessException("无权查看该文档", 403);
        await AddVisitLogAsync(doc.Id, "view");
        var dto = (await ToDocDtosAsync([doc], includeAccess: false))[0];
        ApplyAccess(dto, access);
        return dto;
    }

    /// <summary>查找指定主键的文档（含回收站文档），不存在时返回 404。</summary>
    private async Task<SysDocItem> FindDocAsync(long id) =>
        await _db.Queryable<SysDocItem>().Where(x => x.Id == id).FirstAsync() ?? throw new BusinessException("文档不存在", 404);

    /// <summary>根据扩展名归类文档类型分组。</summary>
    private static string ClassifyFileType(string extension) => extension.ToLowerInvariant() switch
    {
        ".pdf" => "pdf",
        ".doc" or ".docx" or ".txt" or ".md" or ".rtf" or ".wps" => "office",
        ".xls" or ".xlsx" or ".csv" => "excel",
        ".ppt" or ".pptx" => "ppt",
        ".png" or ".jpg" or ".jpeg" or ".gif" or ".bmp" or ".webp" or ".svg" => "image",
        ".mp3" or ".wav" or ".flac" or ".mp4" or ".avi" or ".mov" or ".mkv" or ".flv" => "media",
        _ => "other"
    };

    /// <summary>生成文档编号 DOC-yyyyMMdd-流水号，并确保同租户内唯一。</summary>
    private async Task<string> GenerateDocNoAsync(DateTime now)
    {
        var prefix = $"DOC-{now:yyyyMMdd}-";
        var existing = await _db.Queryable<SysDocItem>().Where(x => x.DocNo.StartsWith(prefix)).Select(x => x.DocNo).ToListAsync();
        var seq = existing.Count + 1;
        string docNo;
        do
        {
            docNo = $"{prefix}{seq:D4}";
            seq++;
        } while (existing.Contains(docNo));
        return docNo;
    }

    /// <summary>校验在线文件有效并返回文件实体：文件必须属于当前租户且未删除。</summary>
    private async Task<SysFile> RequireValidFileAsync(long fileId)
    {
        var file = await _db.Queryable<SysFile>().ClearFilter()
            .Where(x => x.Id == fileId && !x.IsDeleted && x.TenantId == TenantContext.CurrentTenantId)
            .FirstAsync() ?? throw new BusinessException("关联文件不存在或已删除");
        return file;
    }

    /// <summary>
    /// 创建文档：校验标题、分类与关联文件，生成文档编号，保存元数据与标签关联并维护标签使用次数。
    /// </summary>
    public async Task<long> CreateDocumentAsync(SaveDocItemRequest request)
    {
        if (request.FileId is null or <= 0) throw new BusinessException("请先上传文档文件");
        if (request.CategoryId.HasValue && !await _db.Queryable<SysDocCategory>().AnyAsync(x => x.Id == request.CategoryId.Value && !x.IsDeleted))
            throw new BusinessException("文档分类不存在");
        var file = await RequireValidFileAsync(request.FileId.Value);
        var now = DateTime.Now;
        var entity = new SysDocItem
        {
            DocNo = await GenerateDocNoAsync(now),
            Title = request.Title.Trim(),
            Description = request.Description?.Trim(),
            CategoryId = request.CategoryId,
            FileId = file.Id,
            FileName = file.OriginalName,
            FileSize = file.Size,
            Extension = file.Extension,
            FileType = ClassifyFileType(file.Extension),
            Status = request.Status,
            UploaderId = UserId,
            UploaderName = DisplayName,
            Remark = request.Remark?.Trim(),
            CreateBy = Account,
            CreateTime = now
        };
        entity.Id = await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
        await ReplaceDocTagsAsync(entity.Id, request.TagIds);
        await RecalculateTagCountsAsync(request.TagIds ?? []);
        return entity.Id;
    }

    /// <summary>
    /// 编辑文档：校验编辑权限后更新标题、说明、分类、状态、备注、标签；传入新文件时替换关联文件快照。
    /// </summary>
    public async Task UpdateDocumentAsync(long id, SaveDocItemRequest request)
    {
        var doc = await FindDocAsync(id);
        if (doc.IsDeleted) throw new BusinessException("回收站文档不可编辑，请先恢复");
        var access = await GetAccessAsync(doc);
        if (!access.Edit) throw new BusinessException("无权编辑该文档", 403);
        if (request.CategoryId.HasValue && !await _db.Queryable<SysDocCategory>().AnyAsync(x => x.Id == request.CategoryId.Value && !x.IsDeleted))
            throw new BusinessException("文档分类不存在");
        if (request.FileId is > 0 && request.FileId != doc.FileId)
        {
            var file = await RequireValidFileAsync(request.FileId.Value);
            doc.FileId = file.Id;
            doc.FileName = file.OriginalName;
            doc.FileSize = file.Size;
            doc.Extension = file.Extension;
            doc.FileType = ClassifyFileType(file.Extension);
        }

        doc.Title = request.Title.Trim();
        doc.Description = request.Description?.Trim();
        doc.CategoryId = request.CategoryId;
        doc.Status = request.Status;
        doc.Remark = request.Remark?.Trim();
        doc.UpdateBy = Account;
        doc.UpdateTime = DateTime.Now;
        await _db.Updateable(doc).ExecuteCommandAsync();
        var oldTagIds = await _db.Queryable<SysDocTagRel>().Where(x => x.DocId == id && !x.IsDeleted).Select(x => x.TagId).ToListAsync();
        await ReplaceDocTagsAsync(id, request.TagIds);
        await RecalculateTagCountsAsync(oldTagIds.Concat(request.TagIds ?? []));
    }

    /// <summary>替换文档标签关联：逻辑删除旧关联并插入新的有效标签关联。</summary>
    private async Task ReplaceDocTagsAsync(long docId, List<long>? tagIds)
    {
        var old = await _db.Queryable<SysDocTagRel>().Where(x => x.DocId == docId && !x.IsDeleted).ToListAsync();
        foreach (var rel in old)
        {
            rel.IsDeleted = true;
            rel.UpdateBy = Account;
            rel.UpdateTime = DateTime.Now;
        }

        if (old.Count > 0) await _db.Updateable(old).ExecuteCommandAsync();
        var ids = (tagIds ?? []).Where(x => x > 0).Distinct().ToList();
        if (ids.Count == 0) return;
        var validIds = await _db.Queryable<SysDocTag>().Where(x => ids.Contains(x.Id) && !x.IsDeleted).Select(x => x.Id).ToListAsync();
        if (validIds.Count == 0) return;
        var now = DateTime.Now;
        await _db.Insertable(validIds.Select(tagId => new SysDocTagRel
        {
            DocId = docId, TagId = tagId, CreateBy = Account, CreateTime = now
        }).ToList()).ExecuteCommandAsync();
    }

    /// <summary>按关联表重新计算指定标签的使用次数，避免增减不同步。</summary>
    private async Task RecalculateTagCountsAsync(IEnumerable<long> tagIds)
    {
        var ids = tagIds.Where(x => x > 0).Distinct().ToList();
        foreach (var tagId in ids)
        {
            var count = await _db.Queryable<SysDocTagRel>().Where(x => x.TagId == tagId && !x.IsDeleted).CountAsync();
            await _db.Updateable<SysDocTag>().SetColumns(x => new SysDocTag { UseCount = count })
                .Where(x => x.Id == tagId).ExecuteCommandAsync();
        }
    }

    /// <summary>将文档移入回收站（文档状态不变，IsDeleted 置为 true）。</summary>
    public async Task DeleteDocumentAsync(long id)
    {
        var doc = await FindDocAsync(id);
        if (doc.IsDeleted) return;
        var access = await GetAccessAsync(doc);
        if (!access.Full && !access.Delete) throw new BusinessException("无权删除该文档", 403);
        doc.IsDeleted = true;
        doc.UpdateBy = Account;
        doc.UpdateTime = DateTime.Now;
        await _db.Updateable(doc).ExecuteCommandAsync();
    }

    /// <summary>从回收站恢复文档。</summary>
    public async Task RestoreDocumentAsync(long id)
    {
        var doc = await FindDocAsync(id);
        if (!doc.IsDeleted) return;
        if (!_currentUser.IsSuperAdmin && doc.UploaderId != UserId) throw new BusinessException("只能恢复本人上传的文档", 403);
        doc.IsDeleted = false;
        doc.UpdateBy = Account;
        doc.UpdateTime = DateTime.Now;
        await _db.Updateable(doc).ExecuteCommandAsync();
    }

    /// <summary>彻底删除回收站文档：清理标签关联、权限、分享、访问日志与文档记录，并尝试物理删除无其他引用的文件。</summary>
    public async Task PurgeDocumentAsync(long id)
    {
        var doc = await FindDocAsync(id);
        if (!doc.IsDeleted) throw new BusinessException("请先将文档移入回收站再彻底删除");
        if (!_currentUser.IsSuperAdmin && doc.UploaderId != UserId) throw new BusinessException("只能彻底删除本人上传的文档", 403);
        await _db.Deleteable<SysDocTagRel>().Where(x => x.DocId == id).ExecuteCommandAsync();
        await _db.Deleteable<SysDocPermission>().Where(x => x.DocId == id).ExecuteCommandAsync();
        await _db.Deleteable<SysDocShare>().Where(x => x.DocId == id).ExecuteCommandAsync();
        await _db.Deleteable<SysDocVisitLog>().Where(x => x.DocId == id).ExecuteCommandAsync();
        await _db.Deleteable<SysDocItem>().Where(x => x.Id == id).ExecuteCommandAsync();
        if (doc.FileId.HasValue)
        {
            var otherRefs = await _db.Queryable<SysDocItem>().AnyAsync(x => x.FileId == doc.FileId.Value);
            if (!otherRefs)
            {
                try { await _fileService.DeleteAsync(doc.FileId.Value, Account); }
                catch (Exception ex) { _logger.LogWarning(ex, "彻底删除文档时清理物理文件失败 FileId={FileId}", doc.FileId); }
            }
        }
    }

    /// <summary>批量将文档移入回收站。</summary>
    public async Task BatchDeleteAsync(List<long> ids)
    {
        foreach (var id in ids.Distinct()) await DeleteDocumentAsync(id);
    }

    /// <summary>批量从回收站恢复文档。</summary>
    public async Task BatchRestoreAsync(List<long> ids)
    {
        foreach (var id in ids.Distinct()) await RestoreDocumentAsync(id);
    }

    /// <summary>批量彻底删除回收站文档。</summary>
    public async Task BatchPurgeAsync(List<long> ids)
    {
        foreach (var id in ids.Distinct()) await PurgeDocumentAsync(id);
    }

    /// <summary>批量转移文档分类：逐文档校验编辑权限并更新分类。</summary>
    public async Task BatchMoveAsync(List<long> ids, long? categoryId)
    {
        if (categoryId.HasValue && !await _db.Queryable<SysDocCategory>().AnyAsync(x => x.Id == categoryId.Value && !x.IsDeleted))
            throw new BusinessException("目标分类不存在");
        var docs = await _db.Queryable<SysDocItem>().Where(x => ids.Contains(x.Id) && !x.IsDeleted).ToListAsync();
        foreach (var doc in docs)
        {
            var access = await GetAccessAsync(doc);
            if (!access.Edit) throw new BusinessException($"无权移动文档「{doc.Title}」", 403);
            doc.CategoryId = categoryId;
            doc.UpdateBy = Account;
            doc.UpdateTime = DateTime.Now;
            await _db.Updateable(doc).ExecuteCommandAsync();
        }
    }

    /// <summary>
    /// 下载单个文档内容：校验下载权限与文件存在后记录下载访问日志并返回文件流、内容类型与下载文件名。
    /// </summary>
    public async Task<FileDownloadInfo> DownloadDocumentAsync(long id)
    {
        var doc = await FindDocAsync(id);
        if (doc.IsDeleted) throw new BusinessException("文档已删除");
        var access = await GetAccessAsync(doc);
        if (!access.Download) throw new BusinessException("无权下载该文档", 403);
        if (!doc.FileId.HasValue) throw new BusinessException("文档未关联文件");
        var info = await _fileService.GetDownloadAsync(doc.FileId.Value);
        await AddVisitLogAsync(doc.Id, "download");
        return new FileDownloadInfo(info.Stream, info.ContentType, $"{doc.Title}{doc.Extension}");
    }

    /// <summary>
    /// 批量下载文档为 ZIP：校验每个文档下载权限，读取文件流写入压缩包（重名自动追加序号），记录下载访问日志。
    /// </summary>
    public async Task<(byte[] Content, string FileName)> BatchDownloadAsync(List<long> ids)
    {
        var docs = await _db.Queryable<SysDocItem>().Where(x => ids.Contains(x.Id) && !x.IsDeleted).ToListAsync();
        if (docs.Count == 0) throw new BusinessException("请选择要下载的文档");
        using var memory = new MemoryStream();
        using (var archive = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var doc in docs)
            {
                var access = await GetAccessAsync(doc);
                if (!access.Download) throw new BusinessException($"无权下载文档「{doc.Title}」", 403);
                if (!doc.FileId.HasValue) continue;
                var info = await _fileService.GetDownloadAsync(doc.FileId.Value);
                await using (info.Stream)
                {
                    var entryName = $"{doc.Title}{doc.Extension}";
                    var seq = 1;
                    while (!names.Add(entryName))
                    {
                        entryName = $"{doc.Title}({seq++}){doc.Extension}";
                    }

                    var entry = archive.CreateEntry(entryName, CompressionLevel.Fastest);
                    await using var entryStream = entry.Open();
                    await info.Stream.CopyToAsync(entryStream);
                }

                await AddVisitLogAsync(doc.Id, "download");
            }
        }

        return (memory.ToArray(), $"documents-{DateTime.Now:yyyyMMddHHmmss}.zip");
    }

    /// <summary>记录文档访问日志。</summary>
    private async Task AddVisitLogAsync(long docId, string action, long? userId = null, string? userName = null)
    {
        await _db.Insertable(new SysDocVisitLog
        {
            DocId = docId,
            UserId = userId ?? UserId,
            UserName = userName ?? DisplayName,
            Action = action,
            CreateBy = Account,
            CreateTime = DateTime.Now
        }).ExecuteCommandAsync();
    }

    /// <summary>查询指定文档的权限列表，要求文档可管理权限或为所有者/管理员。</summary>
    public async Task<List<DocPermissionDto>> GetPermissionsAsync(long docId)
    {
        var doc = await FindDocAsync(docId);
        var access = await GetAccessAsync(doc);
        if (!access.Full) throw new BusinessException("无权管理该文档权限", 403);
        var list = await _db.Queryable<SysDocPermission>().Where(x => x.DocId == docId && !x.IsDeleted).OrderBy(x => x.Id).ToListAsync();
        return list.Select(x => new DocPermissionDto
        {
            Id = x.Id, DocId = x.DocId, SubjectType = x.SubjectType, SubjectId = x.SubjectId, SubjectName = x.SubjectName,
            CanView = x.CanView == 1, CanDownload = x.CanDownload == 1, CanEdit = x.CanEdit == 1, CanDelete = x.CanDelete == 1, CanShare = x.CanShare == 1
        }).ToList();
    }

    /// <summary>保存文档权限：按主体类型与主体主键新增或覆盖权限项。</summary>
    public async Task<long> SavePermissionAsync(long docId, SaveDocPermissionRequest request)
    {
        var doc = await FindDocAsync(docId);
        var access = await GetAccessAsync(doc);
        if (!access.Full) throw new BusinessException("无权管理该文档权限", 403);
        var subjectType = request.SubjectType.Trim().ToLowerInvariant();
        if (subjectType is not ("user" or "role" or "org")) throw new BusinessException("授权主体类型仅支持 user、role 或 org");
        var subjectName = await ResolveSubjectNameAsync(subjectType, request.SubjectId);
        var entity = await _db.Queryable<SysDocPermission>()
            .Where(x => x.DocId == docId && x.SubjectType == subjectType && x.SubjectId == request.SubjectId && !x.IsDeleted)
            .FirstAsync();
        var now = DateTime.Now;
        if (entity is null)
        {
            entity = new SysDocPermission
            {
                DocId = docId, SubjectType = subjectType, SubjectId = request.SubjectId, SubjectName = subjectName,
                CreateBy = Account, CreateTime = now
            };
        }
        else
        {
            entity.UpdateBy = Account;
            entity.UpdateTime = now;
        }

        entity.SubjectName = subjectName;
        entity.CanView = request.CanView ? 1 : 0;
        entity.CanDownload = request.CanDownload ? 1 : 0;
        entity.CanEdit = request.CanEdit ? 1 : 0;
        entity.CanDelete = request.CanDelete ? 1 : 0;
        entity.CanShare = request.CanShare ? 1 : 0;
        if (entity.Id == 0) entity.Id = await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
        else await _db.Updateable(entity).ExecuteCommandAsync();
        return entity.Id;
    }

    /// <summary>按主体类型查询名称快照：user 取用户姓名，role 取角色名称，org 取机构名称。</summary>
    private async Task<string> ResolveSubjectNameAsync(string type, long subjectId)
    {
        if (type == "user")
        {
            var user = await _db.Queryable<SysUser>().ClearFilter().Where(x => x.Id == subjectId && !x.IsDeleted).FirstAsync()
                ?? throw new BusinessException("授权用户不存在");
            return string.IsNullOrWhiteSpace(user.Name) ? user.Account : user.Name;
        }

        if (type == "role")
        {
            var role = await _db.Queryable<SysRole>().Where(x => x.Id == subjectId && !x.IsDeleted).FirstAsync()
                ?? throw new BusinessException("授权角色不存在");
            return role.Name;
        }

        var org = await _db.Queryable<SysOrg>().Where(x => x.Id == subjectId && !x.IsDeleted).FirstAsync()
            ?? throw new BusinessException("授权机构不存在");
        return org.Name;
    }

    /// <summary>删除一条文档权限记录。</summary>
    public async Task DeletePermissionAsync(long permissionId)
    {
        var entity = await _db.Queryable<SysDocPermission>().Where(x => x.Id == permissionId && !x.IsDeleted).FirstAsync()
            ?? throw new BusinessException("权限记录不存在", 404);
        var doc = await FindDocAsync(entity.DocId);
        var access = await GetAccessAsync(doc);
        if (!access.Full) throw new BusinessException("无权管理该文档权限", 403);
        entity.IsDeleted = true;
        entity.UpdateBy = Account;
        entity.UpdateTime = DateTime.Now;
        await _db.Updateable(entity).ExecuteCommandAsync();
    }

    /// <summary>查询指定文档的分享列表。</summary>
    public async Task<List<DocShareDto>> GetSharesAsync(long docId)
    {
        var doc = await FindDocAsync(docId);
        var access = await GetAccessAsync(doc);
        if (!access.Full && !access.Share) throw new BusinessException("无权查看该文档分享", 403);
        var shares = await _db.Queryable<SysDocShare>().Where(x => x.DocId == docId && !x.IsDeleted)
            .OrderBy(x => x.Id, OrderByType.Desc).ToListAsync();
        return shares.Select(x => ToShareDto(x, doc.Title, false)).ToList();
    }

    /// <summary>创建文档分享：校验分享权限与权限取值，随机生成分享码并保存可选密码哈希、有效期。</summary>
    public async Task<DocShareDto> CreateShareAsync(long docId, SaveDocShareRequest request)
    {
        var doc = await FindDocAsync(docId);
        if (doc.IsDeleted) throw new BusinessException("已删除文档不可分享");
        var access = await GetAccessAsync(doc);
        if (!access.Full && !access.Share) throw new BusinessException("无权分享该文档", 403);
        var permission = string.IsNullOrWhiteSpace(request.Permission) ? "view" : request.Permission.Trim().ToLowerInvariant();
        if (permission is not ("view" or "download")) throw new BusinessException("分享权限仅支持 view 或 download");
        if (request.ExpireTime.HasValue && request.ExpireTime.Value <= DateTime.Now) throw new BusinessException("分享有效期必须晚于当前时间");
        var code = Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();
        var entity = new SysDocShare
        {
            DocId = docId,
            ShareCode = code,
            PasswordHash = string.IsNullOrWhiteSpace(request.Password) ? null : _passwordHasher.Hash(request.Password.Trim()),
            Permission = permission,
            ExpireTime = request.ExpireTime,
            AccessCount = 0,
            Status = 1,
            CreatorId = UserId,
            CreateBy = Account,
            CreateTime = DateTime.Now
        };
        entity.Id = await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
        return ToShareDto(entity, doc.Title, false);
    }

    /// <summary>取消文档分享（立即失效）：分享创建人、文档所有者或超级管理员可取消。</summary>
    public async Task CancelShareAsync(long shareId)
    {
        var share = await _db.Queryable<SysDocShare>().Where(x => x.Id == shareId && !x.IsDeleted).FirstAsync()
            ?? throw new BusinessException("分享不存在", 404);
        var doc = await FindDocAsync(share.DocId);
        if (!_currentUser.IsSuperAdmin && share.CreatorId != UserId && doc.UploaderId != UserId)
            throw new BusinessException("无权取消该分享", 403);
        share.Status = 0;
        share.UpdateBy = Account;
        share.UpdateTime = DateTime.Now;
        await _db.Updateable(share).ExecuteCommandAsync();
    }

    /// <summary>将分享实体映射为 DTO。</summary>
    private static DocShareDto ToShareDto(SysDocShare x, string docTitle, bool includeUrl)
    {
        var expired = x.ExpireTime.HasValue && x.ExpireTime.Value <= DateTime.Now;
        return new DocShareDto
        {
            Id = x.Id, DocId = x.DocId, DocTitle = docTitle, ShareCode = x.ShareCode, Permission = x.Permission,
            NeedPassword = !string.IsNullOrWhiteSpace(x.PasswordHash), ExpireTime = x.ExpireTime, AccessCount = x.AccessCount,
            Status = x.Status, IsExpired = expired, ShareUrl = $"/doc/share/{x.ShareCode}", CreateTime = x.CreateTime
        };
    }

    /// <summary>按分享码查找有效分享与文档：不存在、已取消、已过期或文档已删除时抛出业务异常。</summary>
    private async Task<(SysDocShare Share, SysDocItem Doc)> FindValidShareAsync(string code)
    {
        var share = await _db.Queryable<SysDocShare>().Where(x => x.ShareCode == code && !x.IsDeleted).FirstAsync()
            ?? throw new BusinessException("分享链接不存在", 404);
        if (share.Status != 1) throw new BusinessException("分享链接已取消");
        if (share.ExpireTime.HasValue && share.ExpireTime.Value <= DateTime.Now) throw new BusinessException("分享链接已过期");
        var doc = await _db.Queryable<SysDocItem>().Where(x => x.Id == share.DocId && !x.IsDeleted).FirstAsync()
            ?? throw new BusinessException("文档不存在或已删除");
        if (doc.Status != 1) throw new BusinessException("文档未发布，无法访问");
        return (share, doc);
    }

    /// <summary>校验分享访问密码：分享设置了密码时必须传入且通过哈希校验。</summary>
    private void ValidateSharePassword(SysDocShare share, string? password)
    {
        if (string.IsNullOrWhiteSpace(share.PasswordHash)) return;
        if (string.IsNullOrWhiteSpace(password) || !_passwordHasher.Verify(password.Trim(), share.PasswordHash))
            throw new BusinessException("访问密码错误");
    }

    /// <summary>查询公开分享信息：返回文档标题、文件名、权限与是否需要密码，不校验密码以便页面展示输入框。</summary>
    public async Task<DocSharePublicDto> GetPublicShareInfoAsync(string code)
    {
        var (share, doc) = await FindValidShareAsync(code);
        return new DocSharePublicDto
        {
            Id = share.Id, DocTitle = doc.Title, FileName = doc.FileName, Extension = doc.Extension,
            Permission = share.Permission, NeedPassword = !string.IsNullOrWhiteSpace(share.PasswordHash),
            ExpireTime = share.ExpireTime, AccessCount = share.AccessCount
        };
    }

    /// <summary>
    /// 公开访问分享内容：校验密码与分享权限，累计访问次数并写入匿名访问日志；
    /// download=true 时要求分享权限为 download，否则仅允许在线预览返回内联文件流。
    /// </summary>
    public async Task<FileDownloadInfo> OpenPublicShareAsync(string code, string? password, bool download)
    {
        var (share, doc) = await FindValidShareAsync(code);
        ValidateSharePassword(share, password);
        if (download && share.Permission != "download") throw new BusinessException("该分享仅支持在线查看，不允许下载");
        if (!doc.FileId.HasValue) throw new BusinessException("文档未关联文件");
        var info = await _fileService.GetDownloadAsync(doc.FileId.Value);
        share.AccessCount += 1;
        share.UpdateTime = DateTime.Now;
        await _db.Updateable(share).ExecuteCommandAsync();
        await AddVisitLogAsync(doc.Id, download ? "download" : "share", 0, "匿名分享访问");
        return new FileDownloadInfo(info.Stream, info.ContentType, $"{doc.Title}{doc.Extension}");
    }

    /// <summary>
    /// 查询文档统计报表：文档总数/总大小/今日上传/今日访问/有效分享/回收站数量，以及按文件类型和分类聚合明细。
    /// </summary>
    public async Task<DocStatsDto> GetStatsAsync()
    {
        var docs = await _db.Queryable<SysDocItem>().Where(x => !x.IsDeleted).ToListAsync();
        var recycleCount = await _db.Queryable<SysDocItem>().Where(x => x.IsDeleted).CountAsync();
        var today = DateTime.Today;
        var todayUploads = docs.Count(x => x.CreateTime >= today);
        var todayVisits = await _db.Queryable<SysDocVisitLog>().Where(x => !x.IsDeleted && x.CreateTime >= today).CountAsync();
        var shareCount = await _db.Queryable<SysDocShare>().Where(x => !x.IsDeleted && x.Status == 1).CountAsync();
        var categories = await _db.Queryable<SysDocCategory>().Where(x => !x.IsDeleted).ToListAsync();
        var categoryMap = categories.ToDictionary(x => x.Id, x => x.Name);
        return new DocStatsDto
        {
            TotalCount = docs.Count,
            TotalSize = docs.Sum(x => x.FileSize),
            TodayUploads = todayUploads,
            TodayVisits = todayVisits,
            ShareCount = shareCount,
            RecycleCount = recycleCount,
            ByType = docs.GroupBy(x => string.IsNullOrWhiteSpace(x.FileType) ? "other" : x.FileType)
                .Select(g => new DocStatItemDto { Name = g.Key, Count = g.Count(), Size = g.Sum(x => x.FileSize) })
                .OrderByDescending(x => x.Count).ToList(),
            ByCategory = docs.GroupBy(x => x.CategoryId.HasValue && categoryMap.ContainsKey(x.CategoryId.Value) ? categoryMap[x.CategoryId.Value] : "未分类")
                .Select(g => new DocStatItemDto { Name = g.Key, Count = g.Count(), Size = g.Sum(x => x.FileSize) })
                .OrderByDescending(x => x.Count).ToList()
        };
    }
}
