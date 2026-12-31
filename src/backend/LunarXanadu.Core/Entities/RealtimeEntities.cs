// ------------------------------------------------------------
// 文件说明：核心实体——实时通信与站内消息相关数据表模型（系统公告、站内消息、在线登录会话）。
// 主要职责：支撑公告草稿/发布/关闭生命周期、按接收用户独立存储读状态的站内消息（含来源追踪与未读统计），以及登录、刷新续期、登出/强制下线对应的在线会话登记与失效管理。
// ------------------------------------------------------------
using SqlSugar;

namespace LunarXanadu.Core.Entities;

/// <summary>
/// 系统公告（sys_notice）。管理端编写并发布的通知或公告；新建为草稿，发布时向所有启用用户逐个生成站内消息并推送实时通知，已发布状态禁止编辑，需先关闭后才能修改或重新发布。
/// </summary>
[SugarTable("sys_notice")]
[SugarIndex("ix_sys_notice_status", nameof(Status), OrderByType.Asc)]
public class SysNotice : BusinessEntityBase
{
    /// <summary>
    /// 公告标题，最长 128 字符，创建和更新时经敏感词校验；发布后复制为每个接收用户站内消息的标题。
    /// </summary>
    [SugarColumn(ColumnName = "title", Length = 128, IsNullable = false)]
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// 公告类型：1 通知、2 公告；用于前端分类展示与管理端筛选。
    /// </summary>
    [SugarColumn(ColumnName = "type", IsNullable = false)]
    public int Type { get; set; } = 1;

    /// <summary>
    /// 公告正文，最长 4000 字符，创建和更新时经敏感词校验；发布时原样复制到各接收用户的站内消息正文。
    /// </summary>
    [SugarColumn(ColumnName = "content", Length = 4000, IsNullable = false)]
    public string Content { get; set; } = string.Empty;

    /// <summary>
    /// 公告生命周期状态：0 草稿（新建默认）、1 已发布（记录 PublishTime 与 PublishBy）、2 已关闭（不再作为有效公告展示，但保留历史记录）。
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; }

    /// <summary>
    /// 是否置顶：true 表示在公告列表排序中优先展示，false 为普通公告；创建和更新时由请求设置。
    /// </summary>
    [SugarColumn(ColumnName = "is_pinned", IsNullable = false)]
    public bool IsPinned { get; set; }

    /// <summary>
    /// 最近一次发布的时间，发布动作时写入；草稿或未发布记录为 null。
    /// </summary>
    [SugarColumn(ColumnName = "publish_time", IsNullable = true)]
    public DateTime? PublishTime { get; set; }

    /// <summary>
    /// 最近一次发布人展示名称（优先用户姓名，缺失时回退账号），用于公告列表展示发布人；未发布时为 null。
    /// </summary>
    [SugarColumn(ColumnName = "publish_by", Length = 64, IsNullable = true)]
    public string? PublishBy { get; set; }
}

/// <summary>
/// 站内消息（sys_message）。按“每个接收用户一条记录”存储，同一条公告发给 N 个用户会产生 N 条独立消息并各自维护已读状态；记录消息类型、发送人、接收人及来源业务对象，供用户消息中心按已读/未读和类型筛选。
/// </summary>
[SugarTable("sys_message")]
[SugarIndex("ix_sys_message_receiver_read", nameof(ReceiverId), OrderByType.Asc, nameof(IsRead), OrderByType.Asc)]
public class SysMessage : EntityBase
{
    /// <summary>
    /// 消息标题，最长 128 字符；公告推送时为公告标题，直接发送时为请求标题，重新发送时复制原消息标题。
    /// </summary>
    [SugarColumn(ColumnName = "title", Length = 128, IsNullable = false)]
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// 消息正文，最长 2000 字符；公告推送、直接发送或重新发送都经敏感词校验后落库。
    /// </summary>
    [SugarColumn(ColumnName = "content", Length = 2000, IsNullable = false)]
    public string Content { get; set; } = string.Empty;

    /// <summary>
    /// 消息业务类型：1 系统通知（包含审批待办、审批结果与审批抄送等系统消息），2 公告推送（由公告发布批量生成）。
    /// </summary>
    [SugarColumn(ColumnName = "type", IsNullable = false)]
    public int Type { get; set; } = 1;

