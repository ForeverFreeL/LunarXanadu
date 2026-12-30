// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Entities/RealtimeEntities.cs（核心领域模型、DTO、通用配置与抽象接口）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using SqlSugar;

namespace LunarXanadu.Core.Entities;

/// <summary>系统公告。</summary>
[SugarTable("sys_notice")]
[SugarIndex("ix_sys_notice_status", nameof(Status), OrderByType.Asc)]
public class SysNotice : EntityBase
{
    /// <summary>
    /// Title 属性：标题
    /// </summary>
    [SugarColumn(ColumnName = "title", Length = 128, IsNullable = false)]
    public string Title { get; set; } = string.Empty;

    /// <summary>1 通知，2 公告。</summary>
    [SugarColumn(ColumnName = "type", IsNullable = false)]
    public int Type { get; set; } = 1;

    /// <summary>
    /// Content 属性：内容
    /// </summary>
    [SugarColumn(ColumnName = "content", Length = 4000, IsNullable = false)]
    public string Content { get; set; } = string.Empty;

    /// <summary>0 草稿，1 已发布，2 已关闭。</summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; }

    /// <summary>
    /// IsPinned 属性：IsPinned
    /// </summary>
    [SugarColumn(ColumnName = "is_pinned", IsNullable = false)]
    public bool IsPinned { get; set; }

    /// <summary>
    /// PublishTime 属性：发布时间
    /// </summary>
    [SugarColumn(ColumnName = "publish_time", IsNullable = true)]
    public DateTime? PublishTime { get; set; }

    /// <summary>
    /// PublishBy 属性：发布按
    /// </summary>
    [SugarColumn(ColumnName = "publish_by", Length = 64, IsNullable = true)]
    public string? PublishBy { get; set; }
}

/// <summary>站内消息（按接收用户独立存储读状态）。</summary>
[SugarTable("sys_message")]
[SugarIndex("ix_sys_message_receiver_read", nameof(ReceiverId), OrderByType.Asc, nameof(IsRead), OrderByType.Asc)]
public class SysMessage : EntityBase
{
    /// <summary>
    /// Title 属性：标题
    /// </summary>
    [SugarColumn(ColumnName = "title", Length = 128, IsNullable = false)]
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// Content 属性：内容
    /// </summary>
    [SugarColumn(ColumnName = "content", Length = 2000, IsNullable = false)]
    public string Content { get; set; } = string.Empty;

    /// <summary>1 系统通知，2 公告推送。</summary>
    [SugarColumn(ColumnName = "type", IsNullable = false)]
    public int Type { get; set; } = 1;

    /// <summary>
    /// SenderId 属性：Sender 编号
    /// </summary>
    [SugarColumn(ColumnName = "sender_id", IsNullable = true)]
    public long? SenderId { get; set; }

    /// <summary>
    /// SenderName 属性：Sender 名称
    /// </summary>
    [SugarColumn(ColumnName = "sender_name", Length = 64, IsNullable = true)]
    public string? SenderName { get; set; }

    /// <summary>
    /// ReceiverId 属性：Receiver 编号
    /// </summary>
    [SugarColumn(ColumnName = "receiver_id", IsNullable = false)]
    public long ReceiverId { get; set; }

    /// <summary>
    /// IsRead 属性：Is 读取
    /// </summary>
    [SugarColumn(ColumnName = "is_read", IsNullable = false)]
    public bool IsRead { get; set; }

    /// <summary>
    /// ReadTime 属性：读取时间
    /// </summary>
    [SugarColumn(ColumnName = "read_time", IsNullable = true)]
    public DateTime? ReadTime { get; set; }

    /// <summary>
    /// SourceType 属性：Source 类型
    /// </summary>
    [SugarColumn(ColumnName = "source_type", Length = 32, IsNullable = true)]
    public string? SourceType { get; set; }

    /// <summary>
    /// SourceId 属性：Source 编号
    /// </summary>
    [SugarColumn(ColumnName = "source_id", IsNullable = true)]
    public long? SourceId { get; set; }
}

/// <summary>在线登录会话（登录创建，刷新延续，登出/强制下线删除）。</summary>
[SugarTable("sys_online_session")]
[SugarIndex("ux_sys_online_session_session_id", nameof(SessionId), OrderByType.Asc, true)]
public class SysOnlineSession
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    /// <summary>
    /// SessionId 属性：Session 编号
    /// </summary>
    [SugarColumn(ColumnName = "session_id", Length = 64, IsNullable = false)]
    public string SessionId { get; set; } = string.Empty;

    /// <summary>
    /// UserId 属性：用户编号
    /// </summary>
    [SugarColumn(ColumnName = "user_id", IsNullable = false)]
    public long UserId { get; set; }

    /// <summary>
    /// Account 属性：账号
    /// </summary>
    [SugarColumn(ColumnName = "account", Length = 64, IsNullable = false)]
    public string Account { get; set; } = string.Empty;

    /// <summary>
    /// UserName 属性：用户名称
    /// </summary>
    [SugarColumn(ColumnName = "user_name", Length = 64, IsNullable = false)]
    public string UserName { get; set; } = string.Empty;

    /// <summary>
    /// Ip 属性：Ip
    /// </summary>
    [SugarColumn(ColumnName = "ip", Length = 64, IsNullable = true)]
    public string? Ip { get; set; }

    /// <summary>
    /// UserAgent 属性：用户 Agent
    /// </summary>
    [SugarColumn(ColumnName = "user_agent", Length = 512, IsNullable = true)]
    public string? UserAgent { get; set; }

    /// <summary>
    /// LoginTime 属性：登录时间
    /// </summary>
    [SugarColumn(ColumnName = "login_time", IsNullable = false)]
    public DateTime LoginTime { get; set; } = DateTime.Now;

    /// <summary>
    /// LastActiveTime 属性：Last 激活状态时间
    /// </summary>
    [SugarColumn(ColumnName = "last_active_time", IsNullable = false)]
    public DateTime LastActiveTime { get; set; } = DateTime.Now;

    /// <summary>
    /// ExpiresAt 属性：Expires 于
    /// </summary>
    [SugarColumn(ColumnName = "expires_at", IsNullable = false)]
    public DateTime ExpiresAt { get; set; }

    /// <summary>
    /// RefreshTokenHash 属性：刷新令牌哈希
    /// </summary>
    [SugarColumn(ColumnName = "refresh_token_hash", Length = 128, IsNullable = false)]
    public string RefreshTokenHash { get; set; } = string.Empty;
}
