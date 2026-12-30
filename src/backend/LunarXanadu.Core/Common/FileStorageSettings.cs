// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Common/FileStorageSettings.cs（核心领域模型、DTO、通用配置与抽象接口）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
namespace LunarXanadu.Core.Common;

/// <summary>
/// FileStorageSettings：配置项/扩展定义（src/backend/LunarXanadu.Core/Common/FileStorageSettings.cs）
/// </summary>
public class FileStorageSettings
{
    /// <summary>
    /// RootPath 属性：根路径
    /// </summary>
    public string RootPath { get; set; } = "Data/uploads";
    /// <summary>
    /// MaxSizeMb 属性：最大值尺寸 Mb
    /// </summary>
    public long MaxSizeMb { get; set; } = 10;
    /// <summary>
    /// Provider 属性：提供方
    /// </summary>
    public string Provider { get; set; } = "Local";
    /// <summary>
    /// MinioEndpoint 属性：MinioEndpoint
    /// </summary>
    public string MinioEndpoint { get; set; } = "http://localhost:9000";
    /// <summary>
    /// MinioAccessKey 属性：Minio Access 密钥
    /// </summary>
    public string MinioAccessKey { get; set; } = "minioadmin";
    /// <summary>
    /// MinioSecretKey 属性：Minio 凭证密钥
    /// </summary>
    public string MinioSecretKey { get; set; } = "minioadmin";
    /// <summary>
    /// MinioBucket 属性：MinioBucket
    /// </summary>
    public string MinioBucket { get; set; } = "lunarxanadu";
    /// <summary>
    /// MinioUseSsl 属性：Minio 使用 SSL
    /// </summary>
    public bool MinioUseSsl { get; set; }
    /// <summary>
    /// AllowedExtensions 属性：Allowed 扩展
    /// </summary>
    public string[] AllowedExtensions { get; set; } =
    [
        ".jpg", ".jpeg", ".png", ".gif", ".webp",
        ".pdf", ".doc", ".docx", ".xls", ".xlsx",
        ".txt", ".csv", ".zip", ".rar"
    ];
}
