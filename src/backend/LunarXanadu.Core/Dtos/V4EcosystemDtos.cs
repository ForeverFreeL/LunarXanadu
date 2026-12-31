// ------------------------------------------------------------
// 生态与集成扩展 DTO（V4EcosystemDtos.cs）
// 按业务分组包含：支付渠道与订单（Pay*，api/pay）、打印模板与 HTML 渲染（Print*，api/system/print-templates）、
// 微信授权登录（WeChat*，api/auth/wechat）、MQTT 集成（Mqtt*，api/system/mqtt）、
// 金蝶 K3Cloud 与 ReZero 报表（K3* / Report*，api/system/k3cloud 与 api/system/reports），
// 以及数据大屏概览（Screen*，api/screen）；由 PaymentService、PrintTemplateService、WechatService、
// MqttService、K3CloudService、ReZeroService、ScreenService 等应用服务使用。
// ------------------------------------------------------------
using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Core.Dtos;

#region 支付

/// <summary>
/// 支付渠道状态项，用于 GET api/pay/config 返回的 PayConfigDto.Channels 列表，展示单个支付渠道（微信支付或支付宝）的启用、运行模式与凭据完整度，不包含任何密钥明文。
/// </summary>
public class PayChannelDto
{
    /// <summary>
    /// 支付渠道标识：wechat（微信支付）或 alipay（支付宝），固定小写。
    /// </summary>
    public string Channel { get; set; } = string.Empty;
    /// <summary>
    /// 该渠道在配置中是否启用；未启用时创建对应渠道订单会被业务异常拒绝。
    /// </summary>
    public bool Enabled { get; set; }
    /// <summary>
    /// 渠道运行模式，归一化后仅返回 Mock（模拟支付，不调用真实渠道）或 Real（真实调用微信/支付宝接口）；默认 Mock。
    /// </summary>
    public string Mode { get; set; } = "Mock";
    /// <summary>
    /// 渠道必填凭据是否配置完整：微信支付要求 AppId 与 MchId 均非空，支付宝要求 AppId 与 PrivateKeyPem 均非空；仅真实下单时用于判断配置健康度。
    /// </summary>
    public bool Configured { get; set; }
}

/// <summary>
/// 支付渠道配置概览响应模型（GET api/pay/config），返回 wechat 与 alipay 两个渠道的状态列表，供后台展示渠道可用性与当前模式。
/// </summary>
public class PayConfigDto
{
    /// <summary>
    /// 渠道状态列表，依次包含 wechat 与 alipay 两个 PayChannelDto 项。
    /// </summary>
    public List<PayChannelDto> Channels { get; set; } = [];
}

/// <summary>
/// 创建支付订单请求体（POST api/pay/orders）。服务端将金额四舍五入到两位小数并校验大于 0，生成 LX 前缀商户订单号，按渠道与模式返回 mockpay:// 模拟支付链接或微信 Native code_url、支付宝 precreate 签名链接等支付参数；订单初始状态为 0 待支付。
/// </summary>
public class CreatePayOrderRequest
{
    /// <summary>
    /// 支付渠道，必填，默认 wechat，仅允许 wechat 或 alipay；服务端统一转小写处理。
    /// </summary>
    [Required(ErrorMessage = "支付渠道不能为空")]
    [RegularExpression("^(wechat|alipay)$", ErrorMessage = "支付渠道仅支持 wechat 或 alipay")]
    public string Channel { get; set; } = "wechat";

    /// <summary>
    /// 商品标题/订单主题，必填，长度不超过 200 个字符，用于渠道下单展示与订单列表检索。
    /// </summary>
    [Required(ErrorMessage = "商品标题不能为空")]
    [StringLength(200, ErrorMessage = "商品标题长度不能超过 200")]
    public string Subject { get; set; } = string.Empty;

    /// <summary>
    /// 支付金额，单位人民币元，必填，取值范围 0.01 到 1000000，最多按两位小数保存（服务端四舍五入）；落库前校验必须大于 0。
    /// </summary>
    [Range(0.01, 1000000, ErrorMessage = "支付金额必须在 0.01 到 1000000 之间")]
    public decimal Amount { get; set; }