    /// <summary>
    /// 发送人用户主键；公告发布时为发布人 ID，直接发送时为当前登录用户 ID，系统自动产生的消息可为空。
    /// </summary>
    [SugarColumn(ColumnName = "sender_id", IsNullable = true)]
    public long? SenderId { get; set; }

    /// <summary>
    /// 发送人显示名称快照；公告为发布人姓名或账号，直接发送和重新发送为当前用户姓名或账号，系统消息可为空。
    /// </summary>
    [SugarColumn(ColumnName = "sender_name", Length = 64, IsNullable = true)]
    public string? SenderName { get; set; }

    /// <summary>
    /// 接收人用户主键（SysUser.Id）；消息归属于该用户，非本人无权读取、标记已读、删除或重新发送。
    /// </summary>
    [SugarColumn(ColumnName = "receiver_id", IsNullable = false)]
    public long ReceiverId { get; set; }

    /// <summary>
    /// 是否已读：false 表示未读（消息中心按未读优先排序），true 表示已读并会记录 ReadTime。
    /// </summary>
    [SugarColumn(ColumnName = "is_read", IsNullable = false)]
    public bool IsRead { get; set; }

    /// <summary>
    /// 消息被标记为已读的时间；未读时为 null，单条或全部标记已读时写入。
    /// </summary>
    [SugarColumn(ColumnName = "read_time", IsNullable = true)]
    public DateTime? ReadTime { get; set; }

    /// <summary>
    /// 消息来源类型，用于追溯消息产生来源：direct 直接发送、notice 公告发布、resend 重新发送、approval 审批结果通知、approval-todo 审批待办或抄送通知；历史数据可为空。
    /// </summary>
    [SugarColumn(ColumnName = "source_type", Length = 32, IsNullable = true)]
    public string? SourceType { get; set; }

    /// <summary>
    /// 来源业务对象主键，与 SourceType 配合使用：notice 指向 SysNotice.Id，resend 指向原 SysMessage.Id，approval 与 approval-todo 指向 SysApprovalInstance.Id；direct 等无来源对象时为 null。
    /// </summary>
    [SugarColumn(ColumnName = "source_id", IsNullable = true)]
    public long? SourceId { get; set; }

    /// <summary>
    /// 关联业务对象类型（多态关联，例如 form_data、pay_order、approval_instance、notice），
    /// 由发送接口可选传入或审批/公告通知自动继承来源业务对象；为空表示未关联业务对象。
    /// </summary>
    [SugarColumn(ColumnName = "biz_type", Length = 64, IsNullable = true)]
    public string? BizType { get; set; }

    /// <summary>
    /// 关联业务对象主键（与 BizType 共同定位业务记录），为空表示未关联业务对象。
    /// </summary>
    [SugarColumn(ColumnName = "biz_id", IsNullable = true)]
    public long? BizId { get; set; }
}

