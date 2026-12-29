using System.ComponentModel.DataAnnotations;

namespace LunarXanadu.Core.Dtos;

#region 用户导入导出

public class UserImportErrorDto
{
    public int RowNumber { get; set; }
    public string Account { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
}

public class UserImportResultDto
{
    public int Total { get; set; }
    public int SuccessCount { get; set; }
    public int FailedCount { get; set; }
    public List<UserImportErrorDto> Errors { get; set; } = [];
}

#endregion

#region 平台工具

public class PlatformIdBatchDto
{
    public string WorkerId { get; set; } = string.Empty;
    public string DatacenterId { get; set; } = string.Empty;
    public List<string> Ids { get; set; } = [];
}

public class PlatformRemoteRequest
{
    [Required(ErrorMessage = "请求路径不能为空")]
    [StringLength(256, ErrorMessage = "请求路径长度不能超过 256")]
    public string Path { get; set; } = "health";

    [RegularExpression("^(GET|POST|PUT|DELETE)$", ErrorMessage = "请求方法仅支持 GET/POST/PUT/DELETE")]
    public string Method { get; set; } = "GET";
}

public class PlatformRemoteResultDto
{
    public bool Success { get; set; }
    public int StatusCode { get; set; }
    public string? Body { get; set; }
    public string? Error { get; set; }
}

#endregion

#region 代码生成

public class CodeGenTableDto
{
    public string TableName { get; set; } = string.Empty;
    public int ColumnCount { get; set; }
    public string EntityNameSuggestion { get; set; } = string.Empty;
}

public class CodeGenColumnDto
{
    public string ColumnName { get; set; } = string.Empty;
    public string DataType { get; set; } = string.Empty;
    public bool IsNullable { get; set; }
    public bool IsPrimaryKey { get; set; }
}

public class CodeGenRequest
{
    [Required(ErrorMessage = "表名不能为空")]
    [StringLength(128, ErrorMessage = "表名长度不能超过 128")]
    public string TableName { get; set; } = string.Empty;

    [Required(ErrorMessage = "实体名不能为空")]
    [RegularExpression("^[A-Z][A-Za-z0-9]{1,63}$", ErrorMessage = "实体名需为 PascalCase 且以大写字母开头，仅包含字母和数字")]
    public string EntityName { get; set; } = string.Empty;

    [Required(ErrorMessage = "模块名不能为空")]
    [RegularExpression("^[a-z][a-z0-9_]{1,31}$", ErrorMessage = "模块名需为小写字母开头，仅包含小写字母、数字和下划线")]
    public string ModuleName { get; set; } = string.Empty;

    [Required(ErrorMessage = "菜单名称不能为空")]
    [StringLength(64, ErrorMessage = "菜单名称长度不能超过 64")]
    public string MenuName { get; set; } = string.Empty;

    public long? ParentMenuId { get; set; }
}

public class CodeGenFileDto
{
    public string Path { get; set; } = string.Empty;
    public string Language { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
}

public class CodeGenResultDto
{
    public string TableName { get; set; } = string.Empty;
    public string EntityName { get; set; } = string.Empty;
    public string ModuleName { get; set; } = string.Empty;
    public List<CodeGenFileDto> Files { get; set; } = [];
    public string MenuSql { get; set; } = string.Empty;
    public long HistoryId { get; set; }
}

public class CodeGenHistoryDto
{
    public long Id { get; set; }
    public string TableName { get; set; } = string.Empty;
    public string EntityName { get; set; } = string.Empty;
    public string ModuleName { get; set; } = string.Empty;
    public int FileCount { get; set; }
    public string CreateBy { get; set; } = string.Empty;
    public DateTime CreateTime { get; set; }
}

#endregion
