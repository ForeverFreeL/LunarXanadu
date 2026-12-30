using SqlSugar;

namespace LunarXanadu.Core.Entities;

/// <summary>支付订单（微信支付 / 支付宝）。</summary>
[SugarTable("sys_pay_order")]
public class SysPayOrder : EntityBase
{
    [SugarColumn(ColumnName = "out_trade_no", Length = 64, IsNullable = false)]
    public string OutTradeNo { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "channel", Length = 32, IsNullable = false)]
    public string Channel { get; set; } = "wechat";

    [SugarColumn(ColumnName = "subject", Length = 200, IsNullable = false)]
    public string Subject { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "amount", ColumnDataType = "DECIMAL(18,2)", IsNullable = false)]
    public decimal Amount { get; set; }

    /// <summary>0 待支付，1 已支付，2 已退款，3 已关闭。</summary>
    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; }

    [SugarColumn(ColumnName = "transaction_id", Length = 128, IsNullable = true)]
    public string? TransactionId { get; set; }

    [SugarColumn(ColumnName = "pay_params", ColumnDataType = "TEXT", IsNullable = true)]
    public string? PayParams { get; set; }

    [SugarColumn(ColumnName = "paid_time", IsNullable = true)]
    public DateTime? PaidTime { get; set; }

    [SugarColumn(ColumnName = "refund_time", IsNullable = true)]
    public DateTime? RefundTime { get; set; }

    [SugarColumn(ColumnName = "remark", Length = 500, IsNullable = true)]
    public string? Remark { get; set; }
}

/// <summary>打印模板（HTML + {{变量}} 占位符，支持浏览器打印/另存为 PDF）。</summary>
[SugarTable("sys_print_template")]
public class SysPrintTemplate : EntityBase
{
    [SugarColumn(ColumnName = "name", Length = 128, IsNullable = false)]
    public string Name { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false)]
    public string Code { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "content", ColumnDataType = "TEXT", IsNullable = false)]
    public string Content { get; set; } = string.Empty;

    [SugarColumn(ColumnName = "remark", Length = 500, IsNullable = true)]
    public string? Remark { get; set; }

    [SugarColumn(ColumnName = "status", IsNullable = false)]
    public int Status { get; set; } = 1;
}