    /// <summary>
    /// 订单备注说明，可选，长度不超过 500 个字符，保存时去除首尾空白。
    /// </summary>
    [StringLength(500, ErrorMessage = "备注长度不能超过 500")]
    public string? Remark { get; set; }

    /// <summary>可选关联业务对象类型（例如 form_data），与 BizId 同时填写。</summary>
    [StringLength(64, ErrorMessage = "业务对象类型长度不能超过 64")]
    public string? BizType { get; set; }

    /// <summary>可选关联业务对象主键，与 BizType 同时填写并校验当前用户具有访问权限。</summary>
    [Range(1, long.MaxValue, ErrorMessage = "业务对象主键必须大于 0")]
    public long? BizId { get; set; }
}

/// <summary>
/// 支付订单分页查询条件（GET api/pay/orders）。继承 PagedQuery 的分页与 Keyword 能力（关键字模糊匹配商户订单号、商品标题或渠道交易号），并可按渠道和订单状态筛选，结果按订单编号倒序。
/// </summary>
public class PayOrderQuery : PagedQuery
{
    /// <summary>
    /// 按支付渠道精确筛选，仅接受 wechat 或 alipay，服务端忽略大小写与首尾空白；为空时不过滤。
    /// </summary>
    public string? Channel { get; set; }
    /// <summary>
    /// 按订单状态精确筛选：0 待支付、1 已支付、2 已退款、3 已关闭；为空时不过滤。
    /// </summary>
    public int? Status { get; set; }
}

/// <summary>
/// 支付订单响应模型，用于订单分页、详情、创建、模拟支付和退款接口返回。包含商户订单号、渠道、金额、状态、渠道交易号、下单支付参数和时间信息；状态流转为 0 待支付、1 已支付、2 已退款（3 已关闭）。
/// </summary>
public class PayOrderDto
{
    /// <summary>
    /// 支付订单主键编号（SysPayOrder.Id）。
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// 商户订单号，全局唯一，格式为 LX + 秒级时间戳 + 6 位随机数，用于与支付渠道对账及回调匹配订单。
    /// </summary>
    public string OutTradeNo { get; set; } = string.Empty;
    /// <summary>
    /// 下单渠道：wechat（微信支付）或 alipay（支付宝）。
    /// </summary>
    public string Channel { get; set; } = string.Empty;
    /// <summary>
    /// 商品标题/订单主题，下单时保存的展示名称。
    /// </summary>
    public string Subject { get; set; } = string.Empty;
    /// <summary>
    /// 订单支付金额，单位人民币元，已四舍五入保留两位小数。
    /// </summary>
    public decimal Amount { get; set; }
    /// <summary>
    /// 订单状态：0 待支付（已下单未入账）、1 已支付（渠道回调或 Mock 模拟入账）、2 已退款（全额退款完成）、3 已关闭。
    /// </summary>
    public int Status { get; set; }
    /// <summary>
    /// 支付渠道返回的交易流水号；Mock 模拟支付时由服务端生成 MOCK{渠道}{时间戳}{订单Id} 形式占位交易号，待支付阶段为 null。
    /// </summary>
    public string? TransactionId { get; set; }
    /// <summary>
    /// 下单时生成的支付参数（JSON 字符串）：Mock 模式包含 mockpay:// 支付链接，Real 模式包含微信 Native 下单返回的 code_url 或支付宝 alipay.trade.precreate 签名链接与参数。
    /// </summary>
    public string? PayParams { get; set; }
    /// <summary>
    /// 订单支付完成时间，由渠道回调入账或 Mock 模拟支付时写入；未支付时为 null。
    /// </summary>
    public DateTime? PaidTime { get; set; }
    /// <summary>
    /// 订单全额退款完成时间，由退款接口在渠道退款成功后写入；未退款时为 null。
    /// </summary>
    public DateTime? RefundTime { get; set; }
    /// <summary>
    /// 订单备注说明，下单时保存，可为空。
    /// </summary>
    public string? Remark { get; set; }
    /// <summary>
    /// 创建该订单的操作人账号，由当前登录用户上下文写入。
    /// </summary>
    public string CreateBy { get; set; } = string.Empty;
    /// <summary>
    /// 订单创建时间，由服务端写入。
    /// </summary>
    public DateTime CreateTime { get; set; }
    /// <summary>关联业务对象类型（例如 form_data），独立支付订单时为 null。</summary>
    public string? BizType { get; set; }
    /// <summary>关联业务对象主键，独立支付订单时为 null。</summary>
    public long? BizId { get; set; }
}

