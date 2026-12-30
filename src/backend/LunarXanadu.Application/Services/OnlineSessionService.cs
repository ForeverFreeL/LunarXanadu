// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/OnlineSessionService.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using Microsoft.Extensions.Logging;
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;
using CacheService = LunarXanadu.Core.Abstractions.ICacheService;

namespace LunarXanadu.Application.Services;

/// <summary>
/// OnlineSessionService：应用服务/处理器（src/backend/LunarXanadu.Application/Services/OnlineSessionService.cs）
/// </summary>
public class OnlineSessionService
{
    private const string RevokedKeyPrefix = "online:revoked:";
    private readonly ISqlSugarClient _db;
    private readonly CacheService _cache;
    private readonly IRealtimeNotifier _notifier;
    private readonly JwtSettings _jwtSettings;
    private readonly ILogger<OnlineSessionService> _logger;
    private readonly IpLocationService _ipLocationService;

    /// <summary>
    /// 构造函数：初始化 OnlineSessionService 实例及其依赖
    /// </summary>
    public OnlineSessionService(
        ISqlSugarClient db,
        CacheService cache,
        IRealtimeNotifier notifier,
        JwtSettings jwtSettings,
        ILogger<OnlineSessionService> logger,
        IpLocationService ipLocationService)
    {
        _db = db;
        _cache = cache;
        _notifier = notifier;
        _jwtSettings = jwtSettings;
        _logger = logger;
        _ipLocationService = ipLocationService;
    }

    /// <summary>
    /// Revoked 密钥（OnlineSessionService.RevokedKey）
    /// </summary>
    private static string RevokedKey(string sessionId) => RevokedKeyPrefix + sessionId;

    private TimeSpan RevokedTtl => TimeSpan.FromMinutes(Math.Max(1, _jwtSettings.AccessTokenMinutes) + 5);

    /// <summary>
    /// 处理 IsRevokedAsync 相关业务逻辑（OnlineSessionService.IsRevokedAsync）
    /// </summary>
    public Task<bool> IsRevokedAsync(string sessionId)
        => _cache.ExistsAsync(RevokedKey(sessionId));

    /// <summary>校验访问令牌对应的会话仍然有效（未撤销、未删除且未过期）。</summary>
    public async Task<bool> IsSessionActiveAsync(string? sessionId)
    {
        if (string.IsNullOrWhiteSpace(sessionId))
        {
            return false;
        }

        if (await _cache.ExistsAsync(RevokedKey(sessionId)))
        {
            return false;
        }

        var now = DateTime.Now;
        return await _db.Queryable<SysOnlineSession>()
            .AnyAsync(x => x.SessionId == sessionId && x.ExpiresAt > now);
    }

    /// <summary>登录或刷新成功后登记/续期在线会话。</summary>
    public async Task SaveIssuedSessionAsync(
        SysUser user,
        string sessionId,
        string refreshTokenHash,
        bool createNew,
        string? ip,
        string? userAgent,
        DateTime now,
        DateTime expiresAt)
    {
        if (!createNew)
        {
            var affected = await _db.Updateable<SysOnlineSession>()
                .SetColumns(x => new SysOnlineSession
                {
                    RefreshTokenHash = refreshTokenHash,
                    LastActiveTime = now,
                    ExpiresAt = expiresAt
                })
                .Where(x => x.SessionId == sessionId)
                .ExecuteCommandAsync();
            if (affected > 0)
            {
                return;
            }

            // 会话已被撤销或清理时禁止“复活”，必须重新登录。
            throw new BusinessException("登录已失效，请重新登录", 401);
        }

        await _db.Insertable(new SysOnlineSession
        {
            SessionId = sessionId,
            UserId = user.Id,
            Account = user.Account,
            UserName = user.Name,
            Ip = Truncate(ip, 64),
            UserAgent = Truncate(userAgent, 512),
            LoginTime = now,
            LastActiveTime = now,
            ExpiresAt = expiresAt,
            RefreshTokenHash = refreshTokenHash
        }).ExecuteCommandAsync();
    }

