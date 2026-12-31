// ------------------------------------------------------------
// 文件说明：实时通信、公告与站内消息相关 DTO 集合，供 NoticesController（api/system/notices）、
//           MessagesController（api/system/messages）、OnlineController（api/system/online）
//           以及 NoticeService、MessageService、OnlineSessionService、SignalRRealtimeNotifier 使用。
// 内容分组：
//   1. 系统公告的查询、响应与保存请求；
//   2. 站内消息的我的消息查询、消息响应、可选接收人查询与发送请求；
//   3. 在线登录会话分页查询与响应；
//   4. SignalR 实时推送/领域事件载荷（公告已发布、新消息创建）。
// ------------------------------------------------------------
using System.ComponentModel.DataAnnotations;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Core.Dtos;

#region 公告

/// <summary>
/// 系统公告分页查询参数，对应 <c>GET api/system/notices</c>（需公告查看权限）。
/// 继承 PagedQuery 的分页字段，Keyword 可模糊匹配公告标题或正文；结果按置顶优先、编号倒序排列。
/// </summary>
public class NoticeQuery : PagedQuery
{
    /// <summary>公告状态筛选，可选：0=草稿，1=已发布，2=已关闭；为 null 时不筛选。</summary>
    public int? Status { get; set; }
    /// <summary>公告类型筛选，可选：1=通知，2=公告；为 null 时不筛选。</summary>
    public int? Type { get; set; }
}

/// <summary>
/// 系统公告响应 DTO（SysNotice），用于公告分页列表、详情回显，以及发布/关闭接口的返回。
/// 公告采用“草稿 -> 已发布 -> 已关闭”的生命周期，发布时会在事务内为全部启用用户生成站内消息。
/// </summary>
public class NoticeDto
{
    /// <summary>公告主键编号。</summary>
    public long Id { get; set; }
    /// <summary>公告标题，最长 128 字符；保存前经过敏感词校验。</summary>
    public string Title { get; set; } = string.Empty;
    /// <summary>公告类型：1=通知，2=公告。</summary>
    public int Type { get; set; }
    /// <summary>公告正文内容，最长 4000 字符，纯文本；保存前经过敏感词校验。</summary>
    public string Content { get; set; } = string.Empty;
    /// <summary>
    /// 公告状态：0=草稿，1=已发布，2=已关闭。已发布公告不可直接编辑，需先关闭；
    /// 发布时向全部启用用户生成 Type=2、SourceType=notice 的站内消息。
    /// </summary>
    public int Status { get; set; }
    /// <summary>是否置顶：true=置顶，公告列表排序时置顶公告优先展示。</summary>
    public bool IsPinned { get; set; }
    /// <summary>发布时间；仅当公告已发布（Status 为 1 或已关闭的 2）后非空。</summary>
    public DateTime? PublishTime { get; set; }
    /// <summary>发布人显示名称：优先使用发布人姓名，缺失时回退为登录账号；未发布时为 null。</summary>
    public string? PublishBy { get; set; }
    /// <summary>创建公告的操作人账号。</summary>
    public string CreateBy { get; set; } = string.Empty;
    /// <summary>公告创建时间。</summary>
    public DateTime CreateTime { get; set; }
    /// <summary>公告最近更新时间（编辑、发布、关闭时更新）；未更新过时为 null。</summary>
    public DateTime? UpdateTime { get; set; }
}

/// <summary>
/// 新建或编辑公告请求体，对应 <c>POST api/system/notices</c> 与
/// <c>PUT api/system/notices/{id}</c>；新建时固定保存为草稿（状态 0），
/// 已发布公告必须先关闭后编辑；标题与正文在保存前会经敏感词服务拦截。
/// </summary>
public class SaveNoticeRequest
{
    /// <summary>公告标题，必填，最长 128 字符；保存前去除首尾空白并做敏感词校验。</summary>
    [Required(ErrorMessage = "公告标题不能为空")]
    [StringLength(128, ErrorMessage = "公告标题长度不能超过 128")]
    public string Title { get; set; } = string.Empty;

    /// <summary>公告类型：1=通知，2=公告，仅支持这两个值，默认 1（通知）。</summary>
    [Range(1, 2, ErrorMessage = "公告类型仅支持 1（通知）或 2（公告）")]
    public int Type { get; set; } = 1;

    /// <summary>公告正文内容，必填，最长 4000 字符；保存前去除首尾空白并做敏感词校验。</summary>
    [Required(ErrorMessage = "公告内容不能为空")]
    [StringLength(4000, ErrorMessage = "公告内容长度不能超过 4000")]
    public string Content { get; set; } = string.Empty;

