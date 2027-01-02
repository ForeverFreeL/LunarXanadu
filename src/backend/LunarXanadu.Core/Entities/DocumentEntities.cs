// ------------------------------------------------------------
// 文件说明：核心实体——文档中心数据表模型（DocumentEntities.cs）
// 主要职责：定义文档分类、标签、文档元数据、标签关联、权限、分享、访问日志与分类修改记录实体，
//           支撑文档分类树、多标签、草稿发布、回收站、按用户/角色/组织授权与分享访问统计。
// ------------------------------------------------------------
using SqlSugar;

namespace LunarXanadu.Core.Entities;

/// <summary>文档分类（sys_doc_category）：支持无限层级、分类编码、颜色、排序与描述。</summary>
[SugarTable("sys_doc_category")]
[SugarIndex("ix_sys_doc_category_parent", nameof(ParentId), OrderByType.Asc, nameof(SortNo), OrderByType.Asc)]
public class SysDocCategory : EntityBase
{
    /// <summary>父分类主键，0 表示顶级分类。</summary>
    [SugarColumn(ColumnName = "parent_id", IsNullable = false)]
    public long ParentId { get; set; }

    /// <summary>分类名称，最长 64 字符。</summary>
    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>分类编码，同租户内唯一，最长 64 字符。</summary>
    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    /// <summary>分类标识颜色（十六进制或主题色名称）。</summary>
    [SugarColumn(ColumnName = "color", Length = 32, IsNullable = true)]
    public string? Color { get; set; }

    /// <summary>同级排序号，数值越小越靠前。</summary>
    [SugarColumn(ColumnName = "sort_no", IsNullable = false)]
    public int SortNo { get; set; }

    /// <summary>分类描述，最多 500 字符。</summary>
    [SugarColumn(ColumnName = "description", Length = 500, IsNullable = true)]
    public string? Description { get; set; }
}

/// <summary>文档标签（sys_doc_tag）：用于文档横向多标签归类，记录标签颜色与使用次数。</summary>
[SugarTable("sys_doc_tag")]
[SugarIndex("ix_sys_doc_tag_name", nameof(Name), OrderByType.Asc)]
public class SysDocTag : EntityBase
{
    /// <summary>标签名称，最长 64 字符。</summary>
    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>标签颜色。</summary>
    [SugarColumn(ColumnName = "color", Length = 32, IsNullable = true)]
    public string? Color { get; set; }

    /// <summary>标签被文档引用的次数。</summary>
    [SugarColumn(ColumnName = "use_count", IsNullable = false)]
    public int UseCount { get; set; }
}

/// <summary>文档元数据（sys_doc_item）：关联 sys_file 文件内容，保存编号、标题、分类、标签关系、类型、状态与上传人。</summary>
[SugarTable("sys_doc_item")]
[SugarIndex("ix_sys_doc_item_scope", nameof(TenantId), OrderByType.Asc, nameof(CategoryId), OrderByType.Asc, nameof(Status), OrderByType.Asc, nameof(IsDeleted), OrderByType.Asc)]
[SugarIndex("ix_sys_doc_item_uploader", nameof(UploaderId), OrderByType.Asc, nameof(CreateTime), OrderByType.Asc)]
public class SysDocItem : EntityBase
{
    /// <summary>文档编号（DOC-yyyyMMdd-流水号），同租户内唯一。</summary>
    [SugarColumn(ColumnName = "doc_no", Length = 64, IsNullable = false)]
    public string DocNo { get; set; } = string.Empty;

    /// <summary>文档标题/显示名称，最长 200 字符。</summary>
    [SugarColumn(ColumnName = "title", Length = 200, IsNullable = false)]
    public string Title { get; set; } = string.Empty;

    /// <summary>文档说明，最多 500 字符。</summary>
    [SugarColumn(ColumnName = "description", Length = 500, IsNullable = true)]
    public string? Description { get; set; }

    /// <summary>所属分类主键，可空表示未分类。</summary>
    [SugarColumn(ColumnName = "category_id", IsNullable = true)]
    public long? CategoryId { get; set; }

    /// <summary>关联文件主键（sys_file.id），可空表示仅元数据占位。</summary>
    [SugarColumn(ColumnName = "file_id", IsNullable = true)]
    public long? FileId { get; set; }

