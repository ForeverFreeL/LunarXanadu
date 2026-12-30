// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Dtos/V4EcosystemDtos.cs（核心领域模型、DTO、通用配置与抽象接口）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Core.Dtos;

#region 支付

/// <summary>
/// PayChannelDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4EcosystemDtos.cs）
/// </summary>
public class PayChannelDto
{
    /// <summary>
    /// Channel 属性：渠道
    /// </summary>
    public string Channel { get; set; } = string.Empty;
    /// <summary>
    /// Enabled 属性：已启用
    /// </summary>
    public bool Enabled { get; set; }
    /// <summary>
    /// Mode 属性：模式
    /// </summary>
    public string Mode { get; set; } = "Mock";
    /// <summary>
    /// Configured 属性：Configured
    /// </summary>
    public bool Configured { get; set; }
}

/// <summary>
/// PayConfigDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4EcosystemDtos.cs）
/// </summary>
public class PayConfigDto
{
    /// <summary>
    /// Channels 属性：渠道
    /// </summary>
    public List<PayChannelDto> Channels { get; set; } = [];
}

/// <summary>
/// CreatePayOrderRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4EcosystemDtos.cs）
/// </summary>
public class CreatePayOrderRequest
{
    /// <summary>
    /// Channel 属性：渠道
    /// </summary>
    [Required(ErrorMessage = "支付渠道不能为空")]
    [RegularExpression("^(wechat|alipay)$", ErrorMessage = "支付渠道仅支持 wechat 或 alipay")]
    public string Channel { get; set; } = "wechat";

    /// <summary>
    /// Subject 属性：标题
    /// </summary>
    [Required(ErrorMessage = "商品标题不能为空")]
    [StringLength(200, ErrorMessage = "商品标题长度不能超过 200")]
    public string Subject { get; set; } = string.Empty;

    /// <summary>
    /// Amount 属性：金额
    /// </summary>
    [Range(0.01, 1000000, ErrorMessage = "支付金额必须在 0.01 到 1000000 之间")]
    public decimal Amount { get; set; }

    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    [StringLength(500, ErrorMessage = "备注长度不能超过 500")]
    public string? Remark { get; set; }
}

/// <summary>
/// PayOrderQuery：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4EcosystemDtos.cs）
/// </summary>
public class PayOrderQuery : PagedQuery
{
    /// <summary>
    /// Channel 属性：渠道
    /// </summary>
    public string? Channel { get; set; }
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int? Status { get; set; }
}

/// <summary>
/// PayOrderDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4EcosystemDtos.cs）
/// </summary>
public class PayOrderDto
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// OutTradeNo 属性：输出交易 No
    /// </summary>
    public string OutTradeNo { get; set; } = string.Empty;
    /// <summary>
    /// Channel 属性：渠道
    /// </summary>
    public string Channel { get; set; } = string.Empty;
    /// <summary>
    /// Subject 属性：标题
    /// </summary>
    public string Subject { get; set; } = string.Empty;
    /// <summary>
    /// Amount 属性：金额
    /// </summary>
    public decimal Amount { get; set; }
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int Status { get; set; }
    /// <summary>
    /// TransactionId 属性：Transaction 编号
    /// </summary>
    public string? TransactionId { get; set; }
    /// <summary>
    /// PayParams 属性：支付参数
    /// </summary>
    public string? PayParams { get; set; }
    /// <summary>
    /// PaidTime 属性：Paid 时间
    /// </summary>
    public DateTime? PaidTime { get; set; }
    /// <summary>
    /// RefundTime 属性：退款时间
    /// </summary>
    public DateTime? RefundTime { get; set; }
    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    public string? Remark { get; set; }
    /// <summary>
    /// CreateBy 属性：创建按
    /// </summary>
    public string CreateBy { get; set; } = string.Empty;
    /// <summary>
    /// CreateTime 属性：创建时间
    /// </summary>
    public DateTime CreateTime { get; set; }
}

#endregion

#region 打印模板

/// <summary>
/// PrintTemplateQuery：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4EcosystemDtos.cs）
/// </summary>
public class PrintTemplateQuery : PagedQuery
{
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int? Status { get; set; }
}