    /// <summary>
    /// 分页查询（OnlineSessionService.GetPageAsync）
    /// </summary>
    public async Task<PageResult<OnlineSessionDto>> GetPageAsync(OnlineQuery query)
    {
        var now = DateTime.Now;
        await _db.Deleteable<SysOnlineSession>()
            .Where(x => x.ExpiresAt <= now)
            .ExecuteCommandAsync();

        var keyword = query.Keyword?.Trim();
        RefAsync<int> total = 0;
        var list = await _db.Queryable<SysOnlineSession>()
            .Where(x => x.ExpiresAt > now)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x =>
                x.Account.Contains(keyword!) ||
                x.UserName.Contains(keyword!) ||
                (x.Ip != null && x.Ip.Contains(keyword!)) ||
                (x.UserAgent != null && x.UserAgent.Contains(keyword!)))
            .OrderBy(x => x.LoginTime, OrderByType.Desc)
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);

        var ipLocations = await _ipLocationService.ResolveManyAsync(list.Select(x => x.Ip));
        return new PageResult<OnlineSessionDto>
        {
            Items = list.Select(x => new OnlineSessionDto
            {
                SessionId = x.SessionId,
                UserId = x.UserId,
                Account = x.Account,
                UserName = x.UserName,
                Ip = x.Ip,
                IpLocation = x.Ip is not null && ipLocations.TryGetValue(x.Ip.Trim(), out var location)
                    ? location.Location
                    : null,
                UserAgent = x.UserAgent,
                LoginTime = x.LoginTime,
                LastActiveTime = x.LastActiveTime,
                ExpiresAt = x.ExpiresAt
            }).ToList(),
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

    /// <summary>
    /// Force 退出登录（OnlineSessionService.ForceLogoutAsync）
    /// </summary>
    public async Task ForceLogoutAsync(string sessionId, string operatorAccount)
    {
        if (string.IsNullOrWhiteSpace(sessionId))
        {
            throw new BusinessException("会话标识不能为空");
        }

        var now = DateTime.Now;
        await _db.Deleteable<SysOnlineSession>()
            .Where(x => x.ExpiresAt <= now)
            .ExecuteCommandAsync();

        var session = await _db.Queryable<SysOnlineSession>()
            .Where(x => x.SessionId == sessionId)
            .FirstAsync();
        if (session is null)
        {
            throw new BusinessException("会话不存在或已下线", 404);
        }

        await RevokeSessionAsync(session, "您已被管理员强制下线，请重新登录", notify: true);
        _logger.LogInformation(
            "强制下线成功 Operator={Operator} SessionId={SessionId} UserId={UserId} Account={Account}",
            operatorAccount, session.SessionId, session.UserId, session.Account);
    }

    /// <summary>撤销指定用户的全部在线会话（登出、修改密码或账号安全事件使用）。</summary>
    public async Task RevokeUserSessionsAsync(long userId, string? reason, bool notify)
    {
        var sessions = await _db.Queryable<SysOnlineSession>()
            .Where(x => x.UserId == userId)
            .ToListAsync();
        foreach (var session in sessions)
        {
            await RevokeSessionAsync(session, reason, notify);
        }
    }

    /// <summary>
    /// 撤销 Session（OnlineSessionService.RevokeSessionAsync）
    /// </summary>
    private async Task RevokeSessionAsync(SysOnlineSession session, string? reason, bool notify)
    {
        var now = DateTime.Now;
        // 先写入撤销标记，确保后续携带该会话的 Access Token 立即失效。
        await _cache.SetAsync(RevokedKey(session.SessionId), true, RevokedTtl);

        await _db.Updateable<SysRefreshToken>()
            .SetColumns(x => new SysRefreshToken { IsRevoked = true, RevokedAt = now })
            .Where(x => x.TokenHash == session.RefreshTokenHash && !x.IsRevoked)
            .ExecuteCommandAsync();

        await _db.Deleteable<SysOnlineSession>()
            .Where(x => x.SessionId == session.SessionId)
            .ExecuteCommandAsync();

        if (notify)
        {
            await _notifier.ForceLogoutAsync(session.SessionId, reason);
        }
    }

    /// <summary>
    /// 处理 Truncate 相关业务逻辑（OnlineSessionService.Truncate）
    /// </summary>
    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        return value.Length <= maxLength ? value : value[..maxLength];
    }
}
