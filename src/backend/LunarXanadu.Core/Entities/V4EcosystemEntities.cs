// ------------------------------------------------------------
// 文件说明：核心实体——V4 生态扩展数据表模型（支付订单、打印模板）。
// 主要职责：为支付中心（微信支付与支付宝、Mock/Real 模式、订单支付与退款状态流转）和打印模板中心（HTML 模板、{{变量}} 占位符渲染、浏览器打印或另存 PDF）提供持久化结构，均继承租户级 EntityBase。
// ------------------------------------------------------------
using SqlSugar;

namespace LunarXanadu.Core.Entities;

/// <summary>
/// 支付订单（sys_pay_order）。记录支付中心创建的商户订单及微信支付或支付宝渠道的支付参数与状态流转，支持 Mock 模拟支付与 Real 渠道下单、回调入账和退款；金额单位为人民币元并保留两位小数。
/// </summary>
[SugarTable("sys_pay_order")]
public class SysPayOrder : BusinessEntityBase
{
    /// <summary>
    /// 商户订单号，由系统生成（LX 前缀加秒级时间戳和 6 位随机数），作为本地订单与支付渠道下单、回调匹配及退款的业务主键。
    /// </summary>
    [SugarColumn(ColumnName = "out_trade_no", Length = 64, IsNullable = false)]
    public string OutTradeNo { get; set; } = string.Empty;

    /// <summary>
    /// 支付渠道，小写取值：wechat 微信支付、alipay 支付宝；创建订单时仅允许这两种渠道。
    /// </summary>
    [SugarColumn(ColumnName = "channel", Length = 32, IsNullable = false)]
    public string Channel { get; set; } = "wechat";

    /// <summary>
    /// 商品或订单标题，最长 200 字符，展示在支付页面并提交给支付渠道。
    /// </summary>
    [SugarColumn(ColumnName = "subject", Length = 200, IsNullable = false)]
    public string Subject { get; set; } = string.Empty;

    /// <summary>
    /// 订单金额，单位人民币元，DECIMAL(18,2) 精确到分；创建时按两位小数四舍五入且必须大于 0。
    /// </summary>
    [SugarColumn(ColumnName = "amount", ColumnDataType = "DECIMAL(18,2)", IsNullable = false)]
    public decimal Amount { get; set; }

    /// <summary>
    /// 订单状态：0 待支付、1 已支付（Mock 模拟入账或渠道回调入账）、2 已退款、3 已关闭；仅待支付可支付或关闭，仅已支付可退款。
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; }

    /// <summary>
    /// 支付渠道返回的第三方交易号；Mock 模拟支付时生成以 MOCK 开头的占位交易号；未支付时为 null。
    /// </summary>
    [SugarColumn(ColumnName = "transaction_id", Length = 128, IsNullable = true)]
    public string? TransactionId { get; set; }

    /// <summary>
    /// 下单后生成并返回前端的支付参数 JSON：Mock 模式包含 mockpay:// 协议链接；微信真实模式为 Native 下单参数（如 code_url）；支付宝真实模式为带 RSA2 签名的预下单参数，用于发起支付与排查问题。
    /// </summary>
    [SugarColumn(ColumnName = "pay_params", ColumnDataType = "TEXT", IsNullable = true)]
    public string? PayParams { get; set; }

    /// <summary>
    /// 支付成功（含 Mock 模拟支付入账）的时间；待支付或已关闭订单为 null。
    /// </summary>
    [SugarColumn(ColumnName = "paid_time", IsNullable = true)]
    public DateTime? PaidTime { get; set; }

    /// <summary>
    /// 退款成功并将本地订单置为已退款的时间；未退款时为 null。
    /// </summary>
    [SugarColumn(ColumnName = "refund_time", IsNullable = true)]
    public DateTime? RefundTime { get; set; }

    /// <summary>
    /// 订单备注或业务附加说明，最长 500 字符，可为空。
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 500, IsNullable = true)]
    public string? Remark { get; set; }

    /// <summary>
    /// 支付订单关联的上游业务对象类型（多态关联，例如 form_data），用于支付成功后关联查询原业务单据。
    /// </summary>
    [SugarColumn(ColumnName = "biz_type", Length = 64, IsNullable = true)]
    public string? BizType { get; set; }

    /// <summary>
    /// 支付订单关联的上游业务对象主键（与 BizType 共同定位业务记录），为空表示独立支付订单。
    /// </summary>
    [SugarColumn(ColumnName = "biz_id", IsNullable = true)]
    public long? BizId { get; set; }
}

