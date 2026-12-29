using System.ComponentModel.DataAnnotations;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Core.Dtos;

#region 公告

public class NoticeQuery : PagedQuery
{
    public int? Status { get; set; }
    public int? Type { get; set; }
}

public class NoticeDto
{
    public long Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public int Type { get; set; }
    public string Content { get; set; } = string.Empty;
    public int Status { get; set; }
    public bool IsPinned { get; set; }
    public DateTime? PublishTime { get; set; }
    public string? PublishBy { get; set; }
    public string CreateBy { get; set; } = string.Empty;
    public DateTime CreateTime { get; set; }
    public DateTime? UpdateTime { get; set; }
}

public class SaveNoticeRequest
{
    [Required(ErrorMessage = "公告标题不能为空")]
    [StringLength(128, ErrorMessage = "公告标题长度不能超过 128")]
    public string Title { get; set; } = string.Empty;

    [Range(1, 2, ErrorMessage = "公告类型仅支持 1（通知）或 2（公告）")]
    public int Type { get; set; } = 1;

    [Required(ErrorMessage = "公告内容不能为空")]
    [StringLength(4000, ErrorMessage = "公告内容长度不能超过 4000")]
    public string Content { get; set; } = string.Empty;

    public bool IsPinned { get; set; }
}

#endregion

#region 站内消息

public class MyMessageQuery : PagedQuery
{
    public bool? IsRead { get; set; }
    public int? Type { get; set; }
}

public class MessageDto
{
    public long Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public int Type { get; set; }
    public long? SenderId { get; set; }
    public string? SenderName { get; set; }
    public long ReceiverId { get; set; }
    public bool IsRead { get; set; }
    public DateTime? ReadTime { get; set; }
    public string? SourceType { get; set; }
    public long? SourceId { get; set; }
    public DateTime CreateTime { get; set; }
}

public class MessageReceiverDto
{
    public long Id { get; set; }
    public string Account { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
}

public class SendMessageRequest
{
    [Required(ErrorMessage = "接收用户不能为空")]
    [MaxLength(200, ErrorMessage = "单次最多发送给 200 个用户")]
    public List<long> ReceiverIds { get; set; } = [];

    [Required(ErrorMessage = "消息标题不能为空")]
    [StringLength(128, ErrorMessage = "消息标题长度不能超过 128")]
    public string Title { get; set; } = string.Empty;

    [Required(ErrorMessage = "消息内容不能为空")]
    [StringLength(2000, ErrorMessage = "消息内容长度不能超过 2000")]
    public string Content { get; set; } = string.Empty;

    [Range(1, 2, ErrorMessage = "消息类型仅支持 1（通知）或 2（公告）")]
    public int Type { get; set; } = 1;
}

#endregion

#region 在线用户

public class OnlineQuery : PagedQuery
{
}

public class OnlineSessionDto
{
    public string SessionId { get; set; } = string.Empty;
    public long UserId { get; set; }
    public string Account { get; set; } = string.Empty;
    public string UserName { get; set; } = string.Empty;
    public string? Ip { get; set; }
    public string? IpLocation { get; set; }
    public string? UserAgent { get; set; }
    public DateTime LoginTime { get; set; }
    public DateTime LastActiveTime { get; set; }
    public DateTime ExpiresAt { get; set; }
}

#endregion

#region 实时事件负载

public class NoticePublishedEvent
{
    public long NoticeId { get; set; }
    public string Title { get; set; } = string.Empty;
    public int Type { get; set; }
    public string Content { get; set; } = string.Empty;
    public bool IsPinned { get; set; }
    public DateTime PublishTime { get; set; }
}

public class MessageCreatedEvent
{
    public string Title { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public int Type { get; set; }
    public string? SenderName { get; set; }
    public DateTime CreateTime { get; set; }
}

#endregion
