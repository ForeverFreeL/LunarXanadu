// ------------------------------------------------------------
// 文件说明：平台工具与代码生成相关 DTO 集合，供 UsersController（api/system/users/import）、
//           PlatformController（api/system/platform）、CodeGenController（api/codegen）
//           以及 UserService、CodeGenService 使用。
// 内容分组：
//   1. 用户 Excel 批量导入结果与逐行错误明细；
//   2. 分布式雪花 ID 批量生成、受控远程 HTTP 连通性测试；
//   3. 单表代码生成：可生成表清单、字段元数据、生成请求、生成文件与结果、最近生成历史。
// ------------------------------------------------------------
using System.ComponentModel.DataAnnotations;

namespace LunarXanadu.Core.Dtos;

#region 用户导入导出

/// <summary>
/// 用户 Excel 批量导入过程中的单行失败明细，属于 UserImportResultDto.Errors 列表项；
/// 单行业务校验失败不会中断整个导入流程。
/// </summary>
public class UserImportErrorDto
{
    /// <summary>Excel 中的实际行号（从 2 开始，第 1 行为表头），用于定位出错数据行。</summary>
    public int RowNumber { get; set; }
    /// <summary>该行“账号”列填写的内容（可能为空），便于用户对照修正。</summary>
    public string Account { get; set; } = string.Empty;
    /// <summary>该行失败的业务原因（如账号已存在、机构编码不存在、密码不符合策略等）。</summary>
    public string Message { get; set; } = string.Empty;
}

/// <summary>
/// 用户 Excel 批量导入汇总结果，对应 <c>POST api/system/users/import</c>；
/// 仅支持 .xlsx 文件（不超过 5MB、最多 1000 行），逐行复用新增用户逻辑校验与创建，
/// 返回成功/失败计数及逐行失败原因。
/// </summary>
public class UserImportResultDto
{
    /// <summary>导入文件中的数据行总数（不含表头）。</summary>
    public int Total { get; set; }
    /// <summary>成功创建的用户行数。</summary>
    public int SuccessCount { get; set; }
    /// <summary>创建失败的用户行数（业务异常行）。</summary>
    public int FailedCount { get; set; }
    /// <summary>逐行失败明细列表；全部成功时为空列表。</summary>
    public List<UserImportErrorDto> Errors { get; set; } = [];
}

#endregion

#region 平台工具

/// <summary>
/// 批量生成分布式雪花 ID 的响应 DTO，对应 <c>GET api/system/platform/id?count=...</c>
/// （需 system:platform:id 权限，单次 count 限制 1-100）。
/// </summary>
public class PlatformIdBatchDto
{
    /// <summary>当前实例配置的雪花算法工作节点编号（十进制字符串），用于核对节点配置与排查 ID 冲突。</summary>
    public string WorkerId { get; set; } = string.Empty;
    /// <summary>当前实例配置的数据中心编号（十进制字符串），与 WorkerId 共同定位分布式节点。</summary>
    public string DatacenterId { get; set; } = string.Empty;
    /// <summary>本次生成的雪花 ID 列表，均为十进制字符串形式的 64 位长整型编号，按生成顺序趋势递增。</summary>
    public List<string> Ids { get; set; } = [];
}

/// <summary>
/// 受控远程 HTTP 连通性测试请求体，对应 <c>POST api/system/platform/remote-http/test</c>
/// （需 system:platform:remote-http 权限）。目标主机由服务端配置的 BaseAddress 与 AllowedHosts 白名单决定，
/// 请求只能指向相对路径，避免被用于任意地址 SSRF。
/// </summary>
public class PlatformRemoteRequest
{
    /// <summary>
    /// 目标相对路径，必填，最长 256 字符，默认 <c>"health"</c>；相对于服务端配置的 BaseAddress，
    /// 由 IHttpClientService 校验后发出请求。
    /// </summary>
    [Required(ErrorMessage = "请求路径不能为空")]
    [StringLength(256, ErrorMessage = "请求路径长度不能超过 256")]
    public string Path { get; set; } = "health";

    /// <summary>
    /// HTTP 请求方法，默认 <c>"GET"</c>，仅支持 GET/POST/PUT/DELETE；
    /// GET 与 DELETE 不携带请求体，POST 与 PUT 固定发送 <c>{"ping":true}</c> JSON 载荷。
    /// </summary>
    [RegularExpression("^(GET|POST|PUT|DELETE)$", ErrorMessage = "请求方法仅支持 GET/POST/PUT/DELETE")]
    public string Method { get; set; } = "GET";
}

