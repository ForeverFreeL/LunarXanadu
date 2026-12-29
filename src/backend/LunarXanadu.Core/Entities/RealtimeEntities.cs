using SqlSugar;

namespace LunarXanadu.Core.Entities;

/// <summary>系统公告。</summary>
[SugarTable("sys_notice")]
[SugarIndex("ix_sys_notice_status", nameof(Status), OrderByType.Asc)]
public class SysNotice : EntityBase
{
    [SugarColumn(ColumnName = "title", Length = 128, IsNullable = false)]
    public string Title { get; set; } = string.Empty;

    /// <summary>1 通知，2 公告。</summary>
    [SugarColumn(ColumnName = "type", IsNullable = false)]
    public int Type { get; set; } = 1;

    [SugarColumn(ColumnName = "content", Length = 4000, IsNullable = false)]
    public string Content { get; set; } = string.Empty;

    /// <summary>0 草稿，1 已发布，2 已关闭。</summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; }

    [SugarColumn(ColumnName = "is_pinned", IsNullable = false)]
    public bool IsPinned { get; set; }

    [SugarColumn(ColumnName = "publish_time", IsNullable = true)]
    public DateTime? PublishTime { get; set; }

    [SugarColumn(ColumnName = "publish_by", Length = 64, IsNullable = true)]
    public string? PublishBy { get; set; }
}

/// <summary>站内消息（按接收用户独立存储读状态）。</summary>
[SugarTable("sys_message")]
[SugarIndex("ix_sys_message_receiver_read", nameof(ReceiverId), OrderByType.Asc, nameof(IsRead), OrderByType.Asc)]
public class SysMessage : EntityBase
{
    [SugarColumn(ColumnName = "title", Length = 128, IsNullable = false)]
    public string Title { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "content", Length = 2000, IsNullable = false)]
    public string Content { get; set; } = string.Empty;

    /// <summary>1 系统通知，2 公告推送。</summary>
    [SugarColumn(ColumnName = "type", IsNullable = false)]
    public int Type { get; set; } = 1;

    [SugarColumn(ColumnName = "sender_id", IsNullable = true)]
    public long? SenderId { get; set; }

    [SugarColumn(ColumnName = "sender_name", Length = 64, IsNullable = true)]
    public string? SenderName { get; set; }

    [SugarColumn(ColumnName = "receiver_id", IsNullable = false)]
    public long ReceiverId { get; set; }

    [SugarColumn(ColumnName = "is_read", IsNullable = false)]
    public bool IsRead { get; set; }

    [SugarColumn(ColumnName = "read_time", IsNullable = true)]
    public DateTime? ReadTime { get; set; }

    [SugarColumn(ColumnName = "source_type", Length = 32, IsNullable = true)]
    public string? SourceType { get; set; }

    [SugarColumn(ColumnName = "source_id", IsNullable = true)]
    public long? SourceId { get; set; }
}

/// <summary>在线登录会话（登录创建，刷新延续，登出/强制下线删除）。</summary>
[SugarTable("sys_online_session")]
[SugarIndex("ux_sys_online_session_session_id", nameof(SessionId), OrderByType.Asc, true)]
public class SysOnlineSession
{
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    [SugarColumn(ColumnName = "session_id", Length = 64, IsNullable = false)]
    public string SessionId { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "user_id", IsNullable = false)]
    public long UserId { get; set; }

    [SugarColumn(ColumnName = "account", Length = 64, IsNullable = false)]
    public string Account { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "user_name", Length = 64, IsNullable = false)]
    public string UserName { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "ip", Length = 64, IsNullable = true)]
    public string? Ip { get; set; }

    [SugarColumn(ColumnName = "user_agent", Length = 512, IsNullable = true)]
    public string? UserAgent { get; set; }

    [SugarColumn(ColumnName = "login_time", IsNullable = false)]
    public DateTime LoginTime { get; set; } = DateTime.Now;

    [SugarColumn(ColumnName = "last_active_time", IsNullable = false)]
    public DateTime LastActiveTime { get; set; } = DateTime.Now;

    [SugarColumn(ColumnName = "expires_at", IsNullable = false)]
    public DateTime ExpiresAt { get; set; }

    [SugarColumn(ColumnName = "refresh_token_hash", Length = 128, IsNullable = false)]
    public string RefreshTokenHash { get; set; } = string.Empty;
}
