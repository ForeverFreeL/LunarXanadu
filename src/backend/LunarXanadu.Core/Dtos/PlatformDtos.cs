// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Dtos/PlatformDtos.cs（核心领域模型、DTO、通用配置与抽象接口）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.ComponentModel.DataAnnotations;

namespace LunarXanadu.Core.Dtos;

#region 用户导入导出

/// <summary>
/// UserImportErrorDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/PlatformDtos.cs）
/// </summary>
public class UserImportErrorDto
{
    /// <summary>
    /// RowNumber 属性：RowNumber
    /// </summary>
    public int RowNumber { get; set; }
    /// <summary>
    /// Account 属性：账号
    /// </summary>
    public string Account { get; set; } = string.Empty;
    /// <summary>
    /// Message 属性：消息
    /// </summary>
    public string Message { get; set; } = string.Empty;
}

/// <summary>
/// UserImportResultDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/PlatformDtos.cs）
/// </summary>
public class UserImportResultDto
{
    /// <summary>
    /// Total 属性：总数
    /// </summary>
    public int Total { get; set; }
    /// <summary>
    /// SuccessCount 属性：成功数量
    /// </summary>
    public int SuccessCount { get; set; }
    /// <summary>
    /// FailedCount 属性：失败数量
    /// </summary>
    public int FailedCount { get; set; }
    /// <summary>
    /// Errors 属性：错误
    /// </summary>
    public List<UserImportErrorDto> Errors { get; set; } = [];
}

#endregion

#region 平台工具

/// <summary>
/// PlatformIdBatchDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/PlatformDtos.cs）
/// </summary>
public class PlatformIdBatchDto
{
    /// <summary>
    /// WorkerId 属性：Worker 编号
    /// </summary>
    public string WorkerId { get; set; } = string.Empty;
    /// <summary>
    /// DatacenterId 属性：Datacenter 编号
    /// </summary>
    public string DatacenterId { get; set; } = string.Empty;
    /// <summary>
    /// Ids 属性：编号列表
    /// </summary>
    public List<string> Ids { get; set; } = [];
}

/// <summary>
/// PlatformRemoteRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/PlatformDtos.cs）
/// </summary>
public class PlatformRemoteRequest
{
    /// <summary>
    /// Path 属性：路径
    /// </summary>
    [Required(ErrorMessage = "请求路径不能为空")]
    [StringLength(256, ErrorMessage = "请求路径长度不能超过 256")]
    public string Path { get; set; } = "health";

    /// <summary>
    /// Method 属性：Method
    /// </summary>
    [RegularExpression("^(GET|POST|PUT|DELETE)$", ErrorMessage = "请求方法仅支持 GET/POST/PUT/DELETE")]
    public string Method { get; set; } = "GET";
}

/// <summary>
/// PlatformRemoteResultDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/PlatformDtos.cs）
/// </summary>
public class PlatformRemoteResultDto
{
    /// <summary>
    /// Success 属性：成功
    /// </summary>
    public bool Success { get; set; }
    /// <summary>
    /// StatusCode 属性：状态编码
    /// </summary>
    public int StatusCode { get; set; }
    /// <summary>
    /// Body 属性：Body
    /// </summary>
    public string? Body { get; set; }
    /// <summary>
    /// Error 属性：错误
    /// </summary>
    public string? Error { get; set; }
}

#endregion

#region 代码生成

/// <summary>
/// CodeGenTableDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/PlatformDtos.cs）
/// </summary>
public class CodeGenTableDto
{
    /// <summary>
    /// TableName 属性：表名称
    /// </summary>
    public string TableName { get; set; } = string.Empty;
    /// <summary>
    /// ColumnCount 属性：列数量
    /// </summary>
    public int ColumnCount { get; set; }
    /// <summary>
    /// EntityNameSuggestion 属性：实体名称 Suggestion
    /// </summary>
    public string EntityNameSuggestion { get; set; } = string.Empty;
}