    /// <summary>是否置顶：true=置顶展示，false（默认）=普通排序。</summary>
    public bool IsPinned { get; set; }
}

#endregion

#region 站内消息

/// <summary>
/// “我的消息”分页查询参数，对应 <c>GET api/system/messages/my</c>（仅需登录，服务端强制限定接收人为当前用户）。
/// 继承 PagedQuery 的分页字段，Keyword 可模糊匹配消息标题或正文；结果按未读优先、创建时间倒序、Id 倒序。
/// </summary>
public class MyMessageQuery : PagedQuery
{
    /// <summary>已读状态筛选，可选：true=已读，false=未读；为 null 时不筛选。</summary>
    public bool? IsRead { get; set; }
    /// <summary>消息类型筛选，可选：1=通知，2=公告/系统推送；为 null 时不筛选。</summary>
    public int? Type { get; set; }
    /// <summary>按关联业务对象类型精确筛选消息（如 form_data、notice），可为空；为空时不过滤。</summary>
    public string? BizType { get; set; }
    /// <summary>按关联业务对象主键精确筛选消息，可为空；为空时不过滤。</summary>
    public long? BizId { get; set; }
}

/// <summary>
/// 站内消息响应 DTO（SysMessage），系统按接收用户逐条存储消息与已读状态，
/// 用于“我的消息”分页、标记已读返回以及重新发送结果返回。
/// </summary>
public class MessageDto
{
    /// <summary>站内消息主键编号。</summary>
    public long Id { get; set; }
    /// <summary>消息标题，最长 128 字符；发送前经敏感词校验。</summary>
    public string Title { get; set; } = string.Empty;
    /// <summary>消息正文内容，最长 2000 字符；发送前经敏感词校验。</summary>
    public string Content { get; set; } = string.Empty;
    /// <summary>
    /// 消息类型：1=通知（系统通知/直接发送），2=公告推送（公告发布时为全体启用用户生成的消息固定为 2）。
    /// </summary>
    public int Type { get; set; }
    /// <summary>发送人用户编号；公告消息为发布人 ID，系统自动消息可为空。</summary>
    public long? SenderId { get; set; }
    /// <summary>发送人显示名称（优先姓名，缺失时回退为账号），系统自动消息可为空。</summary>
    public string? SenderName { get; set; }
    /// <summary>接收用户编号（SysUser.Id）；查询、已读、删除操作均按此字段与当前用户校验归属。</summary>
    public long ReceiverId { get; set; }
    /// <summary>接收人是否已读；新生成消息默认 false，标记已读后为 true。</summary>
    public bool IsRead { get; set; }
    /// <summary>首次标记已读的时间；未读时为 null。</summary>
    public DateTime? ReadTime { get; set; }
    /// <summary>
    /// 消息来源类型：<c>direct</c>=直接发送（发送站内消息接口），<c>notice</c>=公告发布自动生成，
    /// <c>resend</c>=重新发送历史消息，<c>approval</c>/<c>approval-todo</c>=审批流程产生的站内消息。
    /// </summary>
    public string? SourceType { get; set; }
    /// <summary>
    /// 来源业务记录编号：SourceType 为 notice 时指向公告 ID，为 resend 时指向被重发的原消息 ID，
    /// direct 来源时通常为 null。
    /// </summary>
    public long? SourceId { get; set; }
    /// <summary>关联业务对象类型（多态关联，例如 form_data、pay_order、approval_instance、notice），未关联时为 null。</summary>
    public string? BizType { get; set; }
    /// <summary>关联业务对象主键，未关联时为 null。</summary>
    public long? BizId { get; set; }
    /// <summary>消息创建时间。</summary>
    public DateTime CreateTime { get; set; }
}

/// <summary>
/// 可选接收用户精简信息 DTO，用于 <c>GET api/system/messages/receivers</c>
/// （仅返回未删除且启用用户，最多 50 条，按用户编号升序），供消息发送弹窗搜索选择接收人。
/// </summary>
public class MessageReceiverDto
{
    /// <summary>用户主键编号（发送消息时填入 ReceiverIds）。</summary>
    public long Id { get; set; }
    /// <summary>用户登录账号。</summary>
    public string Account { get; set; } = string.Empty;
    /// <summary>用户显示姓名。</summary>
    public string Name { get; set; } = string.Empty;
}