/// <summary>
/// 受控远程 HTTP 连通性测试结果 DTO，返回请求是否成功、响应状态码、响应体与错误说明。
/// </summary>
public class PlatformRemoteResultDto
{
    /// <summary>底层远程调用是否成功完成（由 IHttpClientService 的调用结果判定）；失败时结合 Error 查看原因。</summary>
    public bool Success { get; set; }
    /// <summary>目标服务返回的 HTTP 状态码；请求未发出或网络失败时为 0。</summary>
    public int StatusCode { get; set; }
    /// <summary>目标响应的原始文本/序列化内容，可能为空。</summary>
    public string? Body { get; set; }
    /// <summary>网络异常、超时、主机白名单校验失败或路径非法等错误说明；成功时为 null。</summary>
    public string? Error { get; set; }
}

#endregion

#region 代码生成

/// <summary>
/// 可用于代码生成的数据库表信息，对应 <c>GET api/codegen/tables</c>；
/// 排除 sqlite_ 系统表与迁移历史表后枚举普通表。
/// </summary>
public class CodeGenTableDto
{
    /// <summary>数据库实际表名（SQLite sqlite_master 中记录的 name）。</summary>
    public string TableName { get; set; } = string.Empty;
    /// <summary>该表的字段数量（含主键列）。</summary>
    public int ColumnCount { get; set; }
    /// <summary>按表名下划线转 PascalCase 推导出的建议实体类名（如 sys_user -> SysUser），供生成表单预填。</summary>
    public string EntityNameSuggestion { get; set; } = string.Empty;
    /// <summary>数据表中文业务注释，来源为 Core 实体类 XML 文档注释；无实体注释时返回“数据表 表名”兜底说明。</summary>
    public string Comment { get; set; } = string.Empty;
}

/// <summary>
/// 数据表字段元数据，对应 <c>GET api/codegen/tables/{tableName}/columns</c>，
/// 由 SQLite PRAGMA table_info 读取，供代码生成配置页预览字段映射。
/// </summary>
public class CodeGenColumnDto
{
    /// <summary>数据库原始列名（如 id、create_time）。</summary>
    public string ColumnName { get; set; } = string.Empty;
    /// <summary>列的声明数据类型文本（SQLite 类型，如 INTEGER、TEXT、DATETIME、VARCHAR(64) 等）。</summary>
    public string DataType { get; set; } = string.Empty;
    /// <summary>该列是否允许为空：NOT NULL 列与主键列均为 false。</summary>
    public bool IsNullable { get; set; }
    /// <summary>是否为主键列（PRAGMA table_info 返回的 pk 序号大于 0）。</summary>
    public bool IsPrimaryKey { get; set; }
    /// <summary>字段中文业务注释，来源为 Core 实体属性 XML 文档注释；缺失时按常见审计字段兜底或回退为字段名。</summary>
    public string Comment { get; set; } = string.Empty;
}

/// <summary>
/// 单表代码生成请求体，对应 <c>POST api/codegen/generate</c>（需代码生成权限）。
/// 服务端会确认表存在且仅含单个整型主键，再生成实体、DTO、服务、控制器、前端页面与菜单 SQL。
/// </summary>
public class CodeGenRequest
{
    /// <summary>目标数据表名，必填，最长 128 字符；按大小写不敏感匹配当前 SQLite 库中的实际表名。</summary>
    [Required(ErrorMessage = "表名不能为空")]
    [StringLength(128, ErrorMessage = "表名长度不能超过 128")]
    public string TableName { get; set; } = string.Empty;

    /// <summary>
    /// 生成的实体类名，必填；需为 PascalCase（大写字母开头、仅含字母数字，长度 2-64），
    /// 例如 <c>SysNotice</c>，同时影响路由片段、权限前缀及生成文件名。
    /// </summary>
    [Required(ErrorMessage = "实体名不能为空")]
    [RegularExpression("^[A-Z][A-Za-z0-9]{1,63}$", ErrorMessage = "实体名需为 PascalCase 且以大写字母开头，仅包含字母和数字")]
    public string EntityName { get; set; } = string.Empty;

    /// <summary>
    /// 生成模块名，必填；需小写字母开头、仅含小写字母、数字和下划线，长度 2-32（如 <c>system</c>），
    /// 用作后端命名空间/路径与前端路由、目录前缀。
    /// </summary>
    [Required(ErrorMessage = "模块名不能为空")]
    [RegularExpression("^[a-z][a-z0-9_]{1,31}$", ErrorMessage = "模块名需为小写字母开头，仅包含小写字母、数字和下划线")]
    public string ModuleName { get; set; } = string.Empty;