#endregion

#region 打印模板

/// <summary>
/// 打印模板分页查询条件（GET api/system/print-templates）。继承 PagedQuery 分页与 Keyword 能力（关键字模糊匹配模板名称、编码或备注），可按状态筛选，结果按编号倒序。
/// </summary>
public class PrintTemplateQuery : PagedQuery
{
    /// <summary>
    /// 按模板启用状态筛选：0 停用、1 启用；为空时不过滤。
    /// </summary>
    public int? Status { get; set; }
}

/// <summary>
/// 打印模板响应模型，用于模板分页、详情和保存回显。模板内容为可信 HTML 片段，可包含 {{变量名}} 形式占位符，渲染时将占位符替换为 HTML 编码后的变量值；模板编码在未删除模板中唯一。
/// </summary>
public class PrintTemplateDto
{
    /// <summary>
    /// 打印模板主键编号（SysPrintTemplate.Id）。
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// 模板显示名称，最长 128 个字符；渲染结果中作为标题 Title 返回。
    /// </summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>
    /// 模板业务编码，最长 64 个字符，仅允许字母、数字、下划线和短横线，在未删除模板中唯一；用于 PDF 导出文件名（编码_时间戳.pdf）与前端识别。
    /// </summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>
    /// 模板 HTML 内容，最长 50000 个字符，支持 {{变量名}} 占位符（变量名可含字母、数字、下划线、点、短横线）；渲染时对变量值做 HTML 编码后替换，未提供的占位符保持原样。
    /// </summary>
    public string Content { get; set; } = string.Empty;
    /// <summary>
    /// 模板备注说明，可选，长度不超过 500 个字符。
    /// </summary>
    public string? Remark { get; set; }
    /// <summary>
    /// 模板启用状态：0 停用、1 启用。
    /// </summary>
    public int Status { get; set; }
    /// <summary>
    /// 创建该模板的操作人账号，由当前登录用户上下文写入。
    /// </summary>
    public string CreateBy { get; set; } = string.Empty;
    /// <summary>
    /// 模板记录创建时间，由服务端写入。
    /// </summary>
    public DateTime CreateTime { get; set; }
    /// <summary>
    /// 模板最近一次修改时间，新增后未修改时为 null。
    /// </summary>
    public DateTime? UpdateTime { get; set; }
    /// <summary>结构化模板绑定的菜单主键，为空表示兼容旧版 HTML 模板。</summary>
    public long? MenuId { get; set; }
    /// <summary>结构化模板布局配置，为空表示兼容旧版 HTML 模板。</summary>
    public PrintLayoutConfig? LayoutConfig { get; set; }
}

/// <summary>
/// 当前菜单可用打印模板选项（GET api/system/print-templates/by-menu/{menuId}）：仅返回启用且绑定该菜单的模板摘要，
/// 供业务列表页 vxe 表格打印弹窗的“使用打印模板”下拉选择，不返回模板正文与布局配置。
/// </summary>
public class PrintTemplateOptionDto
{
    /// <summary>打印模板主键编号（SysPrintTemplate.Id）。</summary>
    public long Id { get; set; }
    /// <summary>模板显示名称，用于打印弹窗下拉展示。</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>模板业务编码，用于下拉选项辅助识别与打印标题回退。</summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>模板绑定菜单主键（SysPrintTemplate.MenuId），必与请求菜单一致。</summary>
    public long? MenuId { get; set; }
}

