using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

[ApiController]
[Route("api/pay")]
[Authorize]
public class PayController : ControllerBase
{
    private readonly PaymentService _paymentService;
    private readonly ICurrentUser _currentUser;

    public PayController(PaymentService paymentService, ICurrentUser currentUser)
    {
        _paymentService = paymentService;
        _currentUser = currentUser;
    }

    [HttpGet("config")]
    [Permission(PermissionCodes.Payment.List)]
    public ApiResult<PayConfigDto> GetConfig() => ApiResult<PayConfigDto>.Ok(_paymentService.GetConfig());

    [HttpGet("orders")]
    [Permission(PermissionCodes.Payment.List)]
    public async Task<ApiResult<PageResult<PayOrderDto>>> GetOrders([FromQuery] PayOrderQuery query)
        => ApiResult<PageResult<PayOrderDto>>.Ok(await _paymentService.GetOrdersAsync(query));

    [HttpGet("orders/{id:long}")]
    [Permission(PermissionCodes.Payment.List)]
    public async Task<ApiResult<PayOrderDto>> GetOrder(long id)
        => ApiResult<PayOrderDto>.Ok(await _paymentService.GetOrderAsync(id));

    [HttpPost("orders")]
    [Permission(PermissionCodes.Payment.Manage)]
    [OperationLog("支付管理", "创建支付订单")]
    public async Task<ApiResult<PayOrderDto>> CreateOrder([FromBody] CreatePayOrderRequest request)
        => ApiResult<PayOrderDto>.Ok(await _paymentService.CreateOrderAsync(request, _currentUser.Account), "下单成功");

    [HttpPost("orders/{id:long}/mock-pay")]
    [Permission(PermissionCodes.Payment.Manage)]
    [OperationLog("支付管理", "模拟支付")]
    public async Task<ApiResult<PayOrderDto>> MockPay(long id)
        => ApiResult<PayOrderDto>.Ok(await _paymentService.MockPayAsync(id, _currentUser.Account), "支付成功");

    [HttpPost("orders/{id:long}/refund")]
    [Permission(PermissionCodes.Payment.Manage)]
    [OperationLog("支付管理", "订单退款")]
    public async Task<ApiResult<PayOrderDto>> Refund(long id)
        => ApiResult<PayOrderDto>.Ok(await _paymentService.RefundAsync(id, _currentUser.Account), "退款成功");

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
