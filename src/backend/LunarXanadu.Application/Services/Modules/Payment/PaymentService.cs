// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Modules/Payment/PaymentService.cs
// 主要职责：支付中心应用服务。负责微信支付与支付宝渠道的配置摘要、支付订单分页/详情查询与持久化、
//           统一下单（Mock 模拟参数或 Real 渠道下单参数生成）、Mock 模式模拟支付、订单退款，
//           以及微信支付 V3 回调验签解密、支付宝回调验签和幂等入账处理。
// ------------------------------------------------------------
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SqlSugar;
using LunarXanadu.Application.Services.Framework.Auth;
using LunarXanadu.Application.Services.Framework.SystemManagement;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Modules.Payment;

/// <summary>
/// 支付中心业务服务：面向后台管理端和支付渠道回调提供完整支付生命周期支持。
/// 包含微信支付（Native 下单、V3 签名请求、回调验签与 AES-GCM 资源解密）和支付宝
/// （RSA2 预下单参数拼装、同步验签、回调验签）两条通道；支持 <c>Mock</c> 与 <c>Real</c> 两种模式：
/// Mock 模式生成模拟支付链接并允许后台模拟入账，Real 模式通过渠道接口下单并依据签名回调推进订单状态。
/// 所有订单状态持久化在 <c>SysPayOrder</c>，状态流转为 0 待支付、1 已支付、2 已退款。
/// </summary>
public class PaymentService
{
    /// <summary>JSON 序列化选项：采用 Web 默认命名策略（属性名小驼峰），用于生成支付参数和渠道请求体。</summary>
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    /// <summary>SqlSugar 数据库客户端：读写支付订单表并执行软删除过滤、分页和状态更新。</summary>
    private readonly ISqlSugarClient _db;
    /// <summary>支付配置：包含微信支付与支付宝的启用开关、Mock/Real 模式、商户凭据、密钥、回调地址和网关。</summary>
    private readonly PaymentSettings _settings;
    /// <summary>日志记录器：在真实渠道请求返回非成功状态码时输出告警，便于排查支付通道故障。</summary>
    private readonly ILogger<PaymentService> _logger;
    /// <summary>数据权限服务：支付订单继承业务单据基类，按当前用户角色数据范围过滤列表并校验单条访问。</summary>
    private readonly DataScopeService _dataScopeService;
    /// <summary>当前登录用户上下文：提供用户主键用于数据权限判断，回调等匿名场景无登录身份。</summary>
    private readonly ICurrentUser _currentUser;
    /// <summary>业务对象关联服务：校验支付订单可选关联的上游业务单据（biz_type + biz_id）访问权限。</summary>
    private readonly BizAssociationService _bizAssociationService;

    /// <summary>
    /// 注入支付数据库客户端、支付通道配置、日志记录器、数据权限服务、当前用户上下文与业务关联服务，
    /// 供订单查询、渠道下单、回调验签、状态流转及行级数据权限过滤使用。
    /// </summary>
    public PaymentService(
        ISqlSugarClient db,
        PaymentSettings settings,
        ILogger<PaymentService> logger,
        DataScopeService dataScopeService,
        ICurrentUser currentUser,
        BizAssociationService bizAssociationService)
    {
        _db = db;
        _settings = settings;
        _logger = logger;
        _dataScopeService = dataScopeService;
        _currentUser = currentUser;
        _bizAssociationService = bizAssociationService;
    }

    /// <summary>
    /// 读取当前支付通道配置摘要，不访问数据库也不返回任何商户密钥。
    /// 返回微信支付与支付宝两个渠道各自的启用状态、归一化后的运行模式（仅 Real 或 Mock），
    /// 以及是否配置了必填凭据：微信要求 AppId 与 MchId 非空，支付宝要求 AppId 与 PrivateKeyPem 非空。
    /// </summary>
    public PayConfigDto GetConfig() => new()
    {
        Channels =
        [
            new PayChannelDto
            {
                Channel = "wechat",
                Enabled = _settings.Wechat.Enabled,
                Mode = NormalizeMode(_settings.Wechat.Mode),
                // 仅当真实下单所需的 AppId 与商户号 MchId 都非空时视为配置完整，供后台展示配置健康度。
                Configured = !string.IsNullOrWhiteSpace(_settings.Wechat.AppId) && !string.IsNullOrWhiteSpace(_settings.Wechat.MchId)
            },
            new PayChannelDto
            {
                Channel = "alipay",
                Enabled = _settings.Alipay.Enabled,
                Mode = NormalizeMode(_settings.Alipay.Mode),
                // 支付宝以 AppId 与应用私钥是否齐备作为已配置判断，公钥仅真实回调验签时才会强制校验。
                Configured = !string.IsNullOrWhiteSpace(_settings.Alipay.AppId) && !string.IsNullOrWhiteSpace(_settings.Alipay.PrivateKeyPem)
            }
        ]
    };