/// <summary>
/// 新增或编辑打印模板请求体（POST api/system/print-templates 或 PUT api/system/print-templates/{id}）。服务端去除编码与内容首尾空白并校验编码在未删除模板中唯一（编辑时排除自身）。
/// </summary>
public class SavePrintTemplateRequest
{
    /// <summary>
    /// 模板名称，必填，最长 128 个字符，保存时去除首尾空白。
    /// </summary>
    [Required(ErrorMessage = "模板名称不能为空")]
    [StringLength(128, ErrorMessage = "模板名称长度不能超过 128")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 模板编码，必填，最长 64 个字符，需匹配 ^[a-zA-Z0-9_-]+$（仅字母、数字、下划线和短横线），在未删除模板中唯一，重复时业务异常拒绝。
    /// </summary>
    [Required(ErrorMessage = "模板编码不能为空")]
    [StringLength(64, ErrorMessage = "模板编码长度不能超过 64")]
    [RegularExpression("^[a-zA-Z0-9_-]+$", ErrorMessage = "模板编码只能包含字母、数字、下划线和短横线")]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 兼容旧版 HTML 模板内容，最长 50000 个字符；未提供结构化 LayoutConfig 时必填，支持 {{变量名}} 占位符。
    /// </summary>
    [StringLength(50000, ErrorMessage = "模板内容长度不能超过 50000")]
    public string Content { get; set; } = string.Empty;

    /// <summary>结构化模板绑定的菜单主键；配置 LayoutConfig 时必填且菜单需已绑定数据表或视图。</summary>
    public long? MenuId { get; set; }

    /// <summary>结构化打印模板布局配置；提供时按绑定菜单的数据源渲染字段与明细表格。</summary>
    public PrintLayoutConfig? LayoutConfig { get; set; }

    /// <summary>
    /// 模板备注说明，可选，最长 500 个字符，保存时去除首尾空白。
    /// </summary>
    [StringLength(500)]
    public string? Remark { get; set; }

    /// <summary>
    /// 模板状态：0 停用、1 启用，取值范围 0-1，默认 1。
    /// </summary>
    [Range(0, 1)]
    public int Status { get; set; } = 1;
}

/// <summary>
/// 打印模板渲染请求体，用于 HTML 预览渲染（POST api/system/print-templates/render）与服务端 PDF 导出（POST render-pdf）。
/// </summary>
public class PrintRenderRequest
{
    /// <summary>
    /// 待渲染的打印模板主键编号，必填且必须大于 0；模板不存在或已删除时返回 404 业务异常。
    /// </summary>
    [Range(1, long.MaxValue, ErrorMessage = "模板不能为空")]
    public long TemplateId { get; set; }

    /// <summary>
    /// 模板占位符变量字典，键为 {{}} 中的变量名（匹配时忽略大小写），值为待替换文本；值为空按空字符串处理，变量值写入模板前会进行 HTML 编码防止标签/脚本注入。
    /// </summary>
    public Dictionary<string, string>? Variables { get; set; }

    /// <summary>结构化模板按数据源主键打印单条记录时的记录 ID；留空时取数据源前 50 条用于预览/列表打印。</summary>
    public long? RecordId { get; set; }

    /// <summary>
    /// 可选关联业务对象类型（例如 form_data、pay_order、approval_instance、notice），
    /// 与 BizId 同时提供时先校验当前用户对来源业务对象的访问权限，渲染成功后写入打印记录并可通过通用关联查询追溯。
    /// </summary>
    [StringLength(64, ErrorMessage = "业务对象类型长度不能超过 64")]
    public string? BizType { get; set; }

    /// <summary>可选关联业务对象主键，与 BizType 同时填写；当前用户无权访问来源业务对象时返回 403。</summary>
    [Range(1, long.MaxValue, ErrorMessage = "业务对象主键必须大于 0")]
    public long? BizId { get; set; }
}

/// <summary>
/// 打印模板 HTML 渲染响应模型（POST api/system/print-templates/render），返回模板编码、标题（模板名称）以及替换占位符后的 HTML 片段，用于前端在线预览或浏览器打印。
/// </summary>
public class PrintRenderResultDto
{
    /// <summary>
    /// 被渲染模板的业务编码（PrintTemplate.Code），便于前端定位模板。
    /// </summary>
    public string TemplateCode { get; set; } = string.Empty;
    /// <summary>
    /// 渲染标题，取模板名称（PrintTemplate.Name）。
    /// </summary>
    public string Title { get; set; } = string.Empty;
    /// <summary>
    /// 渲染后的 HTML 片段：模板中的 {{变量名}} 占位符已替换为经 HTML 编码的变量值，未匹配的占位符保持原样。
    /// </summary>
    public string Html { get; set; } = string.Empty;
}

#endregion

#region 微信登录

/// <summary>
/// 微信授权登录请求体（POST api/auth/wechat/login，匿名并受登录限流保护）。Mock 模式按 code 派生稳定模拟 openid；Real 模式调用微信 jscode2session 换取 openid，随后绑定或自动创建本地用户并签发令牌。
/// </summary>
public class WeChatLoginRequest
{
    /// <summary>
    /// 微信小程序登录授权码（jscode2session 的 js_code），必填，长度不超过 128 个字符；使用前去除首尾空白，为空时报错。
    /// </summary>
    [Required(ErrorMessage = "微信授权 code 不能为空")]
    [StringLength(128)]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 可选的微信昵称，长度不超过 64 个字符；自动创建本地用户时作为显示名称（Name），已有绑定用户时不覆盖。
    /// </summary>
    [StringLength(64)]
    public string? Nickname { get; set; }

