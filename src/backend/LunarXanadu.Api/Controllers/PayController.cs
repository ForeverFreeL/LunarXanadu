// ------------------------------------------------------------
// 支付管理控制器：提供支付渠道配置查询、支付订单分页与详情、下单、Mock 模拟支付、退款，以及微信/支付宝异步回调接口（路由 api/pay）。
// 订单状态由 PaymentService 维护：0 待支付、1 已支付、2 已退款；渠道支持 wechat 与 alipay，配置支持 Mock 与 Real 两种模式。
// 管理端接口需要登录并校验 pay:order:list 或 pay:order:manage 权限；异步回调接口匿名开放，由 PaymentService 按配置完成签名校验与订单推进。
// ------------------------------------------------------------
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

/// <summary>
/// 支付管理模块的 HTTP 入口，封装支付渠道配置查看、支付订单查询与全生命周期操作以及第三方支付回调接收。
/// 管理端支持查看微信/支付宝渠道启用状态与模式、分页和详情查询订单、创建订单、Mock 模式模拟支付与已支付订单退款；
/// 回调端接收微信支付 V3 加密通知与支付宝表单/查询参数通知，交由 PaymentService 完成验签、解密和幂等入账。
/// </summary>
[ApiController]
[Route("api/pay")]
[Authorize]
public class PayController : ControllerBase
{
    /// <summary>
    /// 支付应用服务：负责读取 PaymentSettings 生成渠道配置概览；查询与创建订单（Mock 生成模拟支付链接，
    /// Real 调用微信 V3 Native 下单或支付宝 precreate）；校验 Mock 模式并模拟支付；执行渠道退款或本地 Mock 退款；
    /// 以及校验微信/支付宝回调签名并推进订单支付状态。
    /// </summary>
    private readonly PaymentService _paymentService;

