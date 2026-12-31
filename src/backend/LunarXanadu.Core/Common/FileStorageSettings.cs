// ------------------------------------------------------------
// 文件说明：文件存储配置模型（Core 通用层）。
// 主要职责：绑定 FileStorage 配置节，控制文件存储提供方选择（本地磁盘或 MinIO）、本地根目录、
//           单文件大小上限、上传扩展名白名单以及 MinIO 连接凭据，供文件上传与存储实现读取。
// ------------------------------------------------------------
namespace LunarXanadu.Core.Common;

/// <summary>
/// 文件存储配置。
/// <see cref="Provider"/> 决定文件落地方式；<see cref="RootPath"/> 与 MinIO 参数分别对应本地磁盘和对象存储；
/// <see cref="MaxSizeMb"/> 与 <see cref="AllowedExtensions"/> 由文件服务在上传入口执行安全校验；
/// MinIO 各参数仅在启用 MinIO 提供方时生效。
/// </summary>
public class FileStorageSettings
{
    /// <summary>
    /// 本地存储根目录，默认 Data/uploads；使用本地 Provider 时所有文件都写入该目录下，并在拼接路径后校验不得越出此根目录。
    /// 相对路径在应用启动时会被解析为基于内容根目录的绝对路径。
    /// </summary>
    public string RootPath { get; set; } = "Data/uploads";

    /// <summary>
    /// 单个上传文件允许的最大大小，单位 MB，默认 10；文件服务按至少 1 MB 保护并按字节比较，超过上限的上传会被拒绝。
    /// </summary>
    public long MaxSizeMb { get; set; } = 10;

    /// <summary>
    /// 文件存储提供方类型，默认 Local（本地磁盘）；可配置为 Minio 以启用对象存储，实际匹配通常忽略大小写。
    /// </summary>
    public string Provider { get; set; } = "Local";

    /// <summary>
    /// MinIO 服务端点地址（包含协议、主机与端口），默认 http://localhost:9000；仅在使用 MinIO 存储时参与构建客户端。
    /// </summary>
    public string MinioEndpoint { get; set; } = "http://localhost:9000";

    /// <summary>
    /// MinIO 访问账号 AccessKey，默认 minioadmin；默认值只适合本地开发，生产环境必须替换为受保护的专用凭据。
    /// </summary>
    public string MinioAccessKey { get; set; } = "minioadmin";

    /// <summary>
    /// MinIO 访问密钥 SecretKey，默认 minioadmin；与 AccessKey 一起用于对象存储请求签名，泄露会导致存储桶被非法访问。
    /// </summary>
    public string MinioSecretKey { get; set; } = "minioadmin";

    /// <summary>
    /// MinIO 对象存储桶名称，默认 lunarxanadu；所有文件对象按存储路径存入该桶，首次写入前会惰性检查并按需创建桶。
    /// </summary>
    public string MinioBucket { get; set; } = "lunarxanadu";

    /// <summary>
    /// MinIO 客户端是否使用 SSL/TLS 连接，默认 false；MinIO 服务端启用 HTTPS 时必须设为 true。
    /// </summary>
    public bool MinioUseSsl { get; set; }

    /// <summary>
    /// 允许上传的文件扩展名白名单（包含点号，匹配时统一转为小写后精确比较）。
    /// 默认放行常见图片、PDF、Office 文档、文本/CSV/Markdown 与压缩包；不在列表中的扩展名会被拒绝，从而阻止可执行文件或脚本上传。
    /// </summary>
    public string[] AllowedExtensions { get; set; } =
    [
        ".jpg", ".jpeg", ".png", ".gif", ".webp",
        ".pdf", ".doc", ".docx", ".xls", ".xlsx",
        ".txt", ".csv", ".md", ".zip", ".rar"
    ];
}
