// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/PayController.cs（Web API 控制器、中间件、过滤器与后台服务）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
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
/// PayController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/PayController.cs）
/// </summary>
[ApiController]
[Route("api/pay")]
[Authorize]
public class PayController : ControllerBase
{
    private readonly PaymentService _paymentService;
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：初始化 PayController 实例及其依赖
    /// </summary>
    public PayController(PaymentService paymentService, ICurrentUser currentUser)
    {
        _paymentService = paymentService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 获取配置（PayController.GetConfig）
    /// </summary>
    [HttpGet("config")]
    [Permission(PermissionCodes.Payment.List)]
    public ApiResult<PayConfigDto> GetConfig() => ApiResult<PayConfigDto>.Ok(_paymentService.GetConfig());

    /// <summary>
    /// 获取订单（PayController.GetOrders）
    /// </summary>
    [HttpGet("orders")]
    [Permission(PermissionCodes.Payment.List)]
    public async Task<ApiResult<PageResult<PayOrderDto>>> GetOrders([FromQuery] PayOrderQuery query)
        => ApiResult<PageResult<PayOrderDto>>.Ok(await _paymentService.GetOrdersAsync(query));

    /// <summary>
    /// 获取订单（PayController.GetOrder）
    /// </summary>
    [HttpGet("orders/{id:long}")]
    [Permission(PermissionCodes.Payment.List)]
    public async Task<ApiResult<PayOrderDto>> GetOrder(long id)
        => ApiResult<PayOrderDto>.Ok(await _paymentService.GetOrderAsync(id));

    /// <summary>
    /// 创建订单（PayController.CreateOrder）
    /// </summary>
    [HttpPost("orders")]
    [Permission(PermissionCodes.Payment.Manage)]
    [OperationLog("支付管理", "创建支付订单")]
    public async Task<ApiResult<PayOrderDto>> CreateOrder([FromBody] CreatePayOrderRequest request)
        => ApiResult<PayOrderDto>.Ok(await _paymentService.CreateOrderAsync(request, _currentUser.Account), "下单成功");

    /// <summary>
    /// 模拟支付（PayController.MockPay）
    /// </summary>
    [HttpPost("orders/{id:long}/mock-pay")]
    [Permission(PermissionCodes.Payment.Manage)]
    [OperationLog("支付管理", "模拟支付")]
    public async Task<ApiResult<PayOrderDto>> MockPay(long id)
        => ApiResult<PayOrderDto>.Ok(await _paymentService.MockPayAsync(id, _currentUser.Account), "支付成功");

    /// <summary>
    /// 退款（PayController.Refund）
    /// </summary>
    [HttpPost("orders/{id:long}/refund")]
    [Permission(PermissionCodes.Payment.Manage)]
    [OperationLog("支付管理", "订单退款")]
    public async Task<ApiResult<PayOrderDto>> Refund(long id)
        => ApiResult<PayOrderDto>.Ok(await _paymentService.RefundAsync(id, _currentUser.Account), "退款成功");

    /// <summary>
    /// 微信通知（PayController.WechatNotify）
    /// </summary>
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
    /// 支付宝通知（PayController.AlipayNotify）
    /// </summary>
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
