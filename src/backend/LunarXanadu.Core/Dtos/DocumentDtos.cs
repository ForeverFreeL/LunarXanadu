// ------------------------------------------------------------
// 文件说明：核心 DTO——文档中心接口请求与响应模型（DocumentDtos.cs）
// 主要职责：定义文档分类、标签、文档记录、文档权限、分享、访问统计与回收站相关 DTO，
//           供 DocumentsController 与 DocumentService 在文档中心页面与公开分享页复用。
// ------------------------------------------------------------
using System.ComponentModel.DataAnnotations;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Core.Dtos;

/// <summary>文档分类响应模型：包含父子层级、编码、颜色、排序、描述与文档数量。</summary>
public class DocCategoryDto
{
    /// <summary>分类主键。</summary>
    public long Id { get; set; }
    /// <summary>父分类主键，0 表示顶级分类。</summary>
    public long ParentId { get; set; }
    /// <summary>分类名称。</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>分类编码。</summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>分类颜色。</summary>
    public string? Color { get; set; }
    /// <summary>排序号。</summary>
    public int SortNo { get; set; }
    /// <summary>分类描述。</summary>
    public string? Description { get; set; }
    /// <summary>该分类下（含子分类）未删除文档数量。</summary>
    public int DocCount { get; set; }
    /// <summary>子分类列表，用于树形展示。</summary>
    public List<DocCategoryDto> Children { get; set; } = [];
}

/// <summary>新增或编辑文档分类请求体。</summary>
public class SaveDocCategoryRequest
{
    /// <summary>父分类主键，0 表示顶级分类。</summary>
    public long ParentId { get; set; }
    /// <summary>分类名称，必填，最长 64 字符。</summary>
    [Required(ErrorMessage = "分类名称不能为空")]
    [StringLength(64, ErrorMessage = "分类名称长度不能超过 64")]
    public string Name { get; set; } = string.Empty;
    /// <summary>分类编码，必填，最长 64 字符，仅字母数字下划线短横线。</summary>
    [Required(ErrorMessage = "分类编码不能为空")]
    [StringLength(64, ErrorMessage = "分类编码长度不能超过 64")]
    [RegularExpression("^[a-zA-Z0-9_-]+$", ErrorMessage = "分类编码只能包含字母、数字、下划线和短横线")]
    public string Code { get; set; } = string.Empty;
    /// <summary>分类颜色。</summary>
    [StringLength(32, ErrorMessage = "分类颜色长度不能超过 32")]
    public string? Color { get; set; }
    /// <summary>排序号。</summary>
    public int SortNo { get; set; }
    /// <summary>分类描述，最长 500 字符。</summary>
    [StringLength(500, ErrorMessage = "分类描述长度不能超过 500")]
    public string? Description { get; set; }
}

/// <summary>文档分类修改记录响应模型。</summary>
public class DocCategoryLogDto
{
    /// <summary>记录主键。</summary>
    public long Id { get; set; }
    /// <summary>分类主键。</summary>
    public long CategoryId { get; set; }
    /// <summary>操作类型：create/update/delete。</summary>
    public string Action { get; set; } = string.Empty;
    /// <summary>修改内容摘要。</summary>
    public string? Detail { get; set; }
    /// <summary>操作人显示名称。</summary>
    public string OperatorName { get; set; } = string.Empty;
    /// <summary>操作时间。</summary>
    public DateTime CreateTime { get; set; }
}

/// <summary>文档标签响应模型。</summary>
public class DocTagDto
{
    /// <summary>标签主键。</summary>
    public long Id { get; set; }
    /// <summary>标签名称。</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>标签颜色。</summary>
    public string? Color { get; set; }
    /// <summary>被引用次数。</summary>
    public int UseCount { get; set; }
}

/// <summary>新增或编辑文档标签请求体。</summary>
public class SaveDocTagRequest
{
    /// <summary>标签名称，必填，最长 64 字符。</summary>
    [Required(ErrorMessage = "标签名称不能为空")]
    [StringLength(64, ErrorMessage = "标签名称长度不能超过 64")]
    public string Name { get; set; } = string.Empty;
    /// <summary>标签颜色。</summary>
    [StringLength(32, ErrorMessage = "标签颜色长度不能超过 32")]
    public string? Color { get; set; }
}

/// <summary>文档分页查询条件：支持分类（含子分类）、标签、状态、文件类型、关键字与回收站查询。</summary>
public class DocItemQuery : PagedQuery
{
    /// <summary>分类主键，查询时自动包含全部子分类。</summary>
    public long? CategoryId { get; set; }
    /// <summary>标签主键。</summary>
    public long? TagId { get; set; }
    /// <summary>文档状态：0 草稿、1 已发布。</summary>
    public int? Status { get; set; }
    /// <summary>文件类型分组：office/excel/ppt/image/pdf/media/other。</summary>
    public string? FileType { get; set; }
    /// <summary>是否查询回收站（已删除文档），默认 false。</summary>
    public bool Recycle { get; set; }
}