/// <summary>
/// 发送站内消息请求体，对应 <c>POST api/system/messages/send</c>（需消息发送权限）。
/// 服务端校验全部接收人存在且启用、标题与内容非空并通过敏感词校验后，为每个接收人生成一条
/// 未读消息（SourceType=direct），推送 SignalR 实时通知并发布 MessageSentEvent 领域事件。
/// </summary>
public class SendMessageRequest
{
    /// <summary>
    /// 接收用户编号列表，必填（至少一个有效用户），单次最多 200 个；服务端会过滤非正数并去重，
    /// 且要求所有接收人均存在且处于启用状态，否则整批拒绝发送。
    /// </summary>
    [Required(ErrorMessage = "接收用户不能为空")]
    [MaxLength(200, ErrorMessage = "单次最多发送给 200 个用户")]
    public List<long> ReceiverIds { get; set; } = [];

    /// <summary>消息标题，必填，最长 128 字符；保存前去除首尾空白并做敏感词校验。</summary>
    [Required(ErrorMessage = "消息标题不能为空")]
    [StringLength(128, ErrorMessage = "消息标题长度不能超过 128")]
    public string Title { get; set; } = string.Empty;

    /// <summary>消息正文内容，必填，最长 2000 字符；保存前去除首尾空白并做敏感词校验。</summary>
    [Required(ErrorMessage = "消息内容不能为空")]
    [StringLength(2000, ErrorMessage = "消息内容长度不能超过 2000")]
    public string Content { get; set; } = string.Empty;

    /// <summary>消息类型：1=通知，2=公告（消息分类标识），仅支持这两个值，默认 1（通知）。</summary>
    [Range(1, 2, ErrorMessage = "消息类型仅支持 1（通知）或 2（公告）")]
    public int Type { get; set; } = 1;

    /// <summary>
    /// 可选关联业务对象类型（例如 form_data、pay_order、approval_instance、notice），
    /// 与 BizId 同时填写时校验当前用户对来源业务对象的访问权限并写入消息关联字段。
    /// </summary>
    [StringLength(64, ErrorMessage = "业务对象类型长度不能超过 64")]
    public string? BizType { get; set; }

    /// <summary>可选关联业务对象主键，与 BizType 同时填写；当前用户无权访问来源业务对象时返回 403。</summary>
    [Range(1, long.MaxValue, ErrorMessage = "业务对象主键必须大于 0")]
    public long? BizId { get; set; }
}

#endregion

#region 在线用户

/// <summary>
/// 在线会话分页查询参数，对应 <c>GET api/system/online</c>（需在线用户列表权限）。
/// 继承 PagedQuery 的分页字段，Keyword 可模糊匹配账号、用户名、IP 或 UserAgent；
/// 查询前服务端会先清理已过期会话，结果按登录时间倒序。
/// </summary>
public class OnlineQuery : PagedQuery
{
    /// <summary>
    /// 在线状态筛选：1=当前在线（默认，仅返回未过期且最近活跃时间在 Online.IdleMinutes 窗口内的会话）、
    /// 0=离线（会话已过期或超过活跃窗口无心跳）、-1=全部（不限制在线状态）。
    /// 与字典 online_status 的值保持一致，供在线用户页下拉筛选使用。
    /// </summary>
    public int Status { get; set; } = 1;
}

/// <summary>
/// 在线登录会话响应 DTO（SysOnlineSession），仅包含 ExpiresAt 晚于当前时间的未过期会话，
/// 用于在线用户监控列表及定位强制下线的目标会话。
/// </summary>
public class OnlineSessionDto
{
    /// <summary>
    /// 在线会话唯一标识（GUID 32 位无连字符字符串），写入 JWT 的 sid 声明；
    /// 强制下线接口 <c>DELETE api/system/online/{sessionId}</c> 的路径参数即此值。
    /// </summary>
    public string SessionId { get; set; } = string.Empty;
    /// <summary>会话所属用户主键编号（SysUser.Id）。</summary>
    public long UserId { get; set; }
    /// <summary>登录账号快照（创建会话时写入）。</summary>
    public string Account { get; set; } = string.Empty;
    /// <summary>用户姓名快照（创建会话时写入）。</summary>
    public string UserName { get; set; } = string.Empty;
    /// <summary>登录时记录的客户端 IP（最长 64 字符），可为空。</summary>
    public string? Ip { get; set; }
    /// <summary>按已启用 IP 归属地规则解析出的登录地点描述；IP 为空或未命中规则时为 null（查询时批量回填）。</summary>
    public string? IpLocation { get; set; }
    /// <summary>登录时记录的客户端 User-Agent（最长 512 字符），可为空。</summary>
    public string? UserAgent { get; set; }
    /// <summary>首次登录创建会话的时间。</summary>
    public DateTime LoginTime { get; set; }
    /// <summary>最近一次活跃/刷新令牌续期时间。</summary>
    public DateTime LastActiveTime { get; set; }
    /// <summary>
    /// 会话过期时间，与刷新令牌有效期一致；过期会话在查询在线列表或强制下线前会被清理，
    /// 且对应访问令牌与刷新令牌不再被接受。
    /// </summary>
    public DateTime ExpiresAt { get; set; }
    /// <summary>
    /// 实时在线状态：1=当前在线（会话未过期且最近活跃时间在配置窗口内）、0=离线（会话过期或超过活跃窗口无心跳），
    /// 对应字典 online_status 的字典值，供列表状态标签与筛选使用。
    /// </summary>
    public int Status { get; set; }
    /// <summary>
    /// 该会话 IP 是否已在登录 IP 黑名单中，用于前端区分展示“拉黑 IP”或“取消拉黑”操作。
    /// </summary>
    public bool IsBlacklisted { get; set; }
}