    /// <summary>
    /// 当前登录用户上下文：为创建订单写入创建人，为模拟支付和退款操作记录操作账号审计信息。
    /// </summary>
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 注入支付应用服务与当前登录用户上下文，供管理端支付接口委派渠道调用并记录操作人。
    /// </summary>
    /// <param name="paymentService">支付应用服务，承担渠道配置、下单、模拟支付、退款与回调处理。</param>
    /// <param name="currentUser">当前请求的登录用户信息，用于提取订单操作账号。</param>
    public PayController(PaymentService paymentService, ICurrentUser currentUser)
    {
        _paymentService = paymentService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 查询当前支付渠道配置概览，不返回任何密钥明文。
    /// 返回 wechat 与 alipay 两个渠道的 Channel、Enabled（是否启用）、Mode（Real 或 Mock）以及 Configured
    /// （微信要求 AppId 与 MchId 均非空，支付宝要求 AppId 与 PrivateKeyPem 均非空），供后台展示渠道可用状态。
    /// </summary>
    /// <returns>包含渠道状态列表的 PayConfigDto。</returns>
    [HttpGet("config")]
    [Permission(PermissionCodes.Payment.List)]
    public ApiResult<PayConfigDto> GetConfig() => ApiResult<PayConfigDto>.Ok(_paymentService.GetConfig());

    /// <summary>
    /// 分页查询未删除的支付订单列表。
    /// PayOrderQuery 支持 Channel 按支付渠道精确筛选（wechat 或 alipay，自动忽略大小写与首尾空格）、
    /// Status 按订单状态筛选（0 待支付、1 已支付、2 已退款）、Keyword 模糊匹配订单号 OutTradeNo、商品标题 Subject 或渠道交易号 TransactionId；
    /// 结果按订单编号倒序并附带规范化分页信息。
    /// </summary>
    /// <param name="query">订单筛选条件与分页参数。</param>
    /// <returns>支付订单 DTO 分页结果。</returns>
    [HttpGet("orders")]
    [Permission(PermissionCodes.Payment.List)]
    public async Task<ApiResult<PageResult<PayOrderDto>>> GetOrders([FromQuery] PayOrderQuery query)
        => ApiResult<PageResult<PayOrderDto>>.Ok(await _paymentService.GetOrdersAsync(query));

    /// <summary>
    /// 按主键查询单个未删除支付订单的完整详情，包括商户订单号、渠道、金额、状态、渠道交易号、
    /// 下单返回的支付参数 PayParams、支付/退款时间及备注信息；订单不存在时抛出 404 业务异常。
    /// </summary>
    /// <param name="id">支付订单主键编号。</param>
    /// <returns>支付订单详情 DTO。</returns>
    [HttpGet("orders/{id:long}")]
    [Permission(PermissionCodes.Payment.List)]
    public async Task<ApiResult<PayOrderDto>> GetOrder(long id)
        => ApiResult<PayOrderDto>.Ok(await _paymentService.GetOrderAsync(id));

    /// <summary>
    /// 创建支付订单并生成对应渠道的支付参数，订单初始状态为待支付（0）。
    /// 请求体指定渠道 Channel（仅 wechat 或 alipay）、商品标题 Subject、金额 Amount 与备注 Remark；
    /// 服务层将金额四舍五入到两位小数并校验大于 0，生成 LX 前缀的商户订单号：Mock 模式返回 mockpay:// 支付链接，
    /// Real 模式分别调用微信支付 V3 Native 下单获取 code_url，或构造支付宝 alipay.trade.precreate 签名链接。
    /// </summary>
    /// <param name="request">下单所需的渠道、商品标题、金额与备注。</param>
    /// <returns>新建订单 DTO（含 PayParams 支付参数），并附带“下单成功”提示信息。</returns>
    [HttpPost("orders")]
    [Permission(PermissionCodes.Payment.Manage)]
    [OperationLog("支付管理", "创建支付订单")]
    public async Task<ApiResult<PayOrderDto>> CreateOrder([FromBody] CreatePayOrderRequest request)
        => ApiResult<PayOrderDto>.Ok(await _paymentService.CreateOrderAsync(request, _currentUser.Account), "下单成功");

    /// <summary>
    /// 在 Mock 联调模式下将待支付订单模拟标记为已支付。
    /// 仅当订单所属渠道当前配置为 Mock 且订单状态为 0（待支付）时允许执行，
    /// 服务层会生成以 MOCK 开头的模拟交易号、写入支付时间并将状态更新为 1（已支付）；
    /// Real 模式下必须通过支付渠道回调完成入账，调用本接口会被业务规则拒绝。
    /// </summary>
    /// <param name="id">待模拟支付的订单主键编号。</param>
    /// <returns>更新后的订单 DTO，并附带“支付成功”提示信息。</returns>
    [HttpPost("orders/{id:long}/mock-pay")]
    [Permission(PermissionCodes.Payment.Manage)]
    [OperationLog("支付管理", "模拟支付")]
    public async Task<ApiResult<PayOrderDto>> MockPay(long id)
        => ApiResult<PayOrderDto>.Ok(await _paymentService.MockPayAsync(id, _currentUser.Account), "支付成功");

    /// <summary>
    /// 对已支付订单发起全额退款，仅状态为 1（已支付）的订单可退款。
    /// Real 模式下微信调用 V3 退款接口（/v3/refund/domestic/refunds），支付宝调用 alipay.trade.refund 并校验返回码 10000；
    /// Mock 模式跳过渠道调用直接完成本地状态流转；成功后状态置为 2（已退款）并记录退款时间与操作人。
    /// </summary>
    /// <param name="id">待退款订单的主键编号。</param>
    /// <returns>更新后的订单 DTO，并附带“退款成功”提示信息。</returns>
    [HttpPost("orders/{id:long}/refund")]
    [Permission(PermissionCodes.Payment.Manage)]
    [OperationLog("支付管理", "订单退款")]
    public async Task<ApiResult<PayOrderDto>> Refund(long id)
        => ApiResult<PayOrderDto>.Ok(await _paymentService.RefundAsync(id, _currentUser.Account), "退款成功");

    /// <summary>
    /// 接收微信支付异步回调通知（匿名接口，供微信支付服务器调用）。
    /// 读取原始请求体与全部请求头后交给 PaymentService：Mock 模式直接解析 JSON 中的商户订单号与交易号并标记支付成功；
    /// Real 模式校验 Wechatpay-Timestamp、Wechatpay-Nonce、Wechatpay-Signature 的 RSA 签名，并用 ApiV3Key 以 AES-256-GCM
    /// 解密 resource 密文，解析 out_trade_no 与 transaction_id 后幂等推进待支付订单为已支付。
    /// </summary>
    /// <returns>统一回调成功响应，供微信支付确认通知已接收。</returns>
    [HttpPost("notify/wechat")]
    [AllowAnonymous]
    public async Task<ApiResult<object?>> WechatNotify()
    {
        using var reader = new StreamReader(Request.Body);
        var body = await reader.ReadToEndAsync();
        var headers = Request.Headers.ToDictionary(x => x.Key, x => x.Value.ToString(), StringComparer.OrdinalIgnoreCase);
        await _paymentService.HandleWechatNotifyAsync(headers, body);
        return ApiResult.Ok(null, "回调处理成功");
    }

    /// <summary>
    /// 接收支付宝异步回调通知（匿名接口，供支付宝服务器调用）。
    /// 当请求为表单类型时先读取表单字段，再用 URL 查询参数覆盖同名键，统一交给 PaymentService 处理；
    /// Mock 模式直接按 out_trade_no 标记订单已支付；Real 模式校验 RSA2 签名并仅在 trade_status 为
    /// TRADE_SUCCESS 或 TRADE_FINISHED 时推进待支付订单为已支付，同时记录 trade_no 或生成占位交易号。
    /// </summary>
    /// <returns>统一回调成功响应，供支付宝确认通知已接收。</returns>
    [HttpPost("notify/alipay")]
    [AllowAnonymous]
    public async Task<ApiResult<object?>> AlipayNotify()
    {
        var form = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (Request.HasFormContentType)
        {
            var parsed = await Request.ReadFormAsync();
            foreach (var item in parsed) form[item.Key] = item.Value.ToString();
        }

        foreach (var item in Request.Query) form[item.Key] = item.Value.ToString();
        await _paymentService.HandleAlipayNotifyAsync(form);
        return ApiResult.Ok(null, "回调处理成功");
    }
}