/// <summary>文档列表/详情响应模型，包含文件元数据、分类名称、标签列表与当前用户操作权限。</summary>
public class DocItemDto
{
    /// <summary>文档主键。</summary>
    public long Id { get; set; }
    /// <summary>文档编号。</summary>
    public string DocNo { get; set; } = string.Empty;
    /// <summary>文档标题。</summary>
    public string Title { get; set; } = string.Empty;
    /// <summary>文档说明。</summary>
    public string? Description { get; set; }
    /// <summary>所属分类主键。</summary>
    public long? CategoryId { get; set; }
    /// <summary>所属分类名称。</summary>
    public string? CategoryName { get; set; }
    /// <summary>关联文件主键。</summary>
    public long? FileId { get; set; }
    /// <summary>文件原始名称。</summary>
    public string FileName { get; set; } = string.Empty;
    /// <summary>文件大小（字节）。</summary>
    public long FileSize { get; set; }
    /// <summary>文件扩展名。</summary>
    public string Extension { get; set; } = string.Empty;
    /// <summary>文件类型分组。</summary>
    public string FileType { get; set; } = "other";
    /// <summary>文档状态：0 草稿、1 已发布。</summary>
    public int Status { get; set; }
    /// <summary>上传人用户主键。</summary>
    public long UploaderId { get; set; }
    /// <summary>上传人显示名称。</summary>
    public string UploaderName { get; set; } = string.Empty;
    /// <summary>备注。</summary>
    public string? Remark { get; set; }
    /// <summary>创建时间。</summary>
    public DateTime CreateTime { get; set; }
    /// <summary>更新时间。</summary>
    public DateTime? UpdateTime { get; set; }
    /// <summary>标签列表。</summary>
    public List<DocTagDto> Tags { get; set; } = [];
    /// <summary>当前用户是否可编辑。</summary>
    public bool CanEdit { get; set; }
    /// <summary>当前用户是否可删除。</summary>
    public bool CanDelete { get; set; }
    /// <summary>当前用户是否可下载。</summary>
    public bool CanDownload { get; set; }
    /// <summary>当前用户是否可分享。</summary>
    public bool CanShare { get; set; }
    /// <summary>当前用户是否可管理权限。</summary>
    public bool CanManagePermission { get; set; }
    /// <summary>是否处于回收站。</summary>
    public bool IsDeleted { get; set; }
}

/// <summary>上传/创建或编辑文档元数据请求体。</summary>
public class SaveDocItemRequest
{
    /// <summary>文档标题，必填，最长 200 字符。</summary>
    [Required(ErrorMessage = "文档标题不能为空")]
    [StringLength(200, ErrorMessage = "文档标题长度不能超过 200")]
    public string Title { get; set; } = string.Empty;
    /// <summary>文档说明，最长 500 字符。</summary>
    [StringLength(500, ErrorMessage = "文档说明长度不能超过 500")]
    public string? Description { get; set; }
    /// <summary>所属分类主键，可空。</summary>
    public long? CategoryId { get; set; }
    /// <summary>关联文件主键（新建必填，编辑时留空保持原文件）。</summary>
    public long? FileId { get; set; }
    /// <summary>文档状态：0 草稿、1 已发布，默认 1。</summary>
    [Range(0, 1, ErrorMessage = "状态仅支持 0（草稿）或 1（已发布）")]
    public int Status { get; set; } = 1;
    /// <summary>标签主键列表。</summary>
    public List<long>? TagIds { get; set; }
    /// <summary>备注，最长 500 字符。</summary>
    [StringLength(500, ErrorMessage = "备注长度不能超过 500")]
    public string? Remark { get; set; }
}

/// <summary>文档批量操作请求体：批量删除/恢复/彻底删除/移动分类/下载。</summary>
public class DocBatchRequest
{
    /// <summary>文档主键列表，必填。</summary>
    [Required(ErrorMessage = "请选择文档")]
    public List<long> Ids { get; set; } = [];
    /// <summary>批量移动分类时的目标分类主键。</summary>
    public long? CategoryId { get; set; }
}

/// <summary>文档权限响应模型。</summary>
public class DocPermissionDto
{
    /// <summary>权限记录主键。</summary>
    public long Id { get; set; }
    /// <summary>文档主键。</summary>
    public long DocId { get; set; }
    /// <summary>授权主体类型：user/role/org。</summary>
    public string SubjectType { get; set; } = "user";
    /// <summary>授权主体主键。</summary>
    public long SubjectId { get; set; }
    /// <summary>授权主体名称快照。</summary>
    public string SubjectName { get; set; } = string.Empty;
    /// <summary>是否允许查看。</summary>
    public bool CanView { get; set; }
    /// <summary>是否允许下载。</summary>
    public bool CanDownload { get; set; }
    /// <summary>是否允许编辑。</summary>
    public bool CanEdit { get; set; }
    /// <summary>是否允许删除。</summary>
    public bool CanDelete { get; set; }
    /// <summary>是否允许分享。</summary>
    public bool CanShare { get; set; }
}