    /// <summary>
    /// 可选的微信头像 URL，长度不超过 512 个字符；自动创建本地用户时写入 Avatar 字段。
    /// </summary>
    [StringLength(512)]
    public string? Avatar { get; set; }
}

/// <summary>
/// 微信登录配置摘要响应模型（GET api/auth/wechat/config，匿名公开），返回是否启用、运行模式以及 AppId/AppSecret 是否齐备，不暴露密钥明文，供前端决定是否展示微信登录入口。
/// </summary>
public class WeChatConfigDto
{
    /// <summary>
    /// 微信登录功能总开关，对应配置项 WeChat:Enabled；关闭时登录接口返回“微信登录未启用”。
    /// </summary>
    public bool Enabled { get; set; }
    /// <summary>
    /// 运行模式，归一化后仅返回 Mock（不访问微信服务器，按 code 派生模拟 openid）或 Real（调用微信 jscode2session 接口）；默认 Mock。
    /// </summary>
    public string Mode { get; set; } = "Mock";
    /// <summary>
    /// AppId 与 AppSecret 是否均已配置非空；Real 模式下二者缺一会导致登录失败。
    /// </summary>
    public bool AppIdConfigured { get; set; }
}

#endregion

#region MQTT

/// <summary>
/// MQTT 集成状态响应模型（GET api/system/mqtt/status），返回启用开关、运行模式、Broker 地址端口、默认发布/订阅主题及基础配置是否完整，供前端展示与排查。
/// </summary>
public class MqttStatusDto
{
    /// <summary>
    /// MQTT 集成总开关；未启用时发布接口直接返回业务异常。
    /// </summary>
    public bool Enabled { get; set; }
    /// <summary>
    /// MQTT 发布模式，归一化后为 Real（通过 TCP 连接 Broker 发布）或 Log（仅写入领域事件日志不实际外发），默认 Log。
    /// </summary>
    public string Mode { get; set; } = "Log";
    /// <summary>
    /// MQTT Broker 主机地址，配置为空时视为未配置完成。
    /// </summary>
    public string Host { get; set; } = string.Empty;
    /// <summary>
    /// MQTT Broker 端口号（如 1883），必须大于 0 才视为配置完整。
    /// </summary>
    public int Port { get; set; }
    /// <summary>
    /// 默认发布主题；发布请求未显式指定 Topic 时使用该主题，二者均为空时发布接口报错。
    /// </summary>
    public string PublishTopic { get; set; } = string.Empty;
    /// <summary>
    /// 系统配置的订阅主题，供订阅端或前端展示当前订阅通道。
    /// </summary>
    public string SubscribeTopic { get; set; } = string.Empty;
    /// <summary>
    /// 配置是否完整：Host 非空且 Port 大于 0 时为 true；Real 模式发布前会据此校验，配置不完整抛出业务异常。
    /// </summary>
    public bool Configured { get; set; }
}

/// <summary>
/// MQTT 消息发布请求体（POST api/system/mqtt/publish）。发布时会将消息同时写入领域事件表（按月分表），便于审计与排查；未启用 MQTT 时会拒绝请求。
/// </summary>
public class MqttPublishRequest
{
    /// <summary>
    /// 可选发布主题，长度不超过 200 个字符；为空或空白时回退使用系统配置的默认发布主题 PublishTopic，去除首尾空白。
    /// </summary>
    [StringLength(200)]
    public string? Topic { get; set; }

