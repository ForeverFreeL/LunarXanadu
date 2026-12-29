using SqlSugar;

namespace LunarXanadu.Core.Entities;

[SugarTable("sys_sms_log")]
public class SysSmsLog : EntityBase
{
    [SugarColumn(ColumnName = "phone", Length = 32, IsNullable = false)]
    public string Phone { get; set; } = string.Empty;
    [SugarColumn(ColumnName = "template_code", Length = 64, IsNullable = true)]
    public string? TemplateCode { get; set; }
    [SugarColumn(ColumnName = "content", Length = 512, IsNullable = false)]
    public string Content { get; set; } = string.Empty;
    [SugarColumn(ColumnName = "provider", Length = 32, IsNullable = false)]
    public string Provider { get; set; } = "log";
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; }
    [SugarColumn(ColumnName = "error", Length = 1000, IsNullable = true)]
    public string? Error { get; set; }
    [SugarColumn(ColumnName = "sent_time", IsNullable = true)]
    public DateTime? SentTime { get; set; }
}

[SugarTable("sys_user_totp")]
public class SysUserTotp : EntityBase
{
    [SugarColumn(ColumnName = "user_id", IsNullable = false)]
    public long UserId { get; set; }
    [SugarColumn(ColumnName = "secret", Length = 128, IsNullable = false)]
    public string Secret { get; set; } = string.Empty;
    [SugarColumn(ColumnName = "enabled", IsNullable = false)]
    public bool Enabled { get; set; }
}