/// <summary>保存文档权限请求体：可为文档批量设置用户/角色/组织权限。</summary>
public class SaveDocPermissionRequest
{
    /// <summary>授权主体类型：user/role/org。</summary>
    [Required(ErrorMessage = "授权主体类型不能为空")]
    public string SubjectType { get; set; } = "user";
    /// <summary>授权主体主键。</summary>
    [Range(1, long.MaxValue, ErrorMessage = "授权主体不能为空")]
    public long SubjectId { get; set; }
    /// <summary>是否允许查看。</summary>
    public bool CanView { get; set; } = true;
    /// <summary>是否允许下载。</summary>
    public bool CanDownload { get; set; } = true;
    /// <summary>是否允许编辑。</summary>
    public bool CanEdit { get; set; }
    /// <summary>是否允许删除。</summary>
    public bool CanDelete { get; set; }
    /// <summary>是否允许分享。</summary>
    public bool CanShare { get; set; }
}

/// <summary>文档分享响应模型，用于分享管理列表展示。</summary>
public class DocShareDto
{
    /// <summary>分享主键。</summary>
    public long Id { get; set; }
    /// <summary>文档主键。</summary>
    public long DocId { get; set; }
    /// <summary>文档标题。</summary>
    public string DocTitle { get; set; } = string.Empty;
    /// <summary>分享码。</summary>
    public string ShareCode { get; set; } = string.Empty;
    /// <summary>分享权限：view/download。</summary>
    public string Permission { get; set; } = "view";
    /// <summary>是否需要访问密码。</summary>
    public bool NeedPassword { get; set; }
    /// <summary>过期时间，为空表示长期有效。</summary>
    public DateTime? ExpireTime { get; set; }
    /// <summary>访问次数。</summary>
    public int AccessCount { get; set; }
    /// <summary>状态：1 有效、0 已取消。</summary>
    public int Status { get; set; }
    /// <summary>是否已过期。</summary>
    public bool IsExpired { get; set; }
    /// <summary>分享访问地址（前端路由）。</summary>
    public string ShareUrl { get; set; } = string.Empty;
    /// <summary>创建时间。</summary>
    public DateTime CreateTime { get; set; }
}

/// <summary>创建文档分享请求体。</summary>
public class SaveDocShareRequest
{
    /// <summary>文档主键（兼容保留字段，实际以路径参数文档主键为准）。</summary>
    public long DocId { get; set; }
    /// <summary>访问密码，可选；传入时保存哈希。</summary>
    [StringLength(64, ErrorMessage = "访问密码长度不能超过 64")]
    public string? Password { get; set; }
    /// <summary>分享权限：view 仅查看、download 可下载，默认 view。</summary>
    public string Permission { get; set; } = "view";
    /// <summary>有效期截止时间，为空表示长期有效。</summary>
    public DateTime? ExpireTime { get; set; }
}

/// <summary>公开分享访问信息模型（无需登录，按分享码查询）。</summary>
public class DocSharePublicDto
{
    /// <summary>分享主键。</summary>
    public long Id { get; set; }
    /// <summary>文档标题。</summary>
    public string DocTitle { get; set; } = string.Empty;
    /// <summary>文件名称。</summary>
    public string FileName { get; set; } = string.Empty;
    /// <summary>文件扩展名。</summary>
    public string Extension { get; set; } = string.Empty;
    /// <summary>分享权限：view/download。</summary>
    public string Permission { get; set; } = "view";
    /// <summary>是否需要访问密码。</summary>
    public bool NeedPassword { get; set; }
    /// <summary>过期时间。</summary>
    public DateTime? ExpireTime { get; set; }
    /// <summary>访问次数。</summary>
    public int AccessCount { get; set; }
}

/// <summary>文档统计项（按类型或分类聚合）。</summary>
public class DocStatItemDto
{
    /// <summary>分组名称（文件类型标识或分类名称）。</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>文档数量。</summary>
    public int Count { get; set; }
    /// <summary>文档总大小（字节）。</summary>
    public long Size { get; set; }
}

/// <summary>文档统计报表响应模型：总览指标与按类型/分类聚合。</summary>
public class DocStatsDto
{
    /// <summary>文档总数（未删除）。</summary>
    public int TotalCount { get; set; }
    /// <summary>文档总大小（字节）。</summary>
    public long TotalSize { get; set; }
    /// <summary>今日上传数量。</summary>
    public int TodayUploads { get; set; }
    /// <summary>今日访问次数。</summary>
    public int TodayVisits { get; set; }
    /// <summary>有效分享数量。</summary>
    public int ShareCount { get; set; }
    /// <summary>回收站文档数量。</summary>
    public int RecycleCount { get; set; }
    /// <summary>按文件类型统计。</summary>
    public List<DocStatItemDto> ByType { get; set; } = [];
    /// <summary>按分类统计。</summary>
    public List<DocStatItemDto> ByCategory { get; set; } = [];
}