/// <summary>
/// PrintTemplateDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4EcosystemDtos.cs）
/// </summary>
public class PrintTemplateDto
{
    /// <summary>
    /// Id 属性：编号
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>
    /// Code 属性：编码
    /// </summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>
    /// Content 属性：内容
    /// </summary>
    public string Content { get; set; } = string.Empty;
    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    public string? Remark { get; set; }
    /// <summary>
    /// Status 属性：状态
    /// </summary>
    public int Status { get; set; }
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
/// SavePrintTemplateRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4EcosystemDtos.cs）
/// </summary>
public class SavePrintTemplateRequest
{
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    [Required(ErrorMessage = "模板名称不能为空")]
    [StringLength(128, ErrorMessage = "模板名称长度不能超过 128")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Code 属性：编码
    /// </summary>
    [Required(ErrorMessage = "模板编码不能为空")]
    [StringLength(64, ErrorMessage = "模板编码长度不能超过 64")]
    [RegularExpression("^[a-zA-Z0-9_-]+$", ErrorMessage = "模板编码只能包含字母、数字、下划线和短横线")]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// Content 属性：内容
    /// </summary>
    [Required(ErrorMessage = "模板内容不能为空")]
    [StringLength(50000, ErrorMessage = "模板内容长度不能超过 50000")]
    public string Content { get; set; } = string.Empty;

    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    [StringLength(500)]
    public string? Remark { get; set; }

    /// <summary>
    /// Status 属性：状态
    /// </summary>
    [Range(0, 1)]
    public int Status { get; set; } = 1;
}

/// <summary>
/// PrintRenderRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4EcosystemDtos.cs）
/// </summary>
public class PrintRenderRequest
{
    /// <summary>
    /// TemplateId 属性：模板编号
    /// </summary>
    [Range(1, long.MaxValue, ErrorMessage = "模板不能为空")]
    public long TemplateId { get; set; }

    /// <summary>
    /// Variables 属性：Variables
    /// </summary>
    public Dictionary<string, string>? Variables { get; set; }
}

/// <summary>
/// PrintRenderResultDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4EcosystemDtos.cs）
/// </summary>
public class PrintRenderResultDto
{
    /// <summary>
    /// TemplateCode 属性：模板编码
    /// </summary>
    public string TemplateCode { get; set; } = string.Empty;
    /// <summary>
    /// Title 属性：标题
    /// </summary>
    public string Title { get; set; } = string.Empty;
    /// <summary>
    /// Html 属性：Html
    /// </summary>
    public string Html { get; set; } = string.Empty;
}

#endregion

#region 微信登录

/// <summary>
/// WeChatLoginRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4EcosystemDtos.cs）
/// </summary>
public class WeChatLoginRequest
{
    /// <summary>
    /// Code 属性：编码
    /// </summary>
    [Required(ErrorMessage = "微信授权 code 不能为空")]
    [StringLength(128)]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// Nickname 属性：昵称
    /// </summary>
    [StringLength(64)]
    public string? Nickname { get; set; }

    /// <summary>
    /// Avatar 属性：头像
    /// </summary>
    [StringLength(512)]
    public string? Avatar { get; set; }
}

/// <summary>
/// WeChatConfigDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4EcosystemDtos.cs）
/// </summary>
public class WeChatConfigDto
{
    /// <summary>
    /// Enabled 属性：已启用
    /// </summary>
    public bool Enabled { get; set; }
    /// <summary>
    /// Mode 属性：模式
    /// </summary>
    public string Mode { get; set; } = "Mock";
    /// <summary>
    /// AppIdConfigured 属性：应用编号 Configured
    /// </summary>
    public bool AppIdConfigured { get; set; }
}

#endregion

#region MQTT

/// <summary>
/// MqttStatusDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4EcosystemDtos.cs）
/// </summary>
public class MqttStatusDto
{
    /// <summary>
    /// Enabled 属性：已启用
    /// </summary>
    public bool Enabled { get; set; }
    /// <summary>
    /// Mode 属性：模式
    /// </summary>
    public string Mode { get; set; } = "Log";
    /// <summary>
    /// Host 属性：主机
    /// </summary>
    public string Host { get; set; } = string.Empty;
    /// <summary>
    /// Port 属性：端口
    /// </summary>
    public int Port { get; set; }
    /// <summary>
    /// PublishTopic 属性：发布 Topic
    /// </summary>
    public string PublishTopic { get; set; } = string.Empty;
    /// <summary>
    /// SubscribeTopic 属性：订阅 Topic
    /// </summary>
    public string SubscribeTopic { get; set; } = string.Empty;
    /// <summary>
    /// Configured 属性：Configured
    /// </summary>
    public bool Configured { get; set; }
}

/// <summary>
/// MqttPublishRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4EcosystemDtos.cs）
/// </summary>
public class MqttPublishRequest
{
    /// <summary>
    /// Topic 属性：Topic
    /// </summary>
    [StringLength(200)]
    public string? Topic { get; set; }

