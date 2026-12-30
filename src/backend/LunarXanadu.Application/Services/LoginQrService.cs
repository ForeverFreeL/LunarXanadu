// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/LoginQrService.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.Security.Cryptography;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using CacheService = LunarXanadu.Core.Abstractions.ICacheService;

namespace LunarXanadu.Application.Services;

/// <summary>
/// LoginQrService：应用服务/处理器（src/backend/LunarXanadu.Application/Services/LoginQrService.cs）
/// </summary>
public class LoginQrService
{
    private const string KeyPrefix = "qr:login:";
    private readonly CacheService _cache;
    private readonly AuthService _authService;
    private readonly QrLoginSettings _settings;

    /// <summary>
    /// 构造函数：初始化 LoginQrService 实例及其依赖
    /// </summary>
    public LoginQrService(CacheService cache, AuthService authService, QrLoginSettings settings)
    {
        _cache = cache;
        _authService = authService;
        _settings = settings;
    }

    /// <summary>
    /// QrState：类型定义（src/backend/LunarXanadu.Application/Services/LoginQrService.cs）
    /// </summary>
    private sealed class QrState
    {
        /// <summary>
        /// Ticket 属性：Ticket
        /// </summary>
        public string Ticket { get; set; } = string.Empty;
        /// <summary>
        /// Status 属性：状态
        /// </summary>
        public string Status { get; set; } = "pending";
        /// <summary>
        /// UserId 属性：用户编号
        /// </summary>
        public long? UserId { get; set; }
        /// <summary>
        /// ExpiresAt 属性：Expires 于
        /// </summary>
        public DateTime ExpiresAt { get; set; }
    }

    /// <summary>
    /// 创建（QrState.CreateAsync）
    /// </summary>
    public async Task<QrLoginCreateDto> CreateAsync()
    {
        var ticket = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        var expireSeconds = Math.Clamp(_settings.ExpireSeconds <= 0 ? 180 : _settings.ExpireSeconds, 30, 900);
        var state = new QrState { Ticket = ticket, Status = "pending", ExpiresAt = DateTime.Now.AddSeconds(expireSeconds) };
        await _cache.SetAsync(KeyPrefix + ticket, state, TimeSpan.FromSeconds(expireSeconds + 30));
        var separator = _settings.ConfirmBaseUrl.Contains('?') ? "&" : "?";
        return new QrLoginCreateDto
        {
            Ticket = ticket,
            Content = $"{_settings.ConfirmBaseUrl}{separator}ticket={Uri.EscapeDataString(ticket)}",
            ExpireInSeconds = expireSeconds
        };
    }

    /// <summary>
    /// 确认（QrState.ConfirmAsync）
    /// </summary>
    public async Task ConfirmAsync(string ticket, long userId)
    {
        var key = KeyPrefix + ticket.Trim();
        var state = await _cache.GetAsync<QrState>(key);
        if (state is null || state.ExpiresAt <= DateTime.Now)
            throw new BusinessException("二维码已过期，请在登录页刷新");
        if (state.Status == "confirmed")
            throw new BusinessException("二维码已确认，请勿重复操作");
        state.Status = "confirmed";
        state.UserId = userId;
        var ttl = state.ExpiresAt - DateTime.Now;
        await _cache.SetAsync(key, state, ttl > TimeSpan.FromSeconds(1) ? ttl : TimeSpan.FromSeconds(1));
    }

    /// <summary>
    /// 获取状态（QrState.GetStatusAsync）
    /// </summary>
    public async Task<QrLoginStatusDto> GetStatusAsync(string ticket, string? ip, string? userAgent, string? traceId)
    {
        var key = KeyPrefix + ticket.Trim();
        var state = await _cache.GetAsync<QrState>(key);
        if (state is null || state.ExpiresAt <= DateTime.Now)
        {
            if (state is not null) await _cache.RemoveAsync(key);
            return new QrLoginStatusDto { Status = "expired" };
        }

        if (state.Status == "pending" || state.UserId is null)
        {
            return new QrLoginStatusDto { Status = "pending" };
        }

        await _cache.RemoveAsync(key);
        var tokens = await _authService.LoginByScanAsync(state.UserId.Value, ip, userAgent, traceId);
        return new QrLoginStatusDto { Status = "confirmed", Tokens = tokens };
    }
}
