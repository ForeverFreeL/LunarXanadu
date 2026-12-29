namespace LunarXanadu.Core.Common;

public class FileStorageSettings
{
    public string RootPath { get; set; } = "Data/uploads";
    public long MaxSizeMb { get; set; } = 10;
    public string[] AllowedExtensions { get; set; } =
    [
        ".jpg", ".jpeg", ".png", ".gif", ".webp",
        ".pdf", ".doc", ".docx", ".xls", ".xlsx",
        ".txt", ".csv", ".zip", ".rar"
    ];
}