/// <summary>
/// CodeGenColumnDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/PlatformDtos.cs）
/// </summary>
public class CodeGenColumnDto
{
    /// <summary>
    /// ColumnName 属性：列名称
    /// </summary>
    public string ColumnName { get; set; } = string.Empty;
    /// <summary>
    /// DataType 属性：数据类型
    /// </summary>
    public string DataType { get; set; } = string.Empty;
    /// <summary>
    /// IsNullable 属性：IsNullable
    /// </summary>
    public bool IsNullable { get; set; }
    /// <summary>
    /// IsPrimaryKey 属性：Is Primary 密钥
    /// </summary>
    public bool IsPrimaryKey { get; set; }
}

/// <summary>
/// CodeGenRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/PlatformDtos.cs）
/// </summary>
public class CodeGenRequest
{
    /// <summary>
    /// TableName 属性：表名称
    /// </summary>
    [Required(ErrorMessage = "表名不能为空")]
    [StringLength(128, ErrorMessage = "表名长度不能超过 128")]
    public string TableName { get; set; } = string.Empty;

    /// <summary>
    /// EntityName 属性：实体名称
    /// </summary>
    [Required(ErrorMessage = "实体名不能为空")]
    [RegularExpression("^[A-Z][A-Za-z0-9]{1,63}$", ErrorMessage = "实体名需为 PascalCase 且以大写字母开头，仅包含字母和数字")]
    public string EntityName { get; set; } = string.Empty;

    /// <summary>
    /// ModuleName 属性：Module 名称
    /// </summary>
    [Required(ErrorMessage = "模块名不能为空")]
    [RegularExpression("^[a-z][a-z0-9_]{1,31}$", ErrorMessage = "模块名需为小写字母开头，仅包含小写字母、数字和下划线")]
    public string ModuleName { get; set; } = string.Empty;

    /// <summary>
    /// MenuName 属性：菜单名称
    /// </summary>
    [Required(ErrorMessage = "菜单名称不能为空")]
    [StringLength(64, ErrorMessage = "菜单名称长度不能超过 64")]
    public string MenuName { get; set; } = string.Empty;

    /// <summary>
    /// ParentMenuId 属性：父级菜单编号
    /// </summary>
    public long? ParentMenuId { get; set; }
}

/// <summary>
/// CodeGenFileDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/PlatformDtos.cs）
/// </summary>
public class CodeGenFileDto
{
    /// <summary>
    /// Path 属性：路径
    /// </summary>
    public string Path { get; set; } = string.Empty;
    /// <summary>
    /// Language 属性：Language
    /// </summary>
    public string Language { get; set; } = string.Empty;
    /// <summary>
    /// Content 属性：内容
    /// </summary>
    public string Content { get; set; } = string.Empty;
}

/// <summary>
/// CodeGenResultDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/PlatformDtos.cs）
/// </summary>
public class CodeGenResultDto
{
    /// <summary>
    /// TableName 属性：表名称
    /// </summary>
    public string TableName { get; set; } = string.Empty;
    /// <summary>
    /// EntityName 属性：实体名称
    /// </summary>
    public string EntityName { get; set; } = string.Empty;
    /// <summary>
    /// ModuleName 属性：Module 名称
    /// </summary>
    public string ModuleName { get; set; } = string.Empty;
    /// <summary>
    /// Files 属性：文件
    /// </summary>
    public List<CodeGenFileDto> Files { get; set; } = [];
    /// <summary>
    /// MenuSql 属性：菜单 SQL
    /// </summary>
    public string MenuSql { get; set; } = string.Empty;
    /// <summary>
    /// HistoryId 属性：历史编号
    /// </summary>
    public long HistoryId { get; set; }
}

/// <summary>
/// CodeGenHistoryDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/PlatformDtos.cs）
/// </summary>
public class CodeGenHistoryDto
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// TableName 属性：表名称
    /// </summary>
    public string TableName { get; set; } = string.Empty;
    /// <summary>
    /// EntityName 属性：实体名称
    /// </summary>
    public string EntityName { get; set; } = string.Empty;
    /// <summary>
    /// ModuleName 属性：Module 名称
    /// </summary>
    public string ModuleName { get; set; } = string.Empty;
    /// <summary>
    /// FileCount 属性：文件数量
    /// </summary>
    public int FileCount { get; set; }
    /// <summary>
    /// CreateBy 属性：创建按
    /// </summary>
    public string CreateBy { get; set; } = string.Empty;
    /// <summary>
    /// CreateTime 属性：创建时间
    /// </summary>
    public DateTime CreateTime { get; set; }
}

#endregion