    /// <summary>文件原始名称快照。</summary>
    [SugarColumn(ColumnName = "file_name", Length = 256, IsNullable = false)]
    public string FileName { get; set; } = string.Empty;

    /// <summary>文件字节大小。</summary>
    [SugarColumn(ColumnName = "file_size", IsNullable = false)]
    public long FileSize { get; set; }

    /// <summary>文件扩展名（带点小写）。</summary>
    [SugarColumn(ColumnName = "extension", Length = 32, IsNullable = false)]
    public string Extension { get; set; } = string.Empty;

    /// <summary>文件类型分组：office/excel/ppt/image/pdf/media/other。</summary>
    [SugarColumn(ColumnName = "file_type", Length = 32, IsNullable = false)]
    public string FileType { get; set; } = "other";

    /// <summary>文档状态：0 草稿、1 已发布。</summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    /// <summary>上传人用户主键。</summary>
    [SugarColumn(ColumnName = "uploader_id", IsNullable = false)]
    public long UploaderId { get; set; }

    /// <summary>上传人显示姓名快照。</summary>
    [SugarColumn(ColumnName = "uploader_name", Length = 64, IsNullable = false)]
    public string UploaderName { get; set; } = string.Empty;

    /// <summary>备注，最多 500 字符。</summary>
    [SugarColumn(ColumnName = "remark", Length = 500, IsNullable = true)]
    public string? Remark { get; set; }
}

/// <summary>文档标签关联（sys_doc_tag_rel）：建立文档与标签的多对多关系。</summary>
[SugarTable("sys_doc_tag_rel")]
[SugarIndex("ix_sys_doc_tag_rel_doc", nameof(DocId), OrderByType.Asc, nameof(TagId), OrderByType.Asc)]
public class SysDocTagRel : EntityBase
{
    /// <summary>文档主键。</summary>
    [SugarColumn(ColumnName = "doc_id", IsNullable = false)]
    public long DocId { get; set; }

    /// <summary>标签主键。</summary>
    [SugarColumn(ColumnName = "tag_id", IsNullable = false)]
    public long TagId { get; set; }
}

/// <summary>文档权限（sys_doc_permission）：按用户/角色/组织授予文档查看、下载、编辑、删除、分享权限。</summary>
[SugarTable("sys_doc_permission")]
[SugarIndex("ix_sys_doc_permission_doc", nameof(DocId), OrderByType.Asc, nameof(SubjectType), OrderByType.Asc, nameof(SubjectId), OrderByType.Asc)]
public class SysDocPermission : EntityBase
{
    /// <summary>文档主键。</summary>
    [SugarColumn(ColumnName = "doc_id", IsNullable = false)]
    public long DocId { get; set; }

    /// <summary>授权主体类型：user/role/org。</summary>
    [SugarColumn(ColumnName = "subject_type", Length = 16, IsNullable = false)]
    public string SubjectType { get; set; } = "user";

    /// <summary>授权主体主键（用户、角色或机构 ID）。</summary>
    [SugarColumn(ColumnName = "subject_id", IsNullable = false)]
    public long SubjectId { get; set; }

    /// <summary>授权主体名称快照。</summary>
    [SugarColumn(ColumnName = "subject_name", Length = 128, IsNullable = false)]
    public string SubjectName { get; set; } = string.Empty;

    /// <summary>是否允许查看。</summary>
    [SugarColumn(ColumnName = "can_view", IsNullable = false)]
    public int CanView { get; set; } = 1;

    /// <summary>是否允许下载。</summary>
    [SugarColumn(ColumnName = "can_download", IsNullable = false)]
    public int CanDownload { get; set; } = 1;

    /// <summary>是否允许编辑。</summary>
    [SugarColumn(ColumnName = "can_edit", IsNullable = false)]
    public int CanEdit { get; set; }

    /// <summary>是否允许删除。</summary>
    [SugarColumn(ColumnName = "can_delete", IsNullable = false)]
    public int CanDelete { get; set; }

    /// <summary>是否允许分享。</summary>
    [SugarColumn(ColumnName = "can_share", IsNullable = false)]
    public int CanShare { get; set; }
}

