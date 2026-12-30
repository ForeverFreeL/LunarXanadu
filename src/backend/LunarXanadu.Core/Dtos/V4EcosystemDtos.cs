using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Core.Dtos;

#region 支付

public class PayChannelDto
{
    public string Channel { get; set; } = string.Empty;
    public bool Enabled { get; set; }
    public string Mode { get; set; } = "Mock";
    public bool Configured { get; set; }
}

public class PayConfigDto
{
    public List<PayChannelDto> Channels { get; set; } = [];
}

public class CreatePayOrderRequest
{
    [Required(ErrorMessage = "支付渠道不能为空")]
    [RegularExpression("^(wechat|alipay)$", ErrorMessage = "支付渠道仅支持 wechat 或 alipay")]
    public string Channel { get; set; } = "wechat";

    [Required(ErrorMessage = "商品标题不能为空")]
    [StringLength(200, ErrorMessage = "商品标题长度不能超过 200")]
    public string Subject { get; set; } = string.Empty;

    [Range(0.01, 1000000, ErrorMessage = "支付金额必须在 0.01 到 1000000 之间")]
    public decimal Amount { get; set; }

    [StringLength(500, ErrorMessage = "备注长度不能超过 500")]
    public string? Remark { get; set; }
}

public class PayOrderQuery : PagedQuery
{
    public string? Channel { get; set; }
    public int? Status { get; set; }
}

public class PayOrderDto
{
    public long Id { get; set; }
    public string OutTradeNo { get; set; } = string.Empty;
    public string Channel { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public int Status { get; set; }
    public string? TransactionId { get; set; }
    public string? PayParams { get; set; }
    public DateTime? PaidTime { get; set; }
    public DateTime? RefundTime { get; set; }
    public string? Remark { get; set; }
    public string CreateBy { get; set; } = string.Empty;
    public DateTime CreateTime { get; set; }
}

#endregion

#region 打印模板

public class PrintTemplateQuery : PagedQuery
{
    public int? Status { get; set; }
}

public class PrintTemplateDto
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public string? Remark { get; set; }
    public int Status { get; set; }
    public string CreateBy { get; set; } = string.Empty;
    public DateTime CreateTime { get; set; }
    public DateTime? UpdateTime { get; set; }
}

public class SavePrintTemplateRequest
{
    [Required(ErrorMessage = "模板名称不能为空")]
    [StringLength(128, ErrorMessage = "模板名称长度不能超过 128")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "模板编码不能为空")]
    [StringLength(64, ErrorMessage = "模板编码长度不能超过 64")]
    [RegularExpression("^[a-zA-Z0-9_-]+$", ErrorMessage = "模板编码只能包含字母、数字、下划线和短横线")]
    public string Code { get; set; } = string.Empty;

    [Required(ErrorMessage = "模板内容不能为空")]
    [StringLength(50000, ErrorMessage = "模板内容长度不能超过 50000")]
    public string Content { get; set; } = string.Empty;

    [StringLength(500)]
    public string? Remark { get; set; }

    [Range(0, 1)]
    public int Status { get; set; } = 1;
}

public class PrintRenderRequest
{
    [Range(1, long.MaxValue, ErrorMessage = "模板不能为空")]
    public long TemplateId { get; set; }

    public Dictionary<string, string>? Variables { get; set; }
}

public class PrintRenderResultDto
{
    public string TemplateCode { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Html { get; set; } = string.Empty;
}

#endregion

#region 微信登录

public class WeChatLoginRequest
{
    [Required(ErrorMessage = "微信授权 code 不能为空")]
    [StringLength(128)]
    public string Code { get; set; } = string.Empty;

    [StringLength(64)]
    public string? Nickname { get; set; }

    [StringLength(512)]
    public string? Avatar { get; set; }
}

public class WeChatConfigDto
{
    public bool Enabled { get; set; }
    public string Mode { get; set; } = "Mock";
    public bool AppIdConfigured { get; set; }
}

#endregion

#region MQTT

public class MqttStatusDto
{
    public bool Enabled { get; set; }
    public string Mode { get; set; } = "Log";
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; }
    public string PublishTopic { get; set; } = string.Empty;
    public string SubscribeTopic { get; set; } = string.Empty;
    public bool Configured { get; set; }
}

public class MqttPublishRequest
{
    [StringLength(200)]
    public string? Topic { get; set; }

    [Required(ErrorMessage = "消息内容不能为空")]
    [StringLength(4000)]
    public string Payload { get; set; } = string.Empty;

    [StringLength(64)]
    public string? EventName { get; set; }
}

public class MqttPublishResultDto
{
    public string Mode { get; set; } = string.Empty;
    public string Topic { get; set; } = string.Empty;
    public string EventName { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
}

#endregion

#region 金蝶 K3Cloud / ReZero 报表

public class K3CloudStatusDto
{
    public bool Enabled { get; set; }
    public string Mode { get; set; } = "Mock";
    public bool Configured { get; set; }
    public string BaseUrl { get; set; } = string.Empty;
}

public class K3ExecuteRequest
{
    [Required(ErrorMessage = "服务名不能为空")]
    [StringLength(200)]
    [RegularExpression("^[A-Za-z0-9_.]+$", ErrorMessage = "服务名只能包含字母、数字、点和下划线")]
    public string ServiceName { get; set; } = string.Empty;

    [StringLength(20000)]
    public string? ParametersJson { get; set; }
}

public class K3ExecuteResultDto
{
    public string Mode { get; set; } = "Mock";
    public bool Success { get; set; }
    public string ServiceName { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string? Raw { get; set; }
}

public class ReZeroStatusDto
{
    public bool Enabled { get; set; }
    public string Mode { get; set; } = "Mock";
    public bool Configured { get; set; }
    public string BaseUrl { get; set; } = string.Empty;
}

public class ReportItemDto
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
}

public class ReportListDto
{
    public string Mode { get; set; } = "Mock";
    public List<ReportItemDto> Reports { get; set; } = [];
    public string? Raw { get; set; }
}

public class ReportRenderRequest
{
    [Required(ErrorMessage = "报表编码不能为空")]
    [StringLength(64)]
    public string Code { get; set; } = string.Empty;

    public Dictionary<string, JsonElement>? Params { get; set; }
}

public class ReportRenderResultDto
{
    public string Mode { get; set; } = "Mock";
    public string Code { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public List<string> Columns { get; set; } = [];
    public List<Dictionary<string, object?>> Rows { get; set; } = [];
    public string? Raw { get; set; }
}

#endregion

#region 数据大屏

public class ScreenDailyCountDto
{
    public string Date { get; set; } = string.Empty;
    public int Count { get; set; }
}

public class ScreenOverviewDto
{
    public int UserCount { get; set; }
    public int RoleCount { get; set; }
    public int OnlineCount { get; set; }
    public int TodayLoginCount { get; set; }
    public int LoginTotal { get; set; }
    public int NoticeCount { get; set; }
    public int PendingTaskCount { get; set; }
    public string? GoviewUrl { get; set; }
    public List<ScreenDailyCountDto> LoginTrend { get; set; } = [];
}

#endregion