    /// <summary>
    /// 待发布的消息体文本，必填，长度不超过 4000 个字符；写入领域事件时若超长会截断为前 4000 个字符。
    /// </summary>
    [Required(ErrorMessage = "消息内容不能为空")]
    [StringLength(4000)]
    public string Payload { get; set; } = string.Empty;

    /// <summary>
    /// 可选事件名称，长度不超过 64 个字符；为空时默认使用 MqttPublished，作为领域事件记录的 EventName 保存。
    /// </summary>
    [StringLength(64)]
    public string? EventName { get; set; }
}

/// <summary>
/// MQTT 消息发布结果响应模型（POST api/system/mqtt/publish），回显实际运行模式、发布主题、事件名及结果说明。
/// </summary>
public class MqttPublishResultDto
{
    /// <summary>
    /// 实际使用的发布模式：Real 或 Log。
    /// </summary>
    public string Mode { get; set; } = string.Empty;
    /// <summary>
    /// 实际发布的目标主题（请求指定值或配置的默认发布主题）。
    /// </summary>
    public string Topic { get; set; } = string.Empty;
    /// <summary>
    /// 实际写入领域事件的事件名称（请求指定值或默认 MqttPublished）。
    /// </summary>
    public string EventName { get; set; } = string.Empty;
    /// <summary>
    /// 结果提示：Log 模式提示已模拟发布并写入事件日志，Real 模式提示已发布到 MQTT Broker。
    /// </summary>
    public string Message { get; set; } = string.Empty;
}

#endregion

#region 金蝶 K3Cloud / ReZero 报表

/// <summary>
/// 金蝶 K3Cloud 集成状态响应模型（GET api/system/k3cloud/status），返回启用开关、运行模式、关键配置是否齐全及服务地址，不发起远程请求。
/// </summary>
public class K3CloudStatusDto
{
    /// <summary>
    /// K3Cloud 集成总开关；未启用时连接测试与业务服务调用均会被拒绝。
    /// </summary>
    public bool Enabled { get; set; }
    /// <summary>
    /// 运行模式，归一化后仅返回 Mock（返回模拟结果，不访问金蝶）或 Real（调用真实 K3Cloud WebAPI），默认 Mock。
    /// </summary>
    public string Mode { get; set; } = "Mock";
    /// <summary>
    /// 配置是否完整：BaseUrl 与 AcctId 均非空时为 true；完整真实调用还需配置 UserName、Password 等凭据。
    /// </summary>
    public bool Configured { get; set; }
    /// <summary>
    /// 金蝶 K3Cloud 服务根地址（如 https://host/k3cloud），真实模式在其后拼接 /k3cloud/{serviceName}.common.kdsvc。
    /// </summary>
    public string BaseUrl { get; set; } = string.Empty;
}

/// <summary>
/// 金蝶 K3Cloud 业务服务调用请求体（POST api/system/k3cloud/execute）。Real 模式先调用 ValidateUser 登录换 Cookie，再请求目标业务服务接口；Mock 模式回显参数并返回模拟成功。
/// </summary>
public class K3ExecuteRequest
{
    /// <summary>
    /// 金蝶业务服务名（如 Kingdee.BOS.WebApi.ServicesStub.DynamicFormService.Save），必填，长度不超过 200，需匹配 ^[A-Za-z0-9_.]+$（仅字母、数字、点和下划线）。
    /// </summary>
    [Required(ErrorMessage = "服务名不能为空")]
    [StringLength(200)]
    [RegularExpression("^[A-Za-z0-9_.]+$", ErrorMessage = "服务名只能包含字母、数字、点和下划线")]
    public string ServiceName { get; set; } = string.Empty;

