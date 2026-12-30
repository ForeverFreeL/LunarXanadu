// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Dtos/RealtimeDtos.cs（核心领域模型、DTO、通用配置与抽象接口）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.ComponentModel.DataAnnotations;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Core.Dtos;

#region 公告

/// <summary>
/// NoticeQuery：数据传输对象（src/backend/LunarXanadu.Core/Dtos/RealtimeDtos.cs）
/// </summary>
public class NoticeQuery : PagedQuery
{
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int? Status { get; set; }
    /// <summary>
    /// Type 属性：类型
    /// </summary>
    public int? Type { get; set; }
}

/// <summary>
/// NoticeDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/RealtimeDtos.cs）
/// </summary>
public class NoticeDto
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// Title 属性：标题
    /// </summary>
    public string Title { get; set; } = string.Empty;
    /// <summary>
    /// Type 属性：类型
    /// </summary>
    public int Type { get; set; }
    /// <summary>
    /// Content 属性：内容
    /// </summary>
    public string Content { get; set; } = string.Empty;
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int Status { get; set; }
    /// <summary>
    /// IsPinned 属性：IsPinned
    /// </summary>
    public bool IsPinned { get; set; }
    /// <summary>
    /// PublishTime 属性：发布时间
    /// </summary>
    public DateTime? PublishTime { get; set; }
    /// <summary>
    /// PublishBy 属性：发布按
    /// </summary>
    public string? PublishBy { get; set; }
    /// <summary>
    /// CreateBy 属性：创建按
    /// </summary>
    public string CreateBy { get; set; } = string.Empty;
    /// <summary>
    /// CreateTime 属性：创建时间
    /// </summary>
    public DateTime CreateTime { get; set; }
    /// <summary>
    /// UpdateTime 属性：更新时间
    /// </summary>
    public DateTime? UpdateTime { get; set; }
}

/// <summary>
/// SaveNoticeRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/RealtimeDtos.cs）
/// </summary>
public class SaveNoticeRequest
{
    /// <summary>
    /// Title 属性：标题
    /// </summary>
    [Required(ErrorMessage = "公告标题不能为空")]
    [StringLength(128, ErrorMessage = "公告标题长度不能超过 128")]
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// Type 属性：类型
    /// </summary>
    [Range(1, 2, ErrorMessage = "公告类型仅支持 1（通知）或 2（公告）")]
    public int Type { get; set; } = 1;

    /// <summary>
    /// Content 属性：内容
    /// </summary>
    [Required(ErrorMessage = "公告内容不能为空")]
    [StringLength(4000, ErrorMessage = "公告内容长度不能超过 4000")]
    public string Content { get; set; } = string.Empty;

    /// <summary>
    /// IsPinned 属性：IsPinned
    /// </summary>
    public bool IsPinned { get; set; }
}

#endregion

#region 站内消息

/// <summary>
/// MyMessageQuery：数据传输对象（src/backend/LunarXanadu.Core/Dtos/RealtimeDtos.cs）
/// </summary>
public class MyMessageQuery : PagedQuery
{
    /// <summary>
    /// IsRead 属性：Is 读取
    /// </summary>
    public bool? IsRead { get; set; }
    /// <summary>
    /// Type 属性：类型
    /// </summary>
    public int? Type { get; set; }
}

/// <summary>
/// MessageDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/RealtimeDtos.cs）
/// </summary>
public class MessageDto
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// Title 属性：标题
    /// </summary>
    public string Title { get; set; } = string.Empty;
    /// <summary>
    /// Content 属性：内容
    /// </summary>
    public string Content { get; set; } = string.Empty;
    /// <summary>
    /// Type 属性：类型
    /// </summary>
    public int Type { get; set; }
    /// <summary>
    /// SenderId 属性：Sender 编号
    /// </summary>
    public long? SenderId { get; set; }
    /// <summary>
    /// SenderName 属性：Sender 名称
    /// </summary>
    public string? SenderName { get; set; }
    /// <summary>
    /// ReceiverId 属性：Receiver 编号
    /// </summary>
    public long ReceiverId { get; set; }
    /// <summary>
    /// IsRead 属性：Is 读取
    /// </summary>
    public bool IsRead { get; set; }
    /// <summary>
    /// ReadTime 属性：读取时间
    /// </summary>
    public DateTime? ReadTime { get; set; }
    /// <summary>
    /// SourceType 属性：Source 类型
    /// </summary>
    public string? SourceType { get; set; }
    /// <summary>
    /// SourceId 属性：Source 编号
    /// </summary>
    public long? SourceId { get; set; }
    /// <summary>
    /// CreateTime 属性：创建时间
    /// </summary>
    public DateTime CreateTime { get; set; }
}