    /// <summary>
    /// Payload 属性：负载
    /// </summary>
    [Required(ErrorMessage = "消息内容不能为空")]
    [StringLength(4000)]
    public string Payload { get; set; } = string.Empty;

    /// <summary>
    /// EventName 属性：事件名称
    /// </summary>
    [StringLength(64)]
    public string? EventName { get; set; }
}

/// <summary>
/// MqttPublishResultDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4EcosystemDtos.cs）
/// </summary>
public class MqttPublishResultDto
{
    /// <summary>
    /// Mode 属性：模式
    /// </summary>
    public string Mode { get; set; } = string.Empty;
    /// <summary>
    /// Topic 属性：Topic
    /// </summary>
    public string Topic { get; set; } = string.Empty;
    /// <summary>
    /// EventName 属性：事件名称
    /// </summary>
    public string EventName { get; set; } = string.Empty;
    /// <summary>
    /// Message 属性：消息
    /// </summary>
    public string Message { get; set; } = string.Empty;
}

#endregion

#region 金蝶 K3Cloud / ReZero 报表

/// <summary>
/// K3CloudStatusDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4EcosystemDtos.cs）
/// </summary>
public class K3CloudStatusDto
{
    /// <summary>
    /// Enabled 属性：已启用
    /// </summary>
    public bool Enabled { get; set; }
    /// <summary>
    /// Mode 属性：模式
    /// </summary>
    public string Mode { get; set; } = "Mock";
    /// <summary>
    /// Configured 属性：Configured
    /// </summary>
    public bool Configured { get; set; }
    /// <summary>
    /// BaseUrl 属性：基础链接
    /// </summary>
    public string BaseUrl { get; set; } = string.Empty;
}

/// <summary>
/// K3ExecuteRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4EcosystemDtos.cs）
/// </summary>
public class K3ExecuteRequest
{
    /// <summary>
    /// ServiceName 属性：服务名称
    /// </summary>
    [Required(ErrorMessage = "服务名不能为空")]
    [StringLength(200)]
    [RegularExpression("^[A-Za-z0-9_.]+$", ErrorMessage = "服务名只能包含字母、数字、点和下划线")]
    public string ServiceName { get; set; } = string.Empty;