    /// <summary>
    /// 可选的服务参数 JSON 字符串，长度不超过 20000；真实模式要求为合法 JSON，数组直接透传，对象或其他值会被包装为单元素数组后作为 parameters 提交；格式非法时报错。
    /// </summary>
    [StringLength(20000)]
    public string? ParametersJson { get; set; }
}

/// <summary>
/// 金蝶 K3Cloud 调用结果响应模型，用于连接测试与业务服务调用返回运行模式、成功标记、服务名、提示信息和截断后的原始响应。
/// </summary>
public class K3ExecuteResultDto
{
    /// <summary>
    /// 本次执行使用的运行模式：Mock 或 Real。
    /// </summary>
    public string Mode { get; set; } = "Mock";
    /// <summary>
    /// 调用是否成功：Mock 模式为 true；Real 模式根据 K3Cloud 返回的 LoginResultType/IsSuccess 判断，失败时可能以业务异常返回或标记 false。
    /// </summary>
    public bool Success { get; set; }
    /// <summary>
    /// 实际调用的金蝶服务名（连接测试固定为 ValidateUser）。
    /// </summary>
    public string ServiceName { get; set; } = string.Empty;
    /// <summary>
    /// 中文结果说明，如“模拟连接成功”“K3Cloud 登录验证成功”或“调用成功”等。
    /// </summary>
    public string Message { get; set; } = string.Empty;
    /// <summary>
    /// 金蝶接口返回的原始响应文本，超过 20000 个字符会截断保存；Mock 模式返回包含回显参数的模拟 JSON，供排查问题使用。
    /// </summary>
    public string? Raw { get; set; }
}

/// <summary>
/// ReZero 报表集成状态响应模型（GET api/system/reports/status），返回启用开关、运行模式、BaseUrl 是否配置以及服务地址，不访问远端服务。
/// </summary>
public class ReZeroStatusDto
{
    /// <summary>
    /// ReZero 报表插件总开关；未启用时报表清单与渲染接口返回业务异常。
    /// </summary>
    public bool Enabled { get; set; }
    /// <summary>
    /// 运行模式，归一化后仅返回 Mock（使用本地数据生成示例报表）或 Real（调用 ReZero 报表网关），默认 Mock。
    /// </summary>
    public string Mode { get; set; } = "Mock";
    /// <summary>
    /// 配置是否完整：BaseUrl 非空时为 true。
    /// </summary>
    public bool Configured { get; set; }
    /// <summary>
    /// ReZero 报表网关服务根地址，真实模式在其后拼接配置的清单/渲染路径并发起 HTTP 请求。
    /// </summary>
    public string BaseUrl { get; set; } = string.Empty;
}

/// <summary>
/// 报表清单项模型，描述 ReZero 报表的编码、名称和说明，用于报表列表展示与按编码渲染。
/// </summary>
public class ReportItemDto
{
    /// <summary>
    /// 报表编码，全局标识一张报表（如 Mock 内置的 user_stats、login_trend、approval_overview），渲染接口按编码转小写后匹配。
    /// </summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>
    /// 报表显示名称。
    /// </summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>
    /// 报表说明文字，可为空，描述报表统计内容或用途。
    /// </summary>
    public string? Description { get; set; }
}

/// <summary>
/// ReZero 报表清单响应模型（GET api/system/reports/list），返回当前运行模式、可用报表列表；真实模式响应不是合法 JSON 时会保留原始文本。
/// </summary>
public class ReportListDto
{
    /// <summary>
    /// 本次清单获取使用的运行模式：Mock 或 Real。
    /// </summary>
    public string Mode { get; set; } = "Mock";
    /// <summary>
    /// 可用报表条目列表；Mock 模式返回内置的三张示例报表，Real 模式解析网关返回数组或 data/items/reports/result 包装结构得到。
    /// </summary>
    public List<ReportItemDto> Reports { get; set; } = [];
    /// <summary>
    /// 真实模式响应无法解析为标准报表 JSON 时保留的原始响应文本，供排查；正常解析时为 null。
    /// </summary>
    public string? Raw { get; set; }
}

/// <summary>
/// 报表渲染请求体（POST api/system/reports/render）。Mock 模式基于本地数据库生成示例表格；Real 模式将 reportCode 与 params 转发到 ReZero 渲染接口。
/// </summary>
public class ReportRenderRequest
{
    /// <summary>
    /// 报表编码，必填，长度不超过 64 个字符；服务端会去除首尾空白并统一转为小写后匹配。
    /// </summary>
    [Required(ErrorMessage = "报表编码不能为空")]
    [StringLength(64)]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 报表查询参数字典，键为参数名、值为任意 JSON 元素，可为空；Real 模式原样放进请求体 params 字段，Mock 模式当前未使用该参数。
    /// </summary>
    public Dictionary<string, JsonElement>? Params { get; set; }
}

/// <summary>
/// 报表渲染结果响应模型（POST api/system/reports/render）。Mock 模式返回本地计算的列与行数据，Real 模式主要返回原始响应文本 Raw 供调用方解析。
/// </summary>
public class ReportRenderResultDto
{
    /// <summary>
    /// 本次渲染使用的运行模式：Mock 或 Real。
    /// </summary>
    public string Mode { get; set; } = "Mock";
    /// <summary>
    /// 实际渲染的报表编码（规范化小写）。
    /// </summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>
    /// 报表标题；Mock 模式为内置报表中文名称，Real 模式当前回填报表编码。
    /// </summary>
    public string Title { get; set; } = string.Empty;
    /// <summary>
    /// 表格列名列表，按展示顺序排列；Mock 模式返回生成的固定列，Real 模式为空集合。
    /// </summary>
    public List<string> Columns { get; set; } = [];
    /// <summary>
    /// 表格数据行列表，每行为“列名→单元格值”的字典（值可能为字符串、数字或 null）；Mock 模式按本地统计结果生成，Real 模式为空集合。
    /// </summary>
    public List<Dictionary<string, object?>> Rows { get; set; } = [];
    /// <summary>
    /// Real 模式调用 ReZero 渲染接口返回的原始响应文本，供前端或调用方按实际报表协议解析；Mock 模式为 null。
    /// </summary>
    public string? Raw { get; set; }
}

#endregion

#region 数据大屏

/// <summary>
/// 数据大屏每日登录趋势项（ScreenOverviewDto.LoginTrend 的元素），表示某一天的成功登录次数。
/// </summary>
public class ScreenDailyCountDto
{
    /// <summary>
    /// 统计日期标签，格式为 MM-dd（如 12-30），由大屏服务按最近七天依次生成。
    /// </summary>
    public string Date { get; set; } = string.Empty;
    /// <summary>
    /// 该日期内成功登录的次数（仅统计 Success=true 的登录日志）。
    /// </summary>
    public int Count { get; set; }
}

/// <summary>
/// 数据大屏全局概览统计响应模型（GET api/screen/overview），聚合用户、角色、在线会话、登录、公告、待处理后台任务等实时指标，并提供近七天登录趋势与 GoView 大屏地址。
/// </summary>
public class ScreenOverviewDto
{
    /// <summary>
    /// 未删除用户总数（包含启用与禁用用户）。
    /// </summary>
    public int UserCount { get; set; }
    /// <summary>
    /// 未删除角色总数。
    /// </summary>
    public int RoleCount { get; set; }
    /// <summary>
    /// 当前未过期的在线会话数量（按会话过期时间晚于当前时间统计）。
    /// </summary>
    public int OnlineCount { get; set; }
    /// <summary>
    /// 今日成功登录次数（从当天 00:00 起统计 Success=true 的登录日志）。
    /// </summary>
    public int TodayLoginCount { get; set; }
    /// <summary>
    /// 历史登录日志总条数（成功与失败均计入）。
    /// </summary>
    public int LoginTotal { get; set; }
    /// <summary>
    /// 当前启用且未删除的系统公告数量（Status=1）。
    /// </summary>
    public int NoticeCount { get; set; }
    /// <summary>
    /// 未删除且处于待处理或处理中状态（Status 为 0 或 1）的后台任务数量。
    /// </summary>
    public int PendingTaskCount { get; set; }
    /// <summary>
    /// GoView 大屏嵌入地址，取自系统配置项 screen.goview.url，未配置或为空白时为 null。
    /// </summary>
    public string? GoviewUrl { get; set; }
    /// <summary>
    /// 最近七天按日统计的成功登录趋势列表，按时间从早到晚排列（共 7 项，含 Date 与 Count）。
    /// </summary>
    public List<ScreenDailyCountDto> LoginTrend { get; set; } = [];
}

#endregion