/// <summary>
/// MessageReceiverDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/RealtimeDtos.cs）
/// </summary>
public class MessageReceiverDto
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// Account 属性：账号
    /// </summary>
    public string Account { get; set; } = string.Empty;
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    public string Name { get; set; } = string.Empty;
}

/// <summary>
/// SendMessageRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/RealtimeDtos.cs）
/// </summary>
public class SendMessageRequest
{
    /// <summary>
    /// ReceiverIds 属性：Receiver 编号列表
    /// </summary>
    [Required(ErrorMessage = "接收用户不能为空")]
    [MaxLength(200, ErrorMessage = "单次最多发送给 200 个用户")]
    public List<long> ReceiverIds { get; set; } = [];

    /// <summary>
    /// Title 属性：标题
    /// </summary>
    [Required(ErrorMessage = "消息标题不能为空")]
    [StringLength(128, ErrorMessage = "消息标题长度不能超过 128")]
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// Content 属性：内容
    /// </summary>
    [Required(ErrorMessage = "消息内容不能为空")]
    [StringLength(2000, ErrorMessage = "消息内容长度不能超过 2000")]
    public string Content { get; set; } = string.Empty;

    /// <summary>
    /// Type 属性：类型
    /// </summary>
    [Range(1, 2, ErrorMessage = "消息类型仅支持 1（通知）或 2（公告）")]
    public int Type { get; set; } = 1;
}

#endregion

#region 在线用户

/// <summary>
/// OnlineQuery：数据传输对象（src/backend/LunarXanadu.Core/Dtos/RealtimeDtos.cs）
/// </summary>
public class OnlineQuery : PagedQuery
{
}

/// <summary>
/// OnlineSessionDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/RealtimeDtos.cs）
/// </summary>
public class OnlineSessionDto
{
    /// <summary>
    /// SessionId 属性：Session 编号
    /// </summary>
    public string SessionId { get; set; } = string.Empty;
    /// <summary>
    /// UserId 属性：用户编号
    /// </summary>
    public long UserId { get; set; }
    /// <summary>
    /// Account 属性：账号
    /// </summary>
    public string Account { get; set; } = string.Empty;
    /// <summary>
    /// UserName 属性：用户名称
    /// </summary>
    public string UserName { get; set; } = string.Empty;
    /// <summary>
    /// Ip 属性：Ip
    /// </summary>
    public string? Ip { get; set; }
    /// <summary>
    /// IpLocation 属性：ip 位置
    /// </summary>
    public string? IpLocation { get; set; }
    /// <summary>
    /// UserAgent 属性：用户 Agent
    /// </summary>
    public string? UserAgent { get; set; }
    /// <summary>
    /// LoginTime 属性：登录时间
    /// </summary>
    public DateTime LoginTime { get; set; }
    /// <summary>
    /// LastActiveTime 属性：Last 激活状态时间
    /// </summary>
    public DateTime LastActiveTime { get; set; }
    /// <summary>
    /// ExpiresAt 属性：Expires 于
    /// </summary>
    public DateTime ExpiresAt { get; set; }
}

#endregion

#region 实时事件负载

/// <summary>
/// NoticePublishedEvent：领域/集成事件定义（src/backend/LunarXanadu.Core/Dtos/RealtimeDtos.cs）
/// </summary>
public class NoticePublishedEvent
{
    /// <summary>
    /// NoticeId 属性：公告编号
    /// </summary>
    public long NoticeId { get; set; }
    /// <summary>
    /// Title 属性：标题
    /// </summary>
    public string Title { get; set; } = string.Empty;
    /// <summary>
    /// Type 属性：类型
    /// </summary>
    public int Type { get; set; }
    /// <summary>
    /// Content 属性：内容
    /// </summary>
    public string Content { get; set; } = string.Empty;
    /// <summary>
    /// IsPinned 属性：IsPinned
    /// </summary>
    public bool IsPinned { get; set; }
    /// <summary>
    /// PublishTime 属性：发布时间
    /// </summary>
    public DateTime PublishTime { get; set; }
}

/// <summary>
/// MessageCreatedEvent：领域/集成事件定义（src/backend/LunarXanadu.Core/Dtos/RealtimeDtos.cs）
/// </summary>
public class MessageCreatedEvent
{
    /// <summary>
    /// Title 属性：标题
    /// </summary>
    public string Title { get; set; } = string.Empty;
    /// <summary>
    /// Content 属性：内容
    /// </summary>
    public string Content { get; set; } = string.Empty;
    /// <summary>
    /// Type 属性：类型
    /// </summary>
    public int Type { get; set; }
    /// <summary>
    /// SenderName 属性：Sender 名称
    /// </summary>
    public string? SenderName { get; set; }
    /// <summary>
    /// CreateTime 属性：创建时间
    /// </summary>
    public DateTime CreateTime { get; set; }
}

#endregion
