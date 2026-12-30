// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/PaymentService.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

/// <summary>
/// PaymentService：应用服务/处理器（src/backend/LunarXanadu.Application/Services/PaymentService.cs）
/// </summary>
public class PaymentService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly ISqlSugarClient _db;
    private readonly PaymentSettings _settings;
    private readonly ILogger<PaymentService> _logger;

    /// <summary>
    /// 构造函数：初始化 PaymentService 实例及其依赖
    /// </summary>
    public PaymentService(ISqlSugarClient db, PaymentSettings settings, ILogger<PaymentService> logger)
    {
        _db = db;
        _settings = settings;
        _logger = logger;
    }

    /// <summary>
    /// 获取配置（PaymentService.GetConfig）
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
                Configured = !string.IsNullOrWhiteSpace(_settings.Wechat.AppId) && !string.IsNullOrWhiteSpace(_settings.Wechat.MchId)
            },
            new PayChannelDto
            {
                Channel = "alipay",
                Enabled = _settings.Alipay.Enabled,
                Mode = NormalizeMode(_settings.Alipay.Mode),
                Configured = !string.IsNullOrWhiteSpace(_settings.Alipay.AppId) && !string.IsNullOrWhiteSpace(_settings.Alipay.PrivateKeyPem)
            }
        ]
    };

    /// <summary>
    /// 获取订单（PaymentService.GetOrdersAsync）
    /// </summary>
    public async Task<PageResult<PayOrderDto>> GetOrdersAsync(PayOrderQuery query)
    {
        var keyword = query.Keyword?.Trim();
        var channel = query.Channel?.Trim().ToLowerInvariant();
        RefAsync<int> total = 0;
        var list = await _db.Queryable<SysPayOrder>()
            .Where(x => !x.IsDeleted)
            .WhereIF(!string.IsNullOrWhiteSpace(channel), x => x.Channel == channel)
            .WhereIF(query.Status.HasValue, x => x.Status == query.Status!.Value)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x =>
                x.OutTradeNo.Contains(keyword!) || x.Subject.Contains(keyword!) ||
                (x.TransactionId != null && x.TransactionId.Contains(keyword!)))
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
    /// 获取订单（PaymentService.GetOrderAsync）
    /// </summary>
    public async Task<PayOrderDto> GetOrderAsync(long id) => ToDto(await FindAsync(id));

    /// <summary>
    /// 创建订单（PaymentService.CreateOrderAsync）
    /// </summary>
    public async Task<PayOrderDto> CreateOrderAsync(CreatePayOrderRequest request, string account)
    {
        var channel = request.Channel.Trim().ToLowerInvariant();
        var amount = Math.Round(request.Amount, 2, MidpointRounding.AwayFromZero);
        if (amount <= 0) throw new BusinessException("支付金额必须大于 0");
        var subject = request.Subject.Trim();
        var outTradeNo = $"LX{DateTime.Now:yyyyMMddHHmmss}{RandomNumberGenerator.GetInt32(100000, 999999)}";
        string payParams;
        if (channel == "wechat")
        {
            var cfg = _settings.Wechat;
            if (!cfg.Enabled) throw new BusinessException("微信支付未启用");
            payParams = NormalizeMode(cfg.Mode) == "Mock"
                ? JsonSerializer.Serialize(new { mode = "Mock", channel, outTradeNo, payUrl = $"mockpay://wechat/{outTradeNo}" }, JsonOptions)
                : await CreateWechatNativeOrderAsync(cfg, outTradeNo, subject, amount, account);
        }
        else if (channel == "alipay")
        {
            var cfg = _settings.Alipay;
            if (!cfg.Enabled) throw new BusinessException("支付宝未启用");
            payParams = NormalizeMode(cfg.Mode) == "Mock"
                ? JsonSerializer.Serialize(new { mode = "Mock", channel, outTradeNo, payUrl = $"mockpay://alipay/{outTradeNo}" }, JsonOptions)
                : CreateAlipayPrecreateParams(cfg, outTradeNo, subject, amount, account);
        }
        else
        {
            throw new BusinessException("支付渠道仅支持 wechat 或 alipay");
        }

        var entity = new SysPayOrder
        {
            OutTradeNo = outTradeNo,
            Channel = channel,
            Subject = subject,
            Amount = amount,
            Status = 0,
            PayParams = payParams,
            Remark = request.Remark?.Trim(),
            CreateBy = account,
            CreateTime = DateTime.Now
        };
        entity.Id = await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
        return ToDto(entity);
    }

    /// <summary>
    /// 模拟支付（PaymentService.MockPayAsync）
    /// </summary>
    public async Task<PayOrderDto> MockPayAsync(long id, string account)
    {
        var entity = await FindAsync(id);
        var mode = entity.Channel == "wechat" ? NormalizeMode(_settings.Wechat.Mode) : NormalizeMode(_settings.Alipay.Mode);
        if (mode != "Mock") throw new BusinessException("仅 Mock 模式支持模拟支付，真实模式请通过支付渠道回调完成支付");
        if (entity.Status != 0) throw new BusinessException("当前订单状态不可支付");
        var now = DateTime.Now;
        entity.Status = 1;
        entity.TransactionId = $"MOCK{entity.Channel.ToUpperInvariant()}{now:yyyyMMddHHmmss}{entity.Id}";
        entity.PaidTime = now;
        entity.UpdateBy = account;
        entity.UpdateTime = now;
        await _db.Updateable(entity).ExecuteCommandAsync();
        return ToDto(entity);
    }

    /// <summary>
    /// 退款（PaymentService.RefundAsync）
    /// </summary>
    public async Task<PayOrderDto> RefundAsync(long id, string account)
    {
        var entity = await FindAsync(id);
        if (entity.Status != 1) throw new BusinessException("仅已支付订单支持退款");
        var now = DateTime.Now;
        if (entity.Channel == "wechat")
        {
            var cfg = _settings.Wechat;
            if (NormalizeMode(cfg.Mode) == "Real")
            {
                if (string.IsNullOrWhiteSpace(cfg.MchId) || string.IsNullOrWhiteSpace(cfg.PrivateKeyPem))
                    throw new BusinessException("微信支付配置不完整");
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
                var query = BuildAlipayQuery(cfg, "alipay.trade.refund", biz);
                using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
                using var response = await client.PostAsync(cfg.Gateway, new StringContent(query, Encoding.UTF8, "application/x-www-form-urlencoded"));
                var text = await response.Content.ReadAsStringAsync();
                if (!response.IsSuccessStatusCode) throw new BusinessException($"支付宝退款失败：HTTP {(int)response.StatusCode}");
                using var doc = JsonDocument.Parse(text);
                var node = FindJsonProperty(doc.RootElement, "alipay_trade_refund_response");
                var code = node is null ? null : GetJsonString(node.Value, "code");
                if (code != "10000") throw new BusinessException($"支付宝退款失败：{text}");
            }
        }

        entity.Status = 2;
        entity.RefundTime = now;
        entity.UpdateBy = account;
        entity.UpdateTime = now;
        await _db.Updateable(entity).ExecuteCommandAsync();
        return ToDto(entity);
    }

    /// <summary>
    /// 处理微信通知（PaymentService.HandleWechatNotifyAsync）
    /// </summary>
    public async Task<bool> HandleWechatNotifyAsync(IReadOnlyDictionary<string, string> headers, string body)
    {
        var cfg = _settings.Wechat;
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
        var verifyText = $"{timestamp}\n{nonce}\n{body}\n";
        if (!RsaVerify(verifyText, signature, cfg.PlatformPublicKeyPem))
            throw new BusinessException("微信支付回调验签失败");

        using var doc = JsonDocument.Parse(body);
        var resource = FindJsonProperty(doc.RootElement, "resource") ?? throw new BusinessException("微信支付回调缺少 resource");
        var ciphertext = GetJsonString(resource, "ciphertext") ?? string.Empty;
        var resourceNonce = GetJsonString(resource, "nonce") ?? string.Empty;
        var aad = GetJsonString(resource, "associated_data") ?? string.Empty;
        var keyBytes = Encoding.UTF8.GetBytes(cfg.ApiV3Key);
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
            throw new BusinessException("微信支付回调解密失败");
        }

        await MarkPaidFromJson(Encoding.UTF8.GetString(plain), "transaction_id", "transactionId");
        return true;
    }

    /// <summary>
    /// 处理支付宝通知（PaymentService.HandleAlipayNotifyAsync）
    /// </summary>
    public async Task<bool> HandleAlipayNotifyAsync(IReadOnlyDictionary<string, string> form)
    {
        var cfg = _settings.Alipay;
        var outTradeNo = form.TryGetValue("out_trade_no", out var no) ? no : form.TryGetValue("outTradeNo", out var no2) ? no2 : string.Empty;
        if (string.IsNullOrWhiteSpace(outTradeNo)) throw new BusinessException("回调缺少 out_trade_no");
        if (NormalizeMode(cfg.Mode) == "Real")
        {
            if (string.IsNullOrWhiteSpace(cfg.AlipayPublicKeyPem)) throw new BusinessException("支付宝真实回调需要配置 AlipayPublicKeyPem");
            if (!form.TryGetValue("sign", out var sign) || string.IsNullOrWhiteSpace(sign)) throw new BusinessException("支付宝回调缺少签名");
            var content = string.Join("&", form.Where(kv => kv.Key != "sign" && kv.Key != "sign_type" && !string.IsNullOrEmpty(kv.Value))
                .OrderBy(kv => kv.Key, StringComparer.Ordinal)
                .Select(kv => $"{kv.Key}={kv.Value}"));
            if (!RsaVerify(content, sign, cfg.AlipayPublicKeyPem)) throw new BusinessException("支付宝回调验签失败");
            var tradeStatus = form.TryGetValue("trade_status", out var status) ? status : string.Empty;
            if (tradeStatus is not ("TRADE_SUCCESS" or "TRADE_FINISHED")) return false;
        }

        var order = await _db.Queryable<SysPayOrder>().Where(x => x.OutTradeNo == outTradeNo && !x.IsDeleted).FirstAsync()
            ?? throw new BusinessException("订单不存在", 404);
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
    /// 验证支付宝 Signature（PaymentService.VerifyAlipaySignature）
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
            return false;
        }
    }

    /// <summary>
    /// 创建微信 Native 订单（PaymentService.CreateWechatNativeOrderAsync）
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
            amount = new { total = (int)Math.Round(amount * 100, MidpointRounding.AwayFromZero), currency = "CNY" }
        }, JsonOptions);
        var text = await WechatV3RequestAsync(cfg, "POST", "/v3/pay/transactions/native", body);
        using var doc = JsonDocument.Parse(text);
        var codeUrl = GetJsonString(doc.RootElement, "code_url") ?? string.Empty;
        return JsonSerializer.Serialize(new { mode = "Real", channel = "wechat", outTradeNo, payUrl = codeUrl }, JsonOptions);
    }

    /// <summary>
    /// 创建支付宝 Precreate 参数（PaymentService.CreateAlipayPrecreateParams）
    /// </summary>
    private static string CreateAlipayPrecreateParams(AlipaySettings cfg, string outTradeNo, string subject, decimal amount, string account)
    {
        if (string.IsNullOrWhiteSpace(cfg.AppId) || string.IsNullOrWhiteSpace(cfg.PrivateKeyPem))
            throw new BusinessException("支付宝配置不完整，需配置 AppId、PrivateKeyPem");
        var biz = new Dictionary<string, object?>
        {
            ["out_trade_no"] = outTradeNo,
            ["total_amount"] = amount.ToString("0.00", CultureInfo.InvariantCulture),
            ["subject"] = subject
        };
        var query = BuildAlipayQuery(cfg, "alipay.trade.precreate", biz);
        var payUrl = cfg.Gateway + (cfg.Gateway.Contains('?') ? "&" : "?") + query;
        return JsonSerializer.Serialize(new { mode = "Real", channel = "alipay", outTradeNo, payUrl }, JsonOptions);
    }

    /// <summary>
    /// 构建支付宝查询（PaymentService.BuildAlipayQuery）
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
        var content = string.Join("&", parameters.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => $"{kv.Key}={kv.Value}"));
        var sign = RsaSign(content, cfg.PrivateKeyPem);
        return content + "&sign=" + Uri.EscapeDataString(sign);
    }

    /// <summary>
    /// 微信 V3 请求（PaymentService.WechatV3RequestAsync）
    /// </summary>
    private async Task<string> WechatV3RequestAsync(WechatPaySettings cfg, string method, string path, string jsonBody)
    {
        var nonce = Guid.NewGuid().ToString("N");
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
        var message = $"{method}\n{path}\n{timestamp}\n{nonce}\n{jsonBody}\n";
        var signature = RsaSign(message, cfg.PrivateKeyPem);
        var authorization = $"WECHATPAY2-SHA256-RSA2048 mchid=\"{cfg.MchId}\",nonce_str=\"{nonce}\",signature=\"{signature}\",timestamp=\"{timestamp}\",serial_no=\"{cfg.SerialNo}\"";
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
            _logger.LogWarning("微信支付请求失败 Status={Status}", (int)response.StatusCode);
            throw new BusinessException($"微信支付请求失败：HTTP {(int)response.StatusCode} {text}");
        }

        return text;
    }

    /// <summary>
    /// Mark Paid 从 json（PaymentService.MarkPaidFromJson）
    /// </summary>
    private async Task MarkPaidFromJson(string json, params string[] transactionIdKeys)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var outTradeNo = GetJsonString(root, "out_trade_no") ?? GetJsonString(root, "outTradeNo");
        if (string.IsNullOrWhiteSpace(outTradeNo)) throw new BusinessException("回调缺少订单号");
        var order = await _db.Queryable<SysPayOrder>().Where(x => x.OutTradeNo == outTradeNo && !x.IsDeleted).FirstAsync()
            ?? throw new BusinessException("订单不存在", 404);
        if (order.Status != 0) return;
        var transactionId = string.Empty;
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
    /// 获取 json String（PaymentService.GetJsonString）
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
    /// 查找 json Property（PaymentService.FindJsonProperty）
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
    /// 规范化模式（PaymentService.NormalizeMode）
    /// </summary>
    private static string NormalizeMode(string? mode)
        => string.Equals(mode, "Real", StringComparison.OrdinalIgnoreCase) ? "Real" : "Mock";

    /// <summary>
    /// 规范化 Pem（PaymentService.NormalizePem）
    /// </summary>
    private static string NormalizePem(string input, string label)
    {
        var text = input.Trim().Replace("\\n", "\n");
        if (text.Contains("-----BEGIN")) return text;
        return $"-----BEGIN {label}-----\n{text}\n-----END {label}-----";
    }

    /// <summary>
    /// Rsa 签名（PaymentService.RsaSign）
    /// </summary>
    private static string RsaSign(string content, string privateKeyPem)
    {
        using var rsa = RSA.Create();
        rsa.ImportFromPem(NormalizePem(privateKeyPem, "PRIVATE KEY"));
        return Convert.ToBase64String(rsa.SignData(Encoding.UTF8.GetBytes(content), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
    }

    /// <summary>
    /// Rsa 验证（PaymentService.RsaVerify）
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
            return false;
        }
    }

    /// <summary>
    /// 查找（PaymentService.FindAsync）
    /// </summary>
    private async Task<SysPayOrder> FindAsync(long id)
        => await _db.Queryable<SysPayOrder>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync()
            ?? throw new BusinessException("支付订单不存在", 404);

    /// <summary>
    /// 转换为 DTO（PaymentService.ToDto）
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
        CreateBy = x.CreateBy,
        CreateTime = x.CreateTime
    };
}
