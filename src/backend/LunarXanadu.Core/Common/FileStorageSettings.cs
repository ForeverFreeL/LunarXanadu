namespace LunarXanadu.Core.Common;

public class FileStorageSettings
{
    public string RootPath { get; set; } = "Data/uploads";
    public long MaxSizeMb { get; set; } = 10;
    public string Provider { get; set; } = "Local";
    public string MinioEndpoint { get; set; } = "http://localhost:9000";
    public string MinioAccessKey { get; set; } = "minioadmin";
    public string MinioSecretKey { get; set; } = "minioadmin";
    public string MinioBucket { get; set; } = "lunarxanadu";
    public bool MinioUseSsl { get; set; }
    public string[] AllowedExtensions { get; set; } =
    [
        ".jpg", ".jpeg", ".png", ".gif", ".webp",
        ".pdf", ".doc", ".docx", ".xls", ".xlsx",
        ".txt", ".csv", ".zip", ".rar"
    ];
}
