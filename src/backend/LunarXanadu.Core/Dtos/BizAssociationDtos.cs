// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Dtos/BizAssociationDtos.cs
// 主要职责：定义基于 biz_type + biz_id 多态关联的业务对象聚合查询响应模型，
//           将任意业务单据与其关联审批、附件、支付订单汇总返回，不引入集中式单据主表。
// ------------------------------------------------------------
namespace LunarXanadu.Core.Dtos;

/// <summary>
/// 业务对象关联聚合响应：描述指定业务对象的摘要信息以及通过 biz_type/biz_id 关联到的审批实例、附件和支付订单。
/// </summary>
public class BizAssociationDto
{
    /// <summary>业务对象类型标识，例如 form_data、pay_order、approval_instance、notice。</summary>
    public string BizType { get; set; } = string.Empty;
    /// <summary>业务对象主键。</summary>
    public long BizId { get; set; }
    /// <summary>业务对象展示标题。</summary>
    public string Title { get; set; } = string.Empty;
    /// <summary>业务对象当前状态文本（如审批中、已通过、已支付等）。</summary>
    public string StatusText { get; set; } = string.Empty;
    /// <summary>业务对象原始状态码（不同业务类型含义不同）。</summary>
    public int Status { get; set; }
    /// <summary>业务对象创建人账号。</summary>
    public string CreateBy { get; set; } = string.Empty;
    /// <summary>业务对象创建人用户 ID 快照。</summary>
    public long CreatorId { get; set; }
    /// <summary>业务对象创建人机构 ID 快照。</summary>
    public long CreatorOrgId { get; set; }
    /// <summary>业务对象创建时间。</summary>
    public DateTime CreateTime { get; set; }
    /// <summary>业务对象原始数据 JSON（仅表单数据等支持的业务类型有值）。</summary>
    public string? DataJson { get; set; }
    /// <summary>通过 biz_type + biz_id 关联的审批实例列表。</summary>
    public List<BizApprovalRefDto> Approvals { get; set; } = [];
    /// <summary>通过 biz_type + biz_id 关联的附件列表。</summary>
    public List<FileDto> Files { get; set; } = [];
    /// <summary>通过 biz_type + biz_id 关联的支付订单列表。</summary>
    public List<BizPayOrderRefDto> PayOrders { get; set; } = [];
    /// <summary>通过 biz_type + biz_id 关联的站内消息列表（非超级管理员仅返回其接收或发送的消息）。</summary>
    public List<BizMessageRefDto> Messages { get; set; } = [];
    /// <summary>通过 biz_type + biz_id 关联的打印记录列表（按记录主键倒序，最多返回最近 100 条）。</summary>
    public List<BizPrintRefDto> Prints { get; set; } = [];
}

/// <summary>业务对象关联的审批实例摘要，用于在任意业务详情页展示审批进度。</summary>
public class BizApprovalRefDto
{
    /// <summary>审批实例主键。</summary>
    public long Id { get; set; }
    /// <summary>流程名称快照。</summary>
    public string FlowName { get; set; } = string.Empty;
    /// <summary>审批标题。</summary>
    public string Title { get; set; } = string.Empty;
    /// <summary>审批实例状态：0 进行中、1 已通过、2 已驳回、3 已撤回。</summary>
    public int Status { get; set; }
    /// <summary>申请人显示名称。</summary>
    public string ApplicantName { get; set; } = string.Empty;
    /// <summary>审批实例创建时间。</summary>
    public DateTime CreateTime { get; set; }
}

/// <summary>业务对象关联的支付订单摘要，用于在业务详情页展示收款/退款状态。</summary>
public class BizPayOrderRefDto
{
    /// <summary>支付订单主键。</summary>
    public long Id { get; set; }
    /// <summary>商户订单号。</summary>
    public string OutTradeNo { get; set; } = string.Empty;
    /// <summary>商品标题或业务摘要。</summary>
    public string Subject { get; set; } = string.Empty;
    /// <summary>支付金额（元）。</summary>
    public decimal Amount { get; set; }
    /// <summary>订单状态：0 待支付、1 已支付、2 已退款、3 已关闭。</summary>
    public int Status { get; set; }
    /// <summary>支付渠道：wechat 或 alipay。</summary>
    public string Channel { get; set; } = string.Empty;
    /// <summary>订单创建时间。</summary>
    public DateTime CreateTime { get; set; }
}

/// <summary>业务对象关联的站内消息摘要，用于在业务详情页展示与该业务对象相关的通知消息。</summary>
public class BizMessageRefDto
{
    /// <summary>站内消息主键。</summary>
    public long Id { get; set; }
    /// <summary>消息标题。</summary>
    public string Title { get; set; } = string.Empty;
    /// <summary>消息正文。</summary>
    public string Content { get; set; } = string.Empty;
    /// <summary>消息类型：1 系统通知、2 公告通知。</summary>
    public int Type { get; set; }
    /// <summary>接收人用户主键。</summary>
    public long ReceiverId { get; set; }
    /// <summary>接收人显示名称（优先姓名，缺失时回退账号）。</summary>
    public string ReceiverName { get; set; } = string.Empty;
    /// <summary>接收人是否已读。</summary>
    public bool IsRead { get; set; }
    /// <summary>消息来源类型（direct、notice、resend、approval 等）。</summary>
    public string? SourceType { get; set; }
    /// <summary>消息创建时间。</summary>
    public DateTime CreateTime { get; set; }
}

/// <summary>业务对象关联的打印记录摘要，用于在业务详情页展示历史打印所用模板、格式、操作人与时间。</summary>
public class BizPrintRefDto
{
    /// <summary>打印记录主键。</summary>
    public long Id { get; set; }
    /// <summary>渲染使用的打印模板主键。</summary>
    public long TemplateId { get; set; }
    /// <summary>打印模板业务编码快照。</summary>
    public string TemplateCode { get; set; } = string.Empty;
    /// <summary>打印模板名称快照。</summary>
    public string TemplateName { get; set; } = string.Empty;
    /// <summary>渲染输出格式：html 或 pdf。</summary>
    public string Format { get; set; } = string.Empty;
    /// <summary>执行打印操作的用户账号（CreateBy 审计字段）。</summary>
    public string CreateBy { get; set; } = string.Empty;
    /// <summary>执行打印操作的用户主键快照。</summary>
    public long CreatorId { get; set; }
    /// <summary>执行打印操作时用户所属机构主键快照。</summary>
    public long CreatorOrgId { get; set; }
    /// <summary>打印时间。</summary>
    public DateTime CreateTime { get; set; }
}