    /// <summary>
    /// 分页查询未删除的支付订单，按主键倒序返回并转换为 DTO。
    /// 支持按渠道（大小写不敏感的 wechat/alipay）、订单状态（0 待支付、1 已支付、2 已退款、3 已关闭）筛选，
    /// 关键字会模糊匹配商户订单号、商品标题或渠道交易号；并按当前用户角色数据范围过滤创建人/创建机构快照，
    /// 分页参数使用查询对象中的归一化页码和页大小。
    /// </summary>
    public async Task<PageResult<PayOrderDto>> GetOrdersAsync(PayOrderQuery query)
    {
        // 关键字去除首尾空白，渠道统一转小写以匹配数据库中小写存储的 wechat/alipay。
        var keyword = query.Keyword?.Trim();
        var channel = query.Channel?.Trim().ToLowerInvariant();
        var userId = _currentUser.RequireUserId();
        // 读取当前角色在支付订单接口上的生效数据范围（支持角色级接口覆盖，未覆盖时沿用基础范围）。
        var scope = await _dataScopeService.GetUserScopeAsync(userId, DataScopeApiCatalog.PayOrderList);
        RefAsync<int> total = 0;
        var list = await _db.Queryable<SysPayOrder>()
            // 软删除过滤：已删除订单不参与分页和总数统计。
            .Where(x => !x.IsDeleted)
            .WhereIF(!string.IsNullOrWhiteSpace(channel), x => x.Channel == channel)
            .WhereIF(query.Status.HasValue, x => x.Status == query.Status!.Value)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x =>
                x.OutTradeNo.Contains(keyword!) || x.Subject.Contains(keyword!) ||
                (x.TransactionId != null && x.TransactionId.Contains(keyword!)))
            // 通用行级数据权限：超管全部可见，普通角色按机构快照集合与仅本人范围过滤。
            .ApplyDataScope(scope, userId)
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);
        return new PageResult<PayOrderDto>
        {
            Items = list.Select(ToDto).ToList(),
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

    /// <summary>
    /// 按主键查询单笔未删除支付订单并返回 DTO；订单不存在或已软删除时抛出 404 业务异常，
    /// 当前用户角色数据范围不包含该订单创建人/创建机构时抛出 403 业务异常。
    /// </summary>
    public async Task<PayOrderDto> GetOrderAsync(long id)
    {
        var entity = await FindAsync(id);
        await EnsureOrderAccessAsync(entity);
        return ToDto(entity);
    }

    /// <summary>
    /// 创建一笔待支付订单：校验金额精度与渠道后，根据渠道模式生成模拟支付参数或调用真实渠道下单参数，
    /// 生成以 LX 开头、带时间戳和随机数的商户订单号，落库为状态 0（待支付）并返回订单 DTO。
    /// 微信真实模式会请求微信 Native 下单接口获取 code_url；支付宝真实模式生成带 RSA2 签名的预下单跳转链接；
    /// 渠道未启用、凭据缺失或渠道非 wechat/alipay 时抛出业务异常。
    /// </summary>
    public async Task<PayOrderDto> CreateOrderAsync(CreatePayOrderRequest request, string account)
    {
        var channel = request.Channel.Trim().ToLowerInvariant();
        // 金额按人民币分位四舍五入到两位小数，避免后续按分换算时出现精度偏差。
        var amount = Math.Round(request.Amount, 2, MidpointRounding.AwayFromZero);
        if (amount <= 0) throw new BusinessException("支付金额必须大于 0");
        var subject = request.Subject.Trim();
        // 先规范化并校验可选的上游业务关联（biz_type + biz_id），必须在调用真实支付渠道下单前完成，
        // 避免业务关联非法时已在渠道侧产生订单却无法落库。
        var (bizType, bizId) = _bizAssociationService.NormalizeOptionalLink(request.BizType, request.BizId);
        if (bizType is not null && bizId.HasValue)
        {
            await _bizAssociationService.EnsureAccessAsync(bizType, bizId);
        }

        // 商户订单号由 LX 前缀、秒级时间和 6 位加密随机数组成，降低并发下单时的碰撞概率。
        var outTradeNo = $"LX{DateTime.Now:yyyyMMddHHmmss}{RandomNumberGenerator.GetInt32(100000, 999999)}";
        string payParams;
        if (channel == "wechat")
        {
            var cfg = _settings.Wechat;
            if (!cfg.Enabled) throw new BusinessException("微信支付未启用");
            // 微信 Mock 模式不访问渠道，直接生成 mockpay:// 协议占位支付参数，后续通过模拟支付接口推进订单。
            payParams = NormalizeMode(cfg.Mode) == "Mock"
                ? JsonSerializer.Serialize(new { mode = "Mock", channel, outTradeNo, payUrl = $"mockpay://wechat/{outTradeNo}" }, JsonOptions)
                : await CreateWechatNativeOrderAsync(cfg, outTradeNo, subject, amount, account);
        }
        else if (channel == "alipay")
        {
            var cfg = _settings.Alipay;
            if (!cfg.Enabled) throw new BusinessException("支付宝未启用");
            // 支付宝 Mock 模式同样生成本地模拟链接；真实模式仅拼装预下单参数，不在此处发起网络请求。
            payParams = NormalizeMode(cfg.Mode) == "Mock"
                ? JsonSerializer.Serialize(new { mode = "Mock", channel, outTradeNo, payUrl = $"mockpay://alipay/{outTradeNo}" }, JsonOptions)
                : CreateAlipayPrecreateParams(cfg, outTradeNo, subject, amount, account);
        }
        else
        {
            throw new BusinessException("支付渠道仅支持 wechat 或 alipay");
        }

        // 真实渠道下单成功或模拟参数生成成功后才写入订单，初始状态 0 表示待支付。
        var entity = new SysPayOrder
        {
            OutTradeNo = outTradeNo,
            Channel = channel,
            Subject = subject,
            Amount = amount,
            Status = 0,
            PayParams = payParams,
            Remark = request.Remark?.Trim(),
            BizType = bizType,
            BizId = bizId,
            CreateBy = account,
            CreateTime = DateTime.Now
        };
        entity.Id = await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
        return ToDto(entity);
    }

    /// <summary>
    /// 在 Mock 模式下模拟支付成功：仅当订单所属渠道当前配置为 Mock 且订单状态为 0（待支付）时，
    /// 将订单更新为状态 1（已支付），生成以 MOCK 开头的渠道交易号和支付时间，并记录操作人审计信息。
    /// 真实模式订单、已支付/已退款/已关闭订单都会被业务异常拒绝。
    /// </summary>
    public async Task<PayOrderDto> MockPayAsync(long id, string account)
    {
        var entity = await FindAsync(id);
        await EnsureOrderAccessAsync(entity);
        // 根据订单渠道读取对应配置的归一化模式：只有 Mock 模式允许后台人工模拟入账，防止真实订单被绕过渠道标记已支付。
        var mode = entity.Channel == "wechat" ? NormalizeMode(_settings.Wechat.Mode) : NormalizeMode(_settings.Alipay.Mode);
        if (mode != "Mock") throw new BusinessException("仅 Mock 模式支持模拟支付，真实模式请通过支付渠道回调完成支付");
        if (entity.Status != 0) throw new BusinessException("当前订单状态不可支付");
        var now = DateTime.Now;
        entity.Status = 1;
        // 模拟交易号带渠道和时间戳，便于在订单列表中区分模拟入账与真实渠道交易。
        entity.TransactionId = $"MOCK{entity.Channel.ToUpperInvariant()}{now:yyyyMMddHHmmss}{entity.Id}";
        entity.PaidTime = now;
        entity.UpdateBy = account;
        entity.UpdateTime = now;
        await _db.Updateable(entity).ExecuteCommandAsync();
        return ToDto(entity);
    }

    /// <summary>
    /// 对已支付订单发起全额退款并将本地订单置为状态 2（已退款）：
    /// 微信真实模式调用 V3 退款接口，支付宝真实模式调用 alipay.trade.refund 并解析响应码 10000；
    /// Mock 模式仅做本地状态流转。仅状态为 1 的订单允许退款，渠道配置不完整、远端失败或响应异常时抛出业务异常且不修改本地状态。
    /// </summary>
    public async Task<PayOrderDto> RefundAsync(long id, string account)
    {
        var entity = await FindAsync(id);
        await EnsureOrderAccessAsync(entity);
        if (entity.Status != 1) throw new BusinessException("仅已支付订单支持退款");
        var now = DateTime.Now;
        if (entity.Channel == "wechat")
        {
            var cfg = _settings.Wechat;
            // 微信只有 Real 模式才真正请求退款接口；Mock 模式跳过外部调用直接完成本地退款状态更新。
            if (NormalizeMode(cfg.Mode) == "Real")
            {
                if (string.IsNullOrWhiteSpace(cfg.MchId) || string.IsNullOrWhiteSpace(cfg.PrivateKeyPem))
                    throw new BusinessException("微信支付配置不完整");
                // 微信 V3 金额单位为分，退款单号通过在原商户订单号前加 RF 前缀保证同一订单幂等。
                var cents = (int)Math.Round(entity.Amount * 100, MidpointRounding.AwayFromZero);
                var body = JsonSerializer.Serialize(new
                {
                    out_trade_no = entity.OutTradeNo,
                    out_refund_no = $"RF{entity.OutTradeNo}",
                    amount = new { refund = cents, total = cents, currency = "CNY" }
                }, JsonOptions);
                await WechatV3RequestAsync(cfg, "POST", "/v3/refund/domestic/refunds", body);
            }
        }
        else
        {
            var cfg = _settings.Alipay;
            if (NormalizeMode(cfg.Mode) == "Real")
            {
                if (string.IsNullOrWhiteSpace(cfg.AppId) || string.IsNullOrWhiteSpace(cfg.PrivateKeyPem))
                    throw new BusinessException("支付宝配置不完整");
                var biz = new Dictionary<string, object?>
                {
                    ["out_trade_no"] = entity.OutTradeNo,
                    ["refund_amount"] = entity.Amount.ToString("0.00", CultureInfo.InvariantCulture),
                    ["out_request_no"] = $"RF{entity.OutTradeNo}"
                };
                // 退款使用与下单相同的 RSA2 公共参数签名流程，biz_content 中携带原订单号、退款金额和退款请求号。
                var query = BuildAlipayQuery(cfg, "alipay.trade.refund", biz);
                using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
                using var response = await client.PostAsync(cfg.Gateway, new StringContent(query, Encoding.UTF8, "application/x-www-form-urlencoded"));
                var text = await response.Content.ReadAsStringAsync();
                if (!response.IsSuccessStatusCode) throw new BusinessException($"支付宝退款失败：HTTP {(int)response.StatusCode}");
                using var doc = JsonDocument.Parse(text);
                // 支付宝网关以 alipay_trade_refund_response.code == "10000" 表示业务成功，其余均视为失败并阻止本地状态变更。
                var node = FindJsonProperty(doc.RootElement, "alipay_trade_refund_response");
                var code = node is null ? null : GetJsonString(node.Value, "code");
                if (code != "10000") throw new BusinessException($"支付宝退款失败：{text}");
            }
        }

        // 只有渠道退款成功（或 Mock 跳过）后才写入退款状态和退款时间，避免远端失败但本地已退款的账实不一致。
        entity.Status = 2;
        entity.RefundTime = now;
        entity.UpdateBy = account;
        entity.UpdateTime = now;
        await _db.Updateable(entity).ExecuteCommandAsync();
        return ToDto(entity);
    }

    /// <summary>
    /// 处理微信支付结果回调：Mock 模式直接把回调 JSON 中订单号对应的待支付订单标记为已支付；
    /// Real 模式先校验微信支付平台签名头部（Wechatpay-Timestamp、Nonce、Signature 与原始报文体），
    /// 再使用 32 字节 ApiV3Key 对 resource 中的 AES-256-GCM 密文（ciphertext、nonce、associated_data）解密，
    /// 最后解析明文调用幂等入账。签名缺失/验签失败、密文无效或订单不存在均抛出业务异常。
    /// </summary>
    public async Task<bool> HandleWechatNotifyAsync(IReadOnlyDictionary<string, string> headers, string body)
    {
        var cfg = _settings.Wechat;
        // Mock 模式面向联调：跳过支付平台签名与 AES-GCM 解密，直接信任回调 JSON 来模拟支付成功通知。
        if (NormalizeMode(cfg.Mode) == "Mock")
        {
            await MarkPaidFromJson(body, "transactionId", "transaction_id");
            return true;
        }

        if (string.IsNullOrWhiteSpace(cfg.ApiV3Key) || string.IsNullOrWhiteSpace(cfg.PlatformPublicKeyPem))
            throw new BusinessException("微信支付真实回调需要配置 ApiV3Key 与 PlatformPublicKeyPem");
        headers.TryGetValue("Wechatpay-Timestamp", out var timestamp);
        headers.TryGetValue("Wechatpay-Nonce", out var nonce);
        headers.TryGetValue("Wechatpay-Signature", out var signature);
        if (string.IsNullOrWhiteSpace(timestamp) || string.IsNullOrWhiteSpace(nonce) || string.IsNullOrWhiteSpace(signature))
            throw new BusinessException("微信支付回调签名头缺失");
        // 微信 V3 验签串固定为“时间戳\n随机串\n原始请求体\n”，使用平台公钥按 RSA-SHA256/PKCS1 验证签名。
        var verifyText = $"{timestamp}\n{nonce}\n{body}\n";
        if (!RsaVerify(verifyText, signature, cfg.PlatformPublicKeyPem))
            throw new BusinessException("微信支付回调验签失败");

        using var doc = JsonDocument.Parse(body);
        var resource = FindJsonProperty(doc.RootElement, "resource") ?? throw new BusinessException("微信支付回调缺少 resource");
        var ciphertext = GetJsonString(resource, "ciphertext") ?? string.Empty;
        var resourceNonce = GetJsonString(resource, "nonce") ?? string.Empty;
        var aad = GetJsonString(resource, "associated_data") ?? string.Empty;
        var keyBytes = Encoding.UTF8.GetBytes(cfg.ApiV3Key);
        // 微信 V3 resource 使用 AES-256-GCM，APIv3 密钥必须恰好 32 字节；密文末尾 16 字节为 GCM 认证标签。
        if (keyBytes.Length != 32) throw new BusinessException("微信支付 ApiV3Key 必须为 32 字节");
        var cipher = Convert.FromBase64String(ciphertext);
        if (cipher.Length < 16) throw new BusinessException("微信支付回调密文无效");
        var plain = new byte[cipher.Length - 16];
        var tag = cipher[^16..];
        try
        {
            using var aes = new AesGcm(keyBytes, 16);
            aes.Decrypt(Encoding.UTF8.GetBytes(resourceNonce), cipher[..^16], tag, plain, Encoding.UTF8.GetBytes(aad));
        }
        catch (CryptographicException)
        {
            // 认证标签不匹配或密文被篡改时统一转换为业务异常，避免把底层密码学异常细节暴露给回调方。
            throw new BusinessException("微信支付回调解密失败");
        }

        // 解密后的明文为支付结果 JSON，兼容 transaction_id 与 transactionId 两种字段命名。
        await MarkPaidFromJson(Encoding.UTF8.GetString(plain), "transaction_id", "transactionId");
        return true;
    }

    /// <summary>
    /// 处理支付宝异步通知：从表单/查询参数读取商户订单号（兼容 out_trade_no 与 outTradeNo 两种键名）。
    /// Real 模式强制校验 AlipayPublicKeyPem 与 sign，按除 sign/sign_type 外非空参数按键名 Ordinal 排序拼接验签，
    /// 且仅 TRADE_SUCCESS、TRADE_FINISHED 两种交易状态继续处理，其余状态返回 false 表示忽略通知；
    /// Mock 模式跳过验签。订单存在且仍为待支付（0）时更新为已支付（1），重复通知保持幂等并返回 true。
    /// </summary>
    public async Task<bool> HandleAlipayNotifyAsync(IReadOnlyDictionary<string, string> form)
    {
        var cfg = _settings.Alipay;
        // 同时兼容支付宝标准字段 out_trade_no 与部分 Mock/联调来源使用的驼峰名 outTradeNo。
        var outTradeNo = form.TryGetValue("out_trade_no", out var no) ? no : form.TryGetValue("outTradeNo", out var no2) ? no2 : string.Empty;
        if (string.IsNullOrWhiteSpace(outTradeNo)) throw new BusinessException("回调缺少 out_trade_no");
        if (NormalizeMode(cfg.Mode) == "Real")
        {
            if (string.IsNullOrWhiteSpace(cfg.AlipayPublicKeyPem)) throw new BusinessException("支付宝真实回调需要配置 AlipayPublicKeyPem");
            if (!form.TryGetValue("sign", out var sign) || string.IsNullOrWhiteSpace(sign)) throw new BusinessException("支付宝回调缺少签名");
            // 支付宝验签原文：排除 sign 与 sign_type，过滤空值，按参数名 ASCII/Ordinal 升序后以 key=value 用 & 拼接。
            var content = string.Join("&", form.Where(kv => kv.Key != "sign" && kv.Key != "sign_type" && !string.IsNullOrEmpty(kv.Value))
                .OrderBy(kv => kv.Key, StringComparer.Ordinal)
                .Select(kv => $"{kv.Key}={kv.Value}"));
            if (!RsaVerify(content, sign, cfg.AlipayPublicKeyPem)) throw new BusinessException("支付宝回调验签失败");
            var tradeStatus = form.TryGetValue("trade_status", out var status) ? status : string.Empty;
            // 仅交易成功/交易完成视为支付成功；等待付款、交易关闭等状态返回 false 交给回调方确认但不改订单。
            if (tradeStatus is not ("TRADE_SUCCESS" or "TRADE_FINISHED")) return false;
        }

        var order = await _db.Queryable<SysPayOrder>().Where(x => x.OutTradeNo == outTradeNo && !x.IsDeleted).FirstAsync()
            ?? throw new BusinessException("订单不存在", 404);
        // 幂等保护：仅待支付订单可流转到已支付，支付宝重复投递通知时不会覆盖已支付或已退款订单的交易号和时间。
        if (order.Status == 0)
        {
            var now = DateTime.Now;
            order.Status = 1;
            order.TransactionId = form.TryGetValue("trade_no", out var tradeNo) ? tradeNo : $"ALIPAY{now:yyyyMMddHHmmss}{order.Id}";
            order.PaidTime = now;
            order.UpdateBy = "alipay-notify";
            order.UpdateTime = now;
            await _db.Updateable(order).ExecuteCommandAsync();
        }

        return true;
    }

    /// <summary>
    /// 校验一组支付宝参数中的 RSA2 签名：未配置支付宝公钥、缺少 sign 或验签异常时返回 false，
    /// 正常情况下使用与回调相同的去 sign/sign_type、过滤空值、按键名 Ordinal 排序的规则拼接原文并返回验证结果。
    /// 该方法供需要自行判断签名的调用方使用，不抛出验证失败异常。
    /// </summary>
    public bool VerifyAlipaySignature(IDictionary<string, string> parameters)
    {
        var cfg = _settings.Alipay;
        if (string.IsNullOrWhiteSpace(cfg.AlipayPublicKeyPem)) return false;
        if (!parameters.TryGetValue("sign", out var sign) || string.IsNullOrWhiteSpace(sign)) return false;
        var content = string.Join("&", parameters.Where(kv => kv.Key != "sign" && kv.Key != "sign_type" && !string.IsNullOrEmpty(kv.Value))
            .OrderBy(kv => kv.Key, StringComparer.Ordinal)
            .Select(kv => $"{kv.Key}={kv.Value}"));
        try
        {
            return RsaVerify(content, sign, cfg.AlipayPublicKeyPem);
        }
        catch (Exception)
        {
            // 对外提供布尔判定语义：配置缺失、格式错误等异常统一视为验签不通过，避免调用方因解析异常中断流程。
            return false;
        }
    }

    /// <summary>
    /// 调用微信支付 V3 Native 下单接口生成扫码支付参数：校验 AppId、MchId、证书序列号和商户私钥均存在，
    /// 以分为单位提交金额与商品信息，向 /v3/pay/transactions/native 发起带商户签名的请求，
    /// 提取返回的 code_url 并封装为包含 Real 模式、渠道、商户订单号和支付链接的 JSON 字符串。
    /// </summary>
    private async Task<string> CreateWechatNativeOrderAsync(WechatPaySettings cfg, string outTradeNo, string subject, decimal amount, string account)
    {
        if (string.IsNullOrWhiteSpace(cfg.AppId) || string.IsNullOrWhiteSpace(cfg.MchId)
            || string.IsNullOrWhiteSpace(cfg.SerialNo) || string.IsNullOrWhiteSpace(cfg.PrivateKeyPem))
            throw new BusinessException("微信支付配置不完整，需配置 AppId、MchId、SerialNo、PrivateKeyPem");
        var body = JsonSerializer.Serialize(new
        {
            appid = cfg.AppId,
            mchid = cfg.MchId,
            description = subject,
            out_trade_no = outTradeNo,
            notify_url = string.IsNullOrWhiteSpace(cfg.NotifyUrl) ? null : cfg.NotifyUrl,
            // 微信支付金额单位为分，使用 AwayFromZero 保证小数点后第三位进位符合人民币常规舍入预期。
            amount = new { total = (int)Math.Round(amount * 100, MidpointRounding.AwayFromZero), currency = "CNY" }
        }, JsonOptions);
        var text = await WechatV3RequestAsync(cfg, "POST", "/v3/pay/transactions/native", body);
        using var doc = JsonDocument.Parse(text);
        // 微信 Native 下单返回 code_url 供前端生成二维码，若字段缺失则以空字符串兜底保留订单仍可查询。
        var codeUrl = GetJsonString(doc.RootElement, "code_url") ?? string.Empty;
        return JsonSerializer.Serialize(new { mode = "Real", channel = "wechat", outTradeNo, payUrl = codeUrl }, JsonOptions);
    }

    /// <summary>
    /// 生成支付宝当面付/扫码支付预下单参数：校验 AppId 与私钥后组装业务参数 biz_content，
    /// 通过 BuildAlipayQuery 生成带 RSA2 签名的公共请求参数，并拼接到配置的支付宝网关地址形成可访问的支付链接；
    /// 最终与 Mock 模式保持一致的 JSON 结构（mode、channel、outTradeNo、payUrl）返回。
    /// </summary>
    private static string CreateAlipayPrecreateParams(AlipaySettings cfg, string outTradeNo, string subject, decimal amount, string account)
    {
        if (string.IsNullOrWhiteSpace(cfg.AppId) || string.IsNullOrWhiteSpace(cfg.PrivateKeyPem))
            throw new BusinessException("支付宝配置不完整，需配置 AppId、PrivateKeyPem");
        var biz = new Dictionary<string, object?>
        {
            ["out_trade_no"] = outTradeNo,
            // 支付宝金额为元，使用固定两位小数的 InvariantCulture 字符串避免区域设置把小数点格式化成逗号。
            ["total_amount"] = amount.ToString("0.00", CultureInfo.InvariantCulture),
            ["subject"] = subject
        };
        var query = BuildAlipayQuery(cfg, "alipay.trade.precreate", biz);
        // 网关可能自带查询串（例如已有 ?charset=...），根据是否含问号选择 & 或 ? 拼接，避免产生非法 URL。
        var payUrl = cfg.Gateway + (cfg.Gateway.Contains('?') ? "&" : "?") + query;
        return JsonSerializer.Serialize(new { mode = "Real", channel = "alipay", outTradeNo, payUrl }, JsonOptions);
    }

    /// <summary>
    /// 按支付宝开放平台网关规范构造带签名的请求参数串：填充 app_id、method、format、charset、sign_type=RSA2、
    /// 当前时间、version、biz_content 及可选 notify_url，按参数名 Ordinal 升序拼接成待签名原文，
    /// 使用应用私钥执行 RSA-SHA256/PKCS1 签名，并对 Base64 签名做 URL 转义后追加 sign 参数返回。
    /// 该方法同时服务于预下单与退款请求。
    /// </summary>
    private static string BuildAlipayQuery(AlipaySettings cfg, string method, Dictionary<string, object?> bizContent)
    {
        var parameters = new Dictionary<string, string>
        {
            ["app_id"] = cfg.AppId,
            ["method"] = method,
            ["format"] = "JSON",
            ["charset"] = "utf-8",
            ["sign_type"] = "RSA2",
            ["timestamp"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            ["version"] = "1.0",
            ["biz_content"] = JsonSerializer.Serialize(bizContent, new JsonSerializerOptions(JsonSerializerDefaults.Web))
        };
        if (!string.IsNullOrWhiteSpace(cfg.NotifyUrl)) parameters["notify_url"] = cfg.NotifyUrl;
        // 支付宝签名原文要求参数名 ASCII 升序（Ordinal）且不进行 URL 编码，签名完成后再对 sign 做 URL 转义。
        var content = string.Join("&", parameters.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => $"{kv.Key}={kv.Value}"));
        var sign = RsaSign(content, cfg.PrivateKeyPem);
        return content + "&sign=" + Uri.EscapeDataString(sign);
    }

    /// <summary>
    /// 发送一次微信支付 API v3 请求并返回响应原文：按微信 V3 规则用 <c>方法\n路径\n时间戳\n随机串\n请求体\n</c>
    /// 构造签名串，以商户私钥生成 SHA256-RSA2048 签名并组装 WECHATPAY2-SHA256-RSA2048 Authorization 头；
    /// 请求超时固定 10 秒，非 2xx 响应记录告警日志并抛出包含状态码与响应体的业务异常。
    /// </summary>
    private async Task<string> WechatV3RequestAsync(WechatPaySettings cfg, string method, string path, string jsonBody)
    {
        var nonce = Guid.NewGuid().ToString("N");
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
        // V3 签名串每行以 \n 分隔并以 \n 结尾，路径需包含查询串（当前调用均为纯路径），签名覆盖请求体原文。
        var message = $"{method}\n{path}\n{timestamp}\n{nonce}\n{jsonBody}\n";
        var signature = RsaSign(message, cfg.PrivateKeyPem);
        var authorization = $"WECHATPAY2-SHA256-RSA2048 mchid=\"{cfg.MchId}\",nonce_str=\"{nonce}\",signature=\"{signature}\",timestamp=\"{timestamp}\",serial_no=\"{cfg.SerialNo}\"";
        // 每次请求新建 HttpClient 并设置 10 秒超时，避免复用长期客户端时受 DNS/连接池状态影响（当前方法调用频次低）。
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        using var request = new HttpRequestMessage(new HttpMethod(method), cfg.Gateway.TrimEnd('/') + path)
        {
            Content = new StringContent(jsonBody, Encoding.UTF8, "application/json")
        };
        request.Headers.TryAddWithoutValidation("Authorization", authorization);
        request.Headers.TryAddWithoutValidation("Accept", "application/json");
        using var response = await client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
        {
            // 仅记录状态码，不记录可能含签名或敏感业务字段的完整响应体；完整响应体通过业务异常返回给上层排查。
            _logger.LogWarning("微信支付请求失败 Status={Status}", (int)response.StatusCode);
            throw new BusinessException($"微信支付请求失败：HTTP {(int)response.StatusCode} {text}");
        }

        return text;
    }

    /// <summary>
    /// 根据支付回调 JSON 将对应待支付订单幂等标记为已支付：优先读取 out_trade_no，其次读取 outTradeNo；
    /// 交易号依次尝试传入的候选字段名（如 transaction_id/transactionId），全部缺失时生成 PAY 前缀的兜底交易号；
    /// 写入状态 1、支付时间及 pay-notify 操作人。订单已非待支付时直接返回，防止重复回调覆盖后续退款等状态。
    /// </summary>
    private async Task MarkPaidFromJson(string json, params string[] transactionIdKeys)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var outTradeNo = GetJsonString(root, "out_trade_no") ?? GetJsonString(root, "outTradeNo");
        if (string.IsNullOrWhiteSpace(outTradeNo)) throw new BusinessException("回调缺少订单号");
        var order = await _db.Queryable<SysPayOrder>().Where(x => x.OutTradeNo == outTradeNo && !x.IsDeleted).FirstAsync()
            ?? throw new BusinessException("订单不存在", 404);
        // 幂等短路：已支付、已退款或已关闭的订单不再被回调改写，避免覆盖退款状态或交易号。
        if (order.Status != 0) return;
        var transactionId = string.Empty;
        // 微信不同版本回调字段命名不同，按调用方给出的优先级依次探测，遇到第一个非空交易号即停止。
        foreach (var key in transactionIdKeys)
        {
            transactionId = GetJsonString(root, key) ?? string.Empty;
            if (transactionId.Length > 0) break;
        }

        var now = DateTime.Now;
        order.Status = 1;
        order.TransactionId = string.IsNullOrWhiteSpace(transactionId) ? $"PAY{now:yyyyMMddHHmmss}{order.Id}" : transactionId;
        order.PaidTime = now;
        order.UpdateBy = "pay-notify";
        order.UpdateTime = now;
        await _db.Updateable(order).ExecuteCommandAsync();
    }

    /// <summary>
    /// 以大小写不敏感方式读取 JSON 对象的指定属性并转为字符串：非对象元素返回 null，
    /// 字符串属性返回原值，数字、布尔、对象等非字符串属性返回其 JSON 文本表示，字段不存在返回 null。
    /// 用于兼容渠道回调中驼峰/下划线字段和数值型交易号。
    /// </summary>
    private static string? GetJsonString(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object) return null;
        foreach (var property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                return property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString() : property.Value.ToString();
        }

        return null;
    }

    /// <summary>
    /// 以大小写不敏感方式在 JSON 对象中查找指定属性并返回其原始 <see cref="JsonElement"/>；
    /// 根节点不是对象或属性不存在时返回 null，供解析支付宝响应节点和微信回调 resource 节点使用。
    /// </summary>
    private static JsonElement? FindJsonProperty(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object) return null;
        foreach (var property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase)) return property.Value;
        }

        return null;
    }

    /// <summary>
    /// 将支付渠道模式归一化为安全白名单值：仅忽略大小写等于 <c>Real</c> 时返回 Real，
    /// 其余 null、空串、Mock 或未知配置一律返回 Mock，避免未知模式意外触发真实资金请求。
    /// </summary>
    private static string NormalizeMode(string? mode)
        => string.Equals(mode, "Real", StringComparison.OrdinalIgnoreCase) ? "Real" : "Mock";

    /// <summary>
    /// 将配置中的私钥/公钥文本规范化为 PEM 格式：去除首尾空白并把字面量 "\n" 转为真实换行；
    /// 已包含 BEGIN 头的 PEM 原文直接返回，否则按传入标签（PRIVATE KEY 或 PUBLIC KEY）自动补齐 BEGIN/END 边界行。
    /// </summary>
    private static string NormalizePem(string input, string label)
    {
        var text = input.Trim().Replace("\\n", "\n");
        if (text.Contains("-----BEGIN")) return text;
        return $"-----BEGIN {label}-----\n{text}\n-----END {label}-----";
    }

    /// <summary>
    /// 使用 RSA 私钥对待签名原文生成 SHA256withRSA（PKCS#1 v1.5）签名并返回 Base64 字符串；
    /// 私钥支持原始 Base64 或完整 PEM，由 NormalizePem 统一补齐格式，供支付宝请求签名和微信 V3 请求签名使用。
    /// </summary>
    private static string RsaSign(string content, string privateKeyPem)
    {
        using var rsa = RSA.Create();
        rsa.ImportFromPem(NormalizePem(privateKeyPem, "PRIVATE KEY"));
        return Convert.ToBase64String(rsa.SignData(Encoding.UTF8.GetBytes(content), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
    }

    /// <summary>
    /// 使用 RSA 公钥验证 Base64 签名是否与原文匹配（SHA256withRSA、PKCS#1 v1.5）。
    /// 仅捕获密码学异常与 Base64 格式异常并返回 false，避免非法公钥、损坏签名或格式错误导致回调处理崩溃。
    /// </summary>
    private static bool RsaVerify(string content, string signatureBase64, string publicKeyPem)
    {
        try
        {
            using var rsa = RSA.Create();
            rsa.ImportFromPem(NormalizePem(publicKeyPem, "PUBLIC KEY"));
            return rsa.VerifyData(Encoding.UTF8.GetBytes(content), Convert.FromBase64String(signatureBase64), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            // 验签失败语义包括签名内容不匹配、公钥不可用或签名不是合法 Base64，统一按验签不通过处理。
            return false;
        }
    }

    /// <summary>
    /// 按主键查找未删除的支付订单实体；不存在或已软删除时抛出 404 业务异常，供详情查询、模拟支付和退款复用。
    /// </summary>
    private async Task<SysPayOrder> FindAsync(long id)
        => await _db.Queryable<SysPayOrder>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync()
            ?? throw new BusinessException("支付订单不存在", 404);

    /// <summary>
    /// 校验当前登录用户是否有权操作指定支付订单：按角色数据范围匹配订单创建人主键或创建人机构快照，
    /// 越权时抛出 403 业务异常，供详情查看、模拟支付与退款等操作复用。
    /// </summary>
    private async Task EnsureOrderAccessAsync(SysPayOrder entity)
    {
        var userId = _currentUser.RequireUserId();
        // 单条查看与操作使用与列表一致的支付订单接口数据范围编码，避免口径不一致导致越权。
        var scope = await _dataScopeService.GetUserScopeAsync(userId, DataScopeApiCatalog.PayOrderList);
        if (!scope.CanAccess(entity, userId))
        {
            throw new BusinessException("无权操作该支付订单", 403);
        }
    }

    /// <summary>
    /// 将支付订单实体映射为对外 DTO，完整暴露订单业务字段（商户订单号、渠道、标题、金额、状态、交易号、
    /// 支付参数、支付/退款时间、备注及创建审计信息），不包含数据库内部软删除标记。
    /// </summary>
    private static PayOrderDto ToDto(SysPayOrder x) => new()
    {
        Id = x.Id,
        OutTradeNo = x.OutTradeNo,
        Channel = x.Channel,
        Subject = x.Subject,
        Amount = x.Amount,
        Status = x.Status,
        TransactionId = x.TransactionId,
        PayParams = x.PayParams,
        PaidTime = x.PaidTime,
        RefundTime = x.RefundTime,
        Remark = x.Remark,
        BizType = x.BizType,
        BizId = x.BizId,
        CreateBy = x.CreateBy,
        CreateTime = x.CreateTime
    };
}
