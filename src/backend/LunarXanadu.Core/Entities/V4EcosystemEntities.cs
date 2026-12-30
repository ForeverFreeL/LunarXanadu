// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Entities/V4EcosystemEntities.cs（核心领域模型、DTO、通用配置与抽象接口）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using SqlSugar;

namespace LunarXanadu.Core.Entities;

/// <summary>支付订单（微信支付 / 支付宝）。</summary>
[SugarTable("sys_pay_order")]
public class SysPayOrder : EntityBase
{
    /// <summary>
    /// OutTradeNo 属性：输出交易 No
    /// </summary>
    [SugarColumn(ColumnName = "out_trade_no", Length = 64, IsNullable = false)]
    public string OutTradeNo { get; set; } = string.Empty;

    /// <summary>
    /// Channel 属性：渠道
    /// </summary>
    [SugarColumn(ColumnName = "channel", Length = 32, IsNullable = false)]
    public string Channel { get; set; } = "wechat";

    /// <summary>
    /// Subject 属性：标题
    /// </summary>
    [SugarColumn(ColumnName = "subject", Length = 200, IsNullable = false)]
    public string Subject { get; set; } = string.Empty;

    /// <summary>
    /// Amount 属性：金额
    /// </summary>
    [SugarColumn(ColumnName = "amount", ColumnDataType = "DECIMAL(18,2)", IsNullable = false)]
    public decimal Amount { get; set; }

    /// <summary>0 待支付，1 已支付，2 已退款，3 已关闭。</summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; }

    /// <summary>
    /// TransactionId 属性：Transaction 编号
    /// </summary>
    [SugarColumn(ColumnName = "transaction_id", Length = 128, IsNullable = true)]
    public string? TransactionId { get; set; }

    /// <summary>
    /// PayParams 属性：支付参数
    /// </summary>
    [SugarColumn(ColumnName = "pay_params", ColumnDataType = "TEXT", IsNullable = true)]
    public string? PayParams { get; set; }

    /// <summary>
    /// PaidTime 属性：Paid 时间
    /// </summary>
    [SugarColumn(ColumnName = "paid_time", IsNullable = true)]
    public DateTime? PaidTime { get; set; }

    /// <summary>
    /// RefundTime 属性：退款时间
    /// </summary>
    [SugarColumn(ColumnName = "refund_time", IsNullable = true)]
    public DateTime? RefundTime { get; set; }

    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 500, IsNullable = true)]
    public string? Remark { get; set; }
}

/// <summary>打印模板（HTML + {{变量}} 占位符，支持浏览器打印/另存为 PDF）。</summary>
[SugarTable("sys_print_template")]
public class SysPrintTemplate : EntityBase
{
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 128, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Code 属性：编码
    /// </summary>
    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// Content 属性：内容
    /// </summary>
    [SugarColumn(ColumnName = "content", ColumnDataType = "TEXT", IsNullable = false)]
    public string Content { get; set; } = string.Empty;

    /// <summary>
    /// Remark 属性：备注
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 500, IsNullable = true)]
    public string? Remark { get; set; }

    /// <summary>
    /// Status 属性：状态
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;
}