    /// <summary>生成菜单的中文显示名称，必填，最长 64 字符；用于菜单 SQL 与前端页面标题。</summary>
    [Required(ErrorMessage = "菜单名称不能为空")]
    [StringLength(64, ErrorMessage = "菜单名称长度不能超过 64")]
    public string MenuName { get; set; } = string.Empty;

    /// <summary>
    /// 生成菜单挂载的父级菜单编号，可选；为空时菜单 SQL 按顶级菜单（ParentId=0）生成。
    /// </summary>
    public long? ParentMenuId { get; set; }
}

/// <summary>
/// 代码生成的单个文件内容，属于 CodeGenResultDto.Files 列表项；
/// 根据 CodeGenSettings.WriteFiles 配置决定是否同时写入 OutputPath 目录。
/// </summary>
public class CodeGenFileDto
{
    /// <summary>
    /// 相对项目根目录的目标文件路径，例如 <c>src/backend/LunarXanadu.Core/Entities/Generated/{Entity}.cs</c>、
    /// <c>src/backend/LunarXanadu.Application/Services/Modules/Generated/{Entity}Service.cs</c>、
    /// <c>src/backend/LunarXanadu.Api/Controllers/Modules/Generated/{Entity}Controller.cs</c>、
    /// <c>src/LunarXanadu.Frontend/src/views/...</c>、<c>src/backend/LunarXanadu.Api/Data/generated-sql/{tableName}_menu.sql</c>。
    /// </summary>
    public string Path { get; set; } = string.Empty;
    /// <summary>文件语言/类型标识：csharp、javascript、vue、sql。</summary>
    public string Language { get; set; } = string.Empty;
    /// <summary>生成的文件完整文本内容。</summary>
    public string Content { get; set; } = string.Empty;
}

/// <summary>
/// 单表代码生成结果 DTO，返回表/实体/模块名称、生成文件清单、菜单 SQL 以及生成历史编号。
/// </summary>
public class CodeGenResultDto
{
    /// <summary>实际使用的数据库表名（已按库中实际大小写解析）。</summary>
    public string TableName { get; set; } = string.Empty;
    /// <summary>生成的实体类名（PascalCase）。</summary>
    public string EntityName { get; set; } = string.Empty;
    /// <summary>生成的模块名（小写字母、数字、下划线）。</summary>
    public string ModuleName { get; set; } = string.Empty;
    /// <summary>
    /// 生成文件列表，依次包含后端实体、DTO、服务、控制器，前端 API 与 Vue 页面，以及菜单 SQL 文件。
    /// </summary>
    public List<CodeGenFileDto> Files { get; set; } = [];
    /// <summary>生成的菜单与权限初始化 SQL 文本（内容与 Files 中的 sql 文件一致），供人工审核后执行。</summary>
    public string MenuSql { get; set; } = string.Empty;
    /// <summary>本次生成写入 sys_codegen_history 后返回的历史记录主键编号。</summary>
    public long HistoryId { get; set; }
    /// <summary>是否已将生成文件实际写入磁盘（由 CodeGen:WriteFiles 与 OutputPath 配置决定）。</summary>
    public bool FilesWritten { get; set; }
    /// <summary>实际写入文件的根目录绝对路径，未写入时为 null。</summary>
    public string? OutputRoot { get; set; }
    /// <summary>本次自动创建或更新的页面菜单主键（sys_menu.Id）。</summary>
    public long? MenuId { get; set; }
    /// <summary>页面菜单是否为本次新建：true 新建菜单，false 更新已存在同权限码菜单。</summary>
    public bool MenuCreated { get; set; }
}

/// <summary>
/// 代码生成历史记录响应 DTO（SysCodegenHistory），对应 <c>GET api/codegen/history</c>，
/// 返回最近 20 条生成记录，按编号倒序排列。
/// </summary>
public class CodeGenHistoryDto
{
    /// <summary>生成历史记录主键编号（sys_codegen_history.Id）。</summary>
    public long Id { get; set; }
    /// <summary>当次生成的目标数据库表名。</summary>
    public string TableName { get; set; } = string.Empty;
    /// <summary>当次生成使用的实体类名。</summary>
    public string EntityName { get; set; } = string.Empty;
    /// <summary>当次生成使用的模块名。</summary>
    public string ModuleName { get; set; } = string.Empty;
    /// <summary>当次生成的文件总数（含菜单 SQL 文件）。</summary>
    public int FileCount { get; set; }
    /// <summary>执行代码生成的操作人账号。</summary>
    public string CreateBy { get; set; } = string.Empty;
    /// <summary>代码生成时间。</summary>
    public DateTime CreateTime { get; set; }
}

#endregion