/// <summary>
/// 打印模板（sys_print_template）。保存 HTML 打印模板及元数据，模板中可使用双花括号占位符（如 {{orderNo}}）；渲染时变量值经 HTML 编码后替换占位符，支持前端浏览器打印或另存为 PDF，模板编码在未删除记录中唯一。
/// </summary>
[SugarTable("sys_print_template")]
public class SysPrintTemplate : EntityBase
{
    /// <summary>
    /// 模板显示名称，用于管理端列表展示与渲染结果标题。
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 128, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 模板业务编码，在未删除记录中唯一，供调用方按编码识别模板。
    /// </summary>
    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// HTML 模板正文（TEXT 存储），可包含字母、数字、下划线、点和短横线组成的双花括号占位符；模板本身视为可信 HTML，变量值渲染时强制 HTML 转义，未提供的占位符保持原样。
    /// </summary>
    [SugarColumn(ColumnName = "content", ColumnDataType = "TEXT", IsNullable = false)]
    public string Content { get; set; } = string.Empty;

    /// <summary>
    /// 模板用途或适用单据说明，最长 500 字符，可为空。
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 500, IsNullable = true)]
    public string? Remark { get; set; }

    /// <summary>
    /// 模板启用状态：1 启用、0 停用，用于管理端筛选与启停控制。
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;

    /// <summary>
    /// 结构化打印模板绑定的菜单主键（SysMenu.Id），为空表示兼容旧版 HTML 模板；绑定菜单需配置数据源（表或视图）。
    /// </summary>
    [SugarColumn(ColumnName = "menu_id", IsNullable = true)]
    public long? MenuId { get; set; }

    /// <summary>
    /// 结构化打印模板布局配置 JSON（纸张、方向、页边距、标题、信息区字段、明细表格列、页脚与页码开关），为空表示兼容旧版 HTML 模板。
    /// </summary>
    [SugarColumn(ColumnName = "layout_config", ColumnDataType = "TEXT", IsNullable = true)]
    public string? LayoutConfig { get; set; }
}

/// <summary>
/// 业务打印记录（sys_print_record）。当打印模板渲染请求携带 biz_type/biz_id 业务关联时写入一条记录，
/// 保存模板主键与名称编码快照、业务关联、渲染格式（html/pdf）及操作人创建人快照；
/// 使业务单据详情页可通过通用关联接口按 biz_type + biz_id 查询其历史打印轨迹，不建立统一单据主表。
/// </summary>
[SugarTable("sys_print_record")]
public class SysPrintRecord : BusinessEntityBase
{
    /// <summary>渲染使用的打印模板主键（SysPrintTemplate.Id）。</summary>
    [SugarColumn(ColumnName = "template_id", IsNullable = false)]
    public long TemplateId { get; set; }

    /// <summary>打印模板业务编码快照，模板后续修改或删除不影响历史打印记录追溯。</summary>
    [SugarColumn(ColumnName = "template_code", Length = 64, IsNullable = false)]
    public string TemplateCode { get; set; } = string.Empty;

    /// <summary>打印模板名称快照，便于业务详情页直接展示打印所用模板。</summary>
    [SugarColumn(ColumnName = "template_name", Length = 128, IsNullable = false)]
    public string TemplateName { get; set; } = string.Empty;

    /// <summary>关联业务对象类型（多态关联，例如 form_data、pay_order、approval_instance、notice）。</summary>
    [SugarColumn(ColumnName = "biz_type", Length = 64, IsNullable = false)]
    public string BizType { get; set; } = string.Empty;

    /// <summary>关联业务对象主键（与 BizType 共同定位业务记录）。</summary>
    [SugarColumn(ColumnName = "biz_id", IsNullable = false)]
    public long BizId { get; set; }

    /// <summary>渲染输出格式：html 表示预览/浏览器打印，pdf 表示服务端导出 PDF。</summary>
    [SugarColumn(ColumnName = "format", Length = 16, IsNullable = false)]
    public string Format { get; set; } = "html";
}