/// <summary>文档分享（sys_doc_share）：分享链接/分享码、可选访问密码、有效期、访问权限与访问次数。</summary>
[SugarTable("sys_doc_share")]
[SugarIndex("ix_sys_doc_share_code", nameof(ShareCode), OrderByType.Asc)]
[SugarIndex("ix_sys_doc_share_doc", nameof(DocId), OrderByType.Asc, nameof(Status), OrderByType.Asc)]
public class SysDocShare : EntityBase
{
    /// <summary>关联文档主键。</summary>
    [SugarColumn(ColumnName = "doc_id", IsNullable = false)]
    public long DocId { get; set; }

    /// <summary>分享码（随机唯一字符串），用于公开访问链接。</summary>
    [SugarColumn(ColumnName = "share_code", Length = 64, IsNullable = false)]
    public string ShareCode { get; set; } = string.Empty;

    /// <summary>访问密码哈希（可选），为空表示无需密码。</summary>
    [SugarColumn(ColumnName = "password_hash", Length = 256, IsNullable = true)]
    public string? PasswordHash { get; set; }

    /// <summary>分享访问权限：view 仅查看、download 可下载。</summary>
    [SugarColumn(ColumnName = "permission", Length = 16, IsNullable = false)]
    public string Permission { get; set; } = "view";

    /// <summary>分享有效期截止时间，为空表示长期有效。</summary>
    [SugarColumn(ColumnName = "expire_time", IsNullable = true)]
    public DateTime? ExpireTime { get; set; }

    /// <summary>累计访问次数。</summary>
    [SugarColumn(ColumnName = "access_count", IsNullable = false)]
    public int AccessCount { get; set; }

    /// <summary>分享状态：1 有效、0 已取消。</summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    /// <summary>创建人用户主键，用于取消分享权限校验。</summary>
    [SugarColumn(ColumnName = "creator_id", IsNullable = false)]
    public long CreatorId { get; set; }
}

/// <summary>文档访问日志（sys_doc_visit_log）：记录查看、下载与分享访问行为，用于今日访问统计。</summary>
[SugarTable("sys_doc_visit_log")]
[SugarIndex("ix_sys_doc_visit_log_doc", nameof(DocId), OrderByType.Asc, nameof(CreateTime), OrderByType.Asc)]
public class SysDocVisitLog : EntityBase
{
    /// <summary>文档主键。</summary>
    [SugarColumn(ColumnName = "doc_id", IsNullable = false)]
    public long DocId { get; set; }

    /// <summary>访问用户主键，匿名分享访问为 0。</summary>
    [SugarColumn(ColumnName = "user_id", IsNullable = false)]
    public long UserId { get; set; }

    /// <summary>访问用户显示名称。</summary>
    [SugarColumn(ColumnName = "user_name", Length = 64, IsNullable = false)]
    public string UserName { get; set; } = string.Empty;

    /// <summary>访问动作：view 查看、download 下载、share 分享访问。</summary>
    [SugarColumn(ColumnName = "action", Length = 16, IsNullable = false)]
    public string Action { get; set; } = "view";
}

/// <summary>文档分类修改记录（sys_doc_category_log）：记录分类创建、编辑、删除操作与操作人。</summary>
[SugarTable("sys_doc_category_log")]
[SugarIndex("ix_sys_doc_category_log_cat", nameof(CategoryId), OrderByType.Asc, nameof(CreateTime), OrderByType.Asc)]
public class SysDocCategoryLog : EntityBase
{
    /// <summary>分类主键。</summary>
    [SugarColumn(ColumnName = "category_id", IsNullable = false)]
    public long CategoryId { get; set; }

    /// <summary>操作类型：create/update/delete。</summary>
    [SugarColumn(ColumnName = "action", Length = 32, IsNullable = false)]
    public string Action { get; set; } = string.Empty;

    /// <summary>修改摘要描述。</summary>
    [SugarColumn(ColumnName = "detail", Length = 500, IsNullable = true)]
    public string? Detail { get; set; }

    /// <summary>操作人显示名称。</summary>
    [SugarColumn(ColumnName = "operator_name", Length = 64, IsNullable = false)]
    public string OperatorName { get; set; } = string.Empty;
}