/// <summary>
/// 拉黑登录 IP 请求：对应 <c>POST api/system/online/blacklist</c>，指定待拉黑的客户端 IP 与可选原因。
/// </summary>
public class AddIpBlacklistRequest
{
    /// <summary>
    /// 待拉黑的 IP 地址（IPv4 或 IPv6），必填；服务端解析校验并规范化为统一文本后保存。
    /// </summary>
    [Required(ErrorMessage = "IP 地址不能为空")]
    [StringLength(64, ErrorMessage = "IP 地址长度不能超过 64")]
    public string Ip { get; set; } = string.Empty;

    /// <summary>
    /// 拉黑原因说明，可选，最长 256 个字符；仅用于列表展示与审计排查。
    /// </summary>
    [StringLength(256, ErrorMessage = "拉黑原因长度不能超过 256")]
    public string? Reason { get; set; }
}

/// <summary>
/// 登录 IP 黑名单响应 DTO（SysLoginIpBlacklist）：用于在线用户页黑名单列表与取消拉黑操作。
/// </summary>
public class IpBlacklistDto
{
    /// <summary>黑名单记录主键编号。</summary>
    public long Id { get; set; }
    /// <summary>被拉黑的规范化 IP 地址。</summary>
    public string Ip { get; set; } = string.Empty;
    /// <summary>拉黑原因说明，未填写时为 null。</summary>
    public string? Reason { get; set; }
    /// <summary>执行拉黑操作的管理员账号。</summary>
    public string CreateBy { get; set; } = string.Empty;
    /// <summary>拉黑时间。</summary>
    public DateTime CreateTime { get; set; }
}

#endregion

#region 实时事件负载

/// <summary>
/// 公告已发布事件载荷：公告发布事务提交后由 NoticeService 构造，先经 IRealtimeNotifier
/// 向全部在线 SignalR 连接广播（事件名 <c>NoticePublished</c>），再经 IEventBus 发布供审计/统计订阅方消费。
/// </summary>
public class NoticePublishedEvent
{
    /// <summary>已发布公告的主键编号（SysNotice.Id）。</summary>
    public long NoticeId { get; set; }
    /// <summary>公告标题。</summary>
    public string Title { get; set; } = string.Empty;
    /// <summary>公告类型：1=通知，2=公告。</summary>
    public int Type { get; set; }
    /// <summary>公告正文内容。</summary>
    public string Content { get; set; } = string.Empty;
    /// <summary>是否置顶：true=置顶。</summary>
    public bool IsPinned { get; set; }
    /// <summary>本次发布时间。</summary>
    public DateTime PublishTime { get; set; }
}

/// <summary>
/// 新站内消息创建实时事件载荷：消息落库后由 MessageService（发送与重发）或审批等业务模块构造，
/// 经 IRealtimeNotifier 按接收用户定向推送 SignalR 事件 <c>MessageCreated</c>；离线用户不会收到推送，
/// 但消息本身已持久化在站内消息表中。
/// </summary>
public class MessageCreatedEvent
{
    /// <summary>新消息标题。</summary>
    public string Title { get; set; } = string.Empty;
    /// <summary>新消息正文内容。</summary>
    public string Content { get; set; } = string.Empty;
    /// <summary>消息类型（对应 SysMessage.Type）：1=通知（直接发送、审批提醒等），2=公告推送。</summary>
    public int Type { get; set; }
    /// <summary>发送人显示名称（优先姓名，缺失时回退账号），系统自动消息可为空。</summary>
    public string? SenderName { get; set; }
    /// <summary>消息创建时间。</summary>
    public DateTime CreateTime { get; set; }
}

#endregion