/// <summary>
/// 在线登录会话（sys_online_session）。成功登录时创建，刷新令牌时延续过期时间并更新刷新令牌哈希，登出、改密、强制下线或过期清理时删除；访问令牌携带的 SessionId 需能查到未过期记录且未被撤销缓存命中才视为有效。
/// </summary>
[SugarTable("sys_online_session")]
[SugarIndex("ux_sys_online_session_session_id", nameof(SessionId), OrderByType.Asc, true)]
public class SysOnlineSession
{
    /// <summary>
    /// 数据库自增主键，仅作记录序号，登录鉴权不通过该字段关联会话。
    /// </summary>
    [SugarColumn(ColumnName = "id", IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    /// <summary>
    /// 会话唯一标识（写入 JWT 的会话 ID，通常为随机 GUID 字符串），建有唯一索引；用于关联访问令牌、刷新令牌以及强制下线通知。
    /// </summary>
    [SugarColumn(ColumnName = "session_id", Length = 64, IsNullable = false)]
    public string SessionId { get; set; } = string.Empty;

    /// <summary>
    /// 会话所属租户编号：登录时从当前租户上下文写入，用于在线会话按租户隔离与同设备去重判断，避免跨租户撤销会话。
    /// </summary>
    [SugarColumn(ColumnName = "tenant_id", IsNullable = false)]
    public long TenantId { get; set; } = 1;

    /// <summary>
    /// 会话所属用户主键（SysUser.Id），用于按用户查询在线会话和批量撤销会话。
    /// </summary>
    [SugarColumn(ColumnName = "user_id", IsNullable = false)]
    public long UserId { get; set; }

    /// <summary>
    /// 登录账号快照，用于在线用户列表展示与关键字搜索，不随用户后续改名同步。
    /// </summary>
    [SugarColumn(ColumnName = "account", Length = 64, IsNullable = false)]
    public string Account { get; set; } = string.Empty;

    /// <summary>
    /// 用户显示姓名快照，用于在线用户列表展示与搜索，不随用户后续改名同步。
    /// </summary>
    [SugarColumn(ColumnName = "user_name", Length = 64, IsNullable = false)]
    public string UserName { get; set; } = string.Empty;

    /// <summary>
    /// 登录客户端 IP 地址（截断到 64 字符），用于在线列表展示与 IP 归属地解析；可为空。
    /// </summary>
    [SugarColumn(ColumnName = "ip", Length = 64, IsNullable = true)]
    public string? Ip { get; set; }

    /// <summary>
    /// 登录客户端 User-Agent 字符串（截断到 512 字符），用于识别浏览器或设备；可为空。
    /// </summary>
    [SugarColumn(ColumnName = "user_agent", Length = 512, IsNullable = true)]
    public string? UserAgent { get; set; }

    /// <summary>
    /// 本次会话首次登录成功的时间，创建会话时写入，后续刷新不变。
    /// </summary>
    [SugarColumn(ColumnName = "login_time", IsNullable = false)]
    public DateTime LoginTime { get; set; } = DateTime.Now;

    /// <summary>
    /// 会话最近一次活跃或续期时间，登录时写入，刷新令牌延长会话时更新。
    /// </summary>
    [SugarColumn(ColumnName = "last_active_time", IsNullable = false)]
    public DateTime LastActiveTime { get; set; } = DateTime.Now;

    /// <summary>
    /// 会话过期时间，按刷新令牌有效期计算并在刷新时顺延；到期记录会被清理任务或列表查询删除，不再视为有效会话。
    /// </summary>
    [SugarColumn(ColumnName = "expires_at", IsNullable = false)]
    public DateTime ExpiresAt { get; set; }

    /// <summary>
    /// 当前会话关联的刷新令牌哈希（不保存明文）；刷新时更新，撤销会话时按该哈希吊销 SysRefreshToken 中对应令牌。
    /// </summary>
    [SugarColumn(ColumnName = "refresh_token_hash", Length = 128, IsNullable = false)]
    public string RefreshTokenHash { get; set; } = string.Empty;
}

/// <summary>
/// 登录 IP 黑名单（sys_login_ip_blacklist）：记录被管理员拉黑的客户端 IP 与原因，
/// 黑名单中的 IP 在登录、刷新令牌、LDAP/OAuth/微信/扫码登录等入口均被拒绝；
/// 解除拉黑采用物理删除并保留操作日志审计，IP 统一保存为规范化文本并由唯一索引防重复。
/// </summary>
[SugarTable("sys_login_ip_blacklist")]
[SugarIndex("ux_sys_login_ip_blacklist_ip", nameof(Ip), OrderByType.Asc, true)]
public class SysLoginIpBlacklist : GlobalEntityBase
{
    /// <summary>
    /// 被拉黑的客户端 IP（规范化后的 IPv4 或 IPv6 文本），唯一索引保证同一 IP 只存在一条有效记录。
    /// </summary>
    [SugarColumn(ColumnName = "ip", Length = 64, IsNullable = false)]
    public string Ip { get; set; } = string.Empty;

    /// <summary>
    /// 拉黑原因说明，可选，最长 256 个字符，便于后续审计与排查。
    /// </summary>
    [SugarColumn(ColumnName = "reason", Length = 256, IsNullable = true)]
    public string? Reason { get; set; }
}
