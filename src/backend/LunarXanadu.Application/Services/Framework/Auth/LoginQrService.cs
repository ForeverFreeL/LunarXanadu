// ------------------------------------------------------------
// 文件说明：LoginQrService.cs 负责扫码登录票据的生命周期管理：生成一次性待确认票据并写入缓存、
//          已登录用户扫码确认绑定用户、登录页轮询状态并在确认后消费票据换取令牌。
// 状态流转：pending（待扫码确认）-> confirmed（已确认并绑定用户）-> 被轮询消费或过期。
// ------------------------------------------------------------
using System.Security.Cryptography;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using CacheService = LunarXanadu.Core.Abstractions.ICacheService;

namespace LunarXanadu.Application.Services.Framework.Auth;

/// <summary>
/// 扫码登录服务。以缓存作为短期状态存储：CreateAsync 生成随机 ticket 并保存待确认状态；
/// ConfirmAsync 由已登录端扫码后绑定 userId 并转为 confirmed；GetStatusAsync 供登录页轮询，
/// 确认后立即删除缓存（一次性票据）并调用 AuthService 签发令牌，防止同一二维码被重复消费。
/// </summary>
public class LoginQrService
{
    /// <summary>扫码登录状态在缓存中的键前缀，完整键为 "qr:login:" + ticket。</summary>
    private const string KeyPrefix = "qr:login:";
    /// <summary>分布式/本地缓存抽象，用于保存带 TTL 的二维码状态对象。</summary>
    private readonly CacheService _cache;
    /// <summary>认证服务，扫码确认后用于按用户 ID 签发登录令牌并落登录日志与事件。</summary>
    private readonly AuthService _authService;
    /// <summary>扫码登录配置，提供二维码有效期与扫码确认页基础地址。</summary>
    private readonly QrLoginSettings _settings;

    /// <summary>
    /// 注入缓存、认证服务与扫码登录配置；构造函数不生成票据也不访问缓存。
    /// </summary>
    public LoginQrService(CacheService cache, AuthService authService, QrLoginSettings settings)
    {
        _cache = cache;
        _authService = authService;
        _settings = settings;
    }

    /// <summary>
    /// 缓存中保存的扫码登录状态快照：记录票据、当前状态（pending/confirmed）、确认用户 ID 与本地过期时间，
    /// 序列化后整体存入缓存，供确认端与轮询端共享。
    /// </summary>
    private sealed class QrState
    {
        /// <summary>二维码一次性票据，32 位小写十六进制随机串，同时作为缓存键后缀。</summary>
        public string Ticket { get; set; } = string.Empty;
        /// <summary>扫码状态：pending 表示等待扫码确认，confirmed 表示已由某用户确认并绑定 UserId。</summary>
        public string Status { get; set; } = "pending";
        /// <summary>扫码确认人的用户 ID，仅在状态变为 confirmed 后由 ConfirmAsync 写入。</summary>
        public long? UserId { get; set; }
        /// <summary>二维码业务过期时间（服务器本地时间），轮询与确认时均以此判断是否过期。</summary>
        public DateTime ExpiresAt { get; set; }
    }

    /// <summary>
    /// 创建扫码登录二维码。使用密码学随机数生成 16 字节 ticket 转十六进制；有效期取配置值并钳制在 30 至 900 秒，
    /// 配置缺失/非法时默认 180 秒。以 pending 状态写入缓存（缓存 TTL 比业务有效期多 30 秒以便轮询端能识别过期状态），
    /// 返回 ticket、拼接好 ticket 参数的确认页 URL 以及有效秒数。
    /// </summary>
    public async Task<QrLoginCreateDto> CreateAsync()
    {
        var ticket = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        var expireSeconds = Math.Clamp(_settings.ExpireSeconds <= 0 ? 180 : _settings.ExpireSeconds, 30, 900);
        var state = new QrState { Ticket = ticket, Status = "pending", ExpiresAt = DateTime.Now.AddSeconds(expireSeconds) };
        // 缓存 TTL 额外保留 30 秒，避免二维码刚过期缓存就被清掉而无法向轮询端返回 expired 语义。
        await _cache.SetAsync(KeyPrefix + ticket, state, TimeSpan.FromSeconds(expireSeconds + 30));
        // 确认页地址可能已带查询串，此时需使用 & 追加 ticket 参数。
        var separator = _settings.ConfirmBaseUrl.Contains('?') ? "&" : "?";
        return new QrLoginCreateDto
        {
            Ticket = ticket,
            Content = $"{_settings.ConfirmBaseUrl}{separator}ticket={Uri.EscapeDataString(ticket)}",
            ExpireInSeconds = expireSeconds
        };
    }

    /// <summary>
    /// 由已登录用户在扫码确认页确认登录。按 ticket 读取二维码状态，不存在或已过期时抛出业务异常提示刷新；
    /// 已确认过的二维码禁止重复绑定其他用户；校验通过后写入 confirmed 状态与 userId，
    /// 并以剩余有效期为 TTL 回写缓存（最低保留 1 秒，避免边界情况下立即失效）。
    /// </summary>
    public async Task ConfirmAsync(string ticket, long userId)
    {
        var key = KeyPrefix + ticket.Trim();
        var state = await _cache.GetAsync<QrState>(key);
        if (state is null || state.ExpiresAt <= DateTime.Now)
            throw new BusinessException("二维码已过期，请在登录页刷新");
        // 已确认的票据不允许被第二个用户覆盖绑定，防止二维码被抢绑。
        if (state.Status == "confirmed")
            throw new BusinessException("二维码已确认，请勿重复操作");
        state.Status = "confirmed";
        state.UserId = userId;
        var ttl = state.ExpiresAt - DateTime.Now;
        // 剩余有效期不足 1 秒时按 1 秒写入，保证轮询端至少还能读取到一次 confirmed 状态并完成令牌签发。
        await _cache.SetAsync(key, state, ttl > TimeSpan.FromSeconds(1) ? ttl : TimeSpan.FromSeconds(1));
    }

    /// <summary>
    /// 查询二维码扫码状态供登录页轮询。缓存缺失或业务时间已过期时返回 expired（若仍有记录则顺手删除）；
    /// 状态为 pending 或尚未绑定用户时返回 pending；已确认时先删除缓存确保一次性消费，
    /// 再调用 AuthService.LoginByScanAsync 为该用户签发令牌，返回 confirmed 及令牌结果。
    /// </summary>
    public async Task<QrLoginStatusDto> GetStatusAsync(string ticket, string? ip, string? userAgent, string? traceId)
    {
        var key = KeyPrefix + ticket.Trim();
        var state = await _cache.GetAsync<QrState>(key);
        if (state is null || state.ExpiresAt <= DateTime.Now)
        {
            // 业务已过期但缓存尚未到期时主动清理，避免残留状态继续占用缓存。
            if (state is not null) await _cache.RemoveAsync(key);
            return new QrLoginStatusDto { Status = "expired" };
        }

        if (state.Status == "pending" || state.UserId is null)
        {
            return new QrLoginStatusDto { Status = "pending" };
        }

        // 先移除票据再签发令牌，保证同一二维码只能换取一次登录令牌，防止并发轮询重复登录。
        await _cache.RemoveAsync(key);
        var tokens = await _authService.LoginByScanAsync(state.UserId.Value, ip, userAgent, traceId);
        return new QrLoginStatusDto { Status = "confirmed", Tokens = tokens };
    }
}