    /// <summary>
    /// ParametersJson 属性：ParametersJson
    /// </summary>
    [StringLength(20000)]
    public string? ParametersJson { get; set; }
}

/// <summary>
/// K3ExecuteResultDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4EcosystemDtos.cs）
/// </summary>
public class K3ExecuteResultDto
{
    /// <summary>
    /// Mode 属性：模式
    /// </summary>
    public string Mode { get; set; } = "Mock";
    /// <summary>
    /// Success 属性：成功
    /// </summary>
    public bool Success { get; set; }
    /// <summary>
    /// ServiceName 属性：服务名称
    /// </summary>
    public string ServiceName { get; set; } = string.Empty;
    /// <summary>
    /// Message 属性：消息
    /// </summary>
    public string Message { get; set; } = string.Empty;
    /// <summary>
    /// Raw 属性：Raw
    /// </summary>
    public string? Raw { get; set; }
}

/// <summary>
/// ReZeroStatusDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4EcosystemDtos.cs）
/// </summary>
public class ReZeroStatusDto
{
    /// <summary>
    /// Enabled 属性：已启用
    /// </summary>
    public bool Enabled { get; set; }
    /// <summary>
    /// Mode 属性：模式
    /// </summary>
    public string Mode { get; set; } = "Mock";
    /// <summary>
    /// Configured 属性：Configured
    /// </summary>
    public bool Configured { get; set; }
    /// <summary>
    /// BaseUrl 属性：基础链接
    /// </summary>
    public string BaseUrl { get; set; } = string.Empty;
}

/// <summary>
/// ReportItemDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4EcosystemDtos.cs）
/// </summary>
public class ReportItemDto
{
    /// <summary>
    /// Code 属性：编码
    /// </summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>
    /// Description 属性：描述
    /// </summary>
    public string? Description { get; set; }
}

/// <summary>
/// ReportListDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4EcosystemDtos.cs）
/// </summary>
public class ReportListDto
{
    /// <summary>
    /// Mode 属性：模式
    /// </summary>
    public string Mode { get; set; } = "Mock";
    /// <summary>
    /// Reports 属性：Reports
    /// </summary>
    public List<ReportItemDto> Reports { get; set; } = [];
    /// <summary>
    /// Raw 属性：Raw
    /// </summary>
    public string? Raw { get; set; }
}

/// <summary>
/// ReportRenderRequest：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4EcosystemDtos.cs）
/// </summary>
public class ReportRenderRequest
{
    /// <summary>
    /// Code 属性：编码
    /// </summary>
    [Required(ErrorMessage = "报表编码不能为空")]
    [StringLength(64)]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// Params 属性：参数
    /// </summary>
    public Dictionary<string, JsonElement>? Params { get; set; }
}

/// <summary>
/// ReportRenderResultDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4EcosystemDtos.cs）
/// </summary>
public class ReportRenderResultDto
{
    /// <summary>
    /// Mode 属性：模式
    /// </summary>
    public string Mode { get; set; } = "Mock";
    /// <summary>
    /// Code 属性：编码
    /// </summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>
    /// Title 属性：标题
    /// </summary>
    public string Title { get; set; } = string.Empty;
    /// <summary>
    /// Columns 属性：表格列
    /// </summary>
    public List<string> Columns { get; set; } = [];
    /// <summary>
    /// Rows 属性：表格数据
    /// </summary>
    public List<Dictionary<string, object?>> Rows { get; set; } = [];
    /// <summary>
    /// Raw 属性：Raw
    /// </summary>
    public string? Raw { get; set; }
}

#endregion

#region 数据大屏

/// <summary>
/// ScreenDailyCountDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4EcosystemDtos.cs）
/// </summary>
public class ScreenDailyCountDto
{
    /// <summary>
    /// Date 属性：日期
    /// </summary>
    public string Date { get; set; } = string.Empty;
    /// <summary>
    /// Count 属性：数量
    /// </summary>
    public int Count { get; set; }
}

/// <summary>
/// ScreenOverviewDto：数据传输对象（src/backend/LunarXanadu.Core/Dtos/V4EcosystemDtos.cs）
/// </summary>
public class ScreenOverviewDto
{
    /// <summary>
    /// UserCount 属性：用户数量
    /// </summary>
    public int UserCount { get; set; }
    /// <summary>
    /// RoleCount 属性：角色数量
    /// </summary>
    public int RoleCount { get; set; }
    /// <summary>
    /// OnlineCount 属性：在线数量
    /// </summary>
    public int OnlineCount { get; set; }
    /// <summary>
    /// TodayLoginCount 属性：Today 登录数量
    /// </summary>
    public int TodayLoginCount { get; set; }
    /// <summary>
    /// LoginTotal 属性：登录总数
    /// </summary>
    public int LoginTotal { get; set; }
    /// <summary>
    /// NoticeCount 属性：公告数量
    /// </summary>
    public int NoticeCount { get; set; }
    /// <summary>
    /// PendingTaskCount 属性：待处理任务数量
    /// </summary>
    public int PendingTaskCount { get; set; }
    /// <summary>
    /// GoviewUrl 属性：Goview 链接
    /// </summary>
    public string? GoviewUrl { get; set; }
    /// <summary>
    /// LoginTrend 属性：登录 Trend
    /// </summary>
    public List<ScreenDailyCountDto> LoginTrend { get; set; } = [];
}

#endregion
