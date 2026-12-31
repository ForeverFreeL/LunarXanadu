// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/Monitor/OnlineSessionService.cs
// 主要职责：负责在线登录会话的登记、续期、有效性校验、分页查询与过期清理，
//           以及管理员强制下线单个会话、撤销用户全部会话；撤销时会写入访问令牌撤销标记、
//           作废刷新令牌、删除会话记录，并按需通过实时通道推送强制下线通知。
// ------------------------------------------------------------
using Microsoft.Extensions.Logging;
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;
using CacheService = LunarXanadu.Core.Abstractions.ICacheService;

namespace LunarXanadu.Application.Services.Framework.Monitor;

/// <summary>
/// 在线会话应用服务：维护 sys_online_session 中的活跃登录会话，支持登录/刷新时登记与续期、
/// 访问令牌会话有效性校验、在线会话分页查询（自动清理过期记录）、管理员强制下线单个会话
/// 以及按用户批量撤销全部会话。撤销流程会写入带 TTL 的缓存撤销标记使访问令牌立即失效，
/// 作废对应刷新令牌、删除会话记录，并可经由实时通知器向客户端推送强制下线消息。
/// </summary>
public class OnlineSessionService
{
    /// <summary>缓存中会话撤销标记的键前缀，完整键格式为 online:revoked:{sessionId}。</summary>
    private const string RevokedKeyPrefix = "online:revoked:";

    /// <summary>SqlSugar 数据库客户端，用于读写在线会话与刷新令牌记录。</summary>
    private readonly ISqlSugarClient _db;

    /// <summary>缓存服务，用于保存短期有效的会话撤销标记，供访问令牌鉴权快速判断。</summary>
    private readonly CacheService _cache;

    /// <summary>实时通知抽象，用于在强制下线等场景向在线客户端推送通知。</summary>
    private readonly IRealtimeNotifier _notifier;

    /// <summary>JWT 配置，其中 AccessTokenMinutes 决定撤销标记缓存需要保留多久。</summary>
    private readonly JwtSettings _jwtSettings;

    /// <summary>日志记录器，用于输出强制下线等安全审计日志。</summary>
    private readonly ILogger<OnlineSessionService> _logger;

    /// <summary>IP 归属地解析服务，用于在线会话列表补全登录 IP 的地理位置。</summary>
    private readonly IpLocationService _ipLocationService;

    /// <summary>安全策略配置，读取 Online.IdleMinutes 用于根据最近活跃时间判定当前在线/离线。</summary>
    private readonly SecuritySettings _securitySettings;

    /// <summary>
    /// 注入数据库、缓存、实时通知、JWT 配置、日志器、IP 归属地解析服务与安全策略配置；
    /// 依赖用于会话持久化、撤销标记缓存、实时下线推送、在线列表展示以及在线状态活跃窗口判定。
    /// </summary>
    public OnlineSessionService(
        ISqlSugarClient db,
        CacheService cache,
        IRealtimeNotifier notifier,
        JwtSettings jwtSettings,
        ILogger<OnlineSessionService> logger,
        IpLocationService ipLocationService,
        SecuritySettings securitySettings)
    {
        _db = db;
        _cache = cache;
        _notifier = notifier;
        _jwtSettings = jwtSettings;
        _logger = logger;
        _ipLocationService = ipLocationService;
        _securitySettings = securitySettings;
    }

    /// <summary>
    /// 当前在线判定的活跃时间窗口（分钟）：读取 Security:Online:IdleMinutes，最小按 1 分钟处理，
    /// 最近活跃时间早于现在减去该窗口的会话会被判定为离线。
    /// </summary>
    private int OnlineIdleMinutes => Math.Max(1, _securitySettings.Online.IdleMinutes);

    /// <summary>
    /// 计算当前时刻的在线活跃截止时间：LastActiveTime 晚于该时间且会话未过期才视为当前在线。
    /// </summary>
    private DateTime GetOnlineCutoff(DateTime now) => now.AddMinutes(-OnlineIdleMinutes);

    /// <summary>
    /// 生成指定会话在缓存中的撤销标记键，用于标识该会话签发的访问令牌已被强制失效。
    /// </summary>
    /// <param name="sessionId">会话唯一标识。</param>
    /// <returns>带统一前缀的缓存键。</returns>
    private static string RevokedKey(string sessionId) => RevokedKeyPrefix + sessionId;

    /// <summary>
    /// 撤销标记的缓存有效期：覆盖一个完整访问令牌有效期并额外保留 5 分钟缓冲，
    /// 保证访问令牌在自然过期前撤销标记不会提前失效。
    /// </summary>
    private TimeSpan RevokedTtl => TimeSpan.FromMinutes(Math.Max(1, _jwtSettings.AccessTokenMinutes) + 5);

    /// <summary>
    /// 判断指定会话是否已被撤销：仅查询缓存中是否存在对应撤销标记，不访问数据库，
    /// 供鉴权链路快速拒绝已被强制下线的访问令牌。
    /// </summary>
    /// <param name="sessionId">待检查的会话标识。</param>
    /// <returns>存在撤销标记时返回 true，否则返回 false。</returns>
    public Task<bool> IsRevokedAsync(string sessionId)
        => _cache.ExistsAsync(RevokedKey(sessionId));

    /// <summary>
    /// 校验访问令牌对应的会话是否仍然有效并刷新最近活跃时间：会话标识为空直接判定无效；
    /// 若缓存中存在撤销标记返回 false；否则要求 sys_online_session 中存在同 SessionId
    /// 且 ExpiresAt 晚于当前时间的会话记录（未撤销、未删除且未过期）。
    /// 校验通过后若最近活跃时间距今超过 30 秒则节流更新 LastActiveTime，作为在线状态心跳依据，
    /// 避免每个请求都写库同时保证活跃用户持续被判定为当前在线。
    /// </summary>
    /// <param name="sessionId">访问令牌携带的会话标识。</param>
    /// <returns>会话仍有效时返回 true，否则返回 false。</returns>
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
        var currentTenantId = TenantContext.CurrentTenantId;
        var session = await _db.Queryable<SysOnlineSession>()
            .Where(x => x.SessionId == sessionId && x.ExpiresAt > now && x.TenantId == currentTenantId)
            .Select(x => new { x.Id, x.LastActiveTime })
            .FirstAsync();
        if (session is null)
        {
            return false;
        }

        // 节流刷新活跃时间：同一会话 30 秒内多个并发请求只落库一次，减少写库压力。
        if (now - session.LastActiveTime >= TimeSpan.FromSeconds(30))
        {
            await _db.Updateable<SysOnlineSession>()
                .SetColumns(x => new SysOnlineSession { LastActiveTime = now })
                .Where(x => x.Id == session.Id)
                .ExecuteCommandAsync();
        }
        return true;
    }

    /// <summary>
    /// 登录或刷新令牌成功后登记或续期在线会话：createNew 为 false 时按 SessionId 更新已有会话的
    /// 刷新令牌哈希、最近活跃时间与过期时间，若更新影响 0 行说明会话已被撤销或清理，则抛出 401 禁止复活；
    /// createNew 为 true 时先撤销当前租户下同一用户在同一 IP 与 User-Agent 设备上的旧会话，再插入新的在线会话记录，
    /// 并对 IP 与 UserAgent 做长度截断，保证同设备重复登录只保留最新一条“当前在线”会话。
    /// </summary>
    /// <param name="user">会话所属用户，用于写入账号与显示名称。</param>
    /// <param name="sessionId">新签发或待续期的会话标识。</param>
    /// <param name="refreshTokenHash">本次签发刷新令牌的哈希值。</param>
    /// <param name="createNew">true 表示首次登录需新建会话，false 表示刷新令牌时续期已有会话。</param>
    /// <param name="ip">客户端 IP，可为空并截断到列长度上限。</param>
    /// <param name="userAgent">客户端 User-Agent，可为空并截断到列长度上限。</param>
    /// <param name="now">当前时间，作为最近活跃时间与新建会话的登录时间。</param>
    /// <param name="expiresAt">续期后的会话过期时间。</param>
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
        var currentTenantId = TenantContext.CurrentTenantId;
        if (!createNew)
        {
            // 续期已有会话：仅更新令牌哈希、最近活跃时间和过期时间，不改变登录时间与用户信息。
            var affected = await _db.Updateable<SysOnlineSession>()
                .SetColumns(x => new SysOnlineSession
                {
                    RefreshTokenHash = refreshTokenHash,
                    LastActiveTime = now,
                    ExpiresAt = expiresAt
                })
                .Where(x => x.SessionId == sessionId && x.TenantId == currentTenantId)
                .ExecuteCommandAsync();
            if (affected > 0)
            {
                return;
            }

            // 会话已被撤销或清理时禁止“复活”，必须重新登录。
            throw new BusinessException("登录已失效，请重新登录", 401);
        }

        // 首次登录创建在线会话：先撤销同一用户在同一 IP 与 User-Agent 设备上的旧会话，
        // 防止重复登录产生多条完全相同的“当前在线”记录，并让旧设备的访问令牌与刷新令牌立即失效。
        // IP 先规范化为统一文本（IPv4 映射地址还原、IPv6 压缩形式统一），便于黑名单与同设备去重精确匹配。
        var normalizedIp = Truncate(LoginIpBlacklistService.NormalizeIp(ip) ?? ip, 64) ?? string.Empty;
        var normalizedUserAgent = Truncate(userAgent, 512) ?? string.Empty;
        var existingSessions = await _db.Queryable<SysOnlineSession>()
            .Where(x => x.UserId == user.Id && x.TenantId == currentTenantId)
            .ToListAsync();
        foreach (var oldSession in existingSessions.Where(x =>
                     string.Equals((LoginIpBlacklistService.NormalizeIp(x.Ip) ?? (x.Ip ?? string.Empty).Trim()), normalizedIp.Trim(), StringComparison.OrdinalIgnoreCase)
                     && string.Equals((x.UserAgent ?? string.Empty).Trim(), normalizedUserAgent.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            await RevokeSessionAsync(oldSession, "账号已在同一设备重新登录", notify: false);
        }

        // IP 与 UserAgent 按数据库列长度截断，避免超长请求头导致写入失败；空 IP 仍保存为 null。
        await _db.Insertable(new SysOnlineSession
        {
            SessionId = sessionId,
            TenantId = currentTenantId,
            UserId = user.Id,
            Account = user.Account,
            UserName = user.Name,
            Ip = normalizedIp.Length == 0 ? null : normalizedIp,
            UserAgent = Truncate(userAgent, 512),
            LoginTime = now,
            LastActiveTime = now,
            ExpiresAt = expiresAt,
            RefreshTokenHash = refreshTokenHash
        }).ExecuteCommandAsync();
    }

    /// <summary>
    /// 分页查询在线会话：按 Status 过滤实时在线状态——1 仅返回当前在线（ExpiresAt 大于当前时间且
    /// LastActiveTime 晚于活跃截止时间 = 当前时间减 Online.IdleMinutes），0 返回离线（会话已过期或超过活跃窗口），
    /// -1 返回全部会话；再按关键字（账号、用户名、IP、UserAgent）过滤，按登录时间与主键倒序分页，
    /// 并批量解析当前页 IP 归属地、为每条记录计算实时状态 Status 回填到 DTO。
    /// 离线会话记录保留用于筛选查看，由清理任务负责过期数据清理，不在查询时物理删除。
    /// </summary>
    /// <param name="query">在线会话分页、关键字与在线状态筛选条件。</param>
    /// <returns>当前页会话 DTO 列表及总条数。</returns>
    public async Task<PageResult<OnlineSessionDto>> GetPageAsync(OnlineQuery query)
    {
        var now = DateTime.Now;
        var cutoff = GetOnlineCutoff(now);
        var keyword = query.Keyword?.Trim();
        var currentTenantId = TenantContext.CurrentTenantId;
        RefAsync<int> total = 0;
        var list = await _db.Queryable<SysOnlineSession>()
            .Where(x => x.TenantId == currentTenantId)
            .WhereIF(query.Status == 1, x => x.ExpiresAt > now && x.LastActiveTime > cutoff)
            .WhereIF(query.Status == 0, x => x.ExpiresAt <= now || x.LastActiveTime <= cutoff)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x =>
                x.Account.Contains(keyword!) ||
                x.UserName.Contains(keyword!) ||
                (x.Ip != null && x.Ip.Contains(keyword!)) ||
                (x.UserAgent != null && x.UserAgent.Contains(keyword!)))
            .OrderBy(x => x.LoginTime, OrderByType.Desc)
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);

        // 批量解析当前页 IP 归属地，查询时一并展示在线用户来源地区。
        var ipLocations = await _ipLocationService.ResolveManyAsync(list.Select(x => x.Ip));
        // 查询有效黑名单 IP 集合并规范化，用于给当前页会话回填是否已拉黑标记。
        var blacklistedIps = (await _db.Queryable<SysLoginIpBlacklist>()
                .Where(x => !x.IsDeleted)
                .Select(x => x.Ip)
                .ToListAsync())
            .Select(LoginIpBlacklistService.NormalizeIp)
            .Where(x => x is not null)
            .Select(x => x!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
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
                ExpiresAt = x.ExpiresAt,
                Status = x.ExpiresAt > now && x.LastActiveTime > cutoff ? 1 : 0,
                IsBlacklisted = x.Ip is not null && blacklistedIps.Contains(LoginIpBlacklistService.NormalizeIp(x.Ip) ?? string.Empty)
            }).ToList(),
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

    /// <summary>
    /// 管理员强制下线指定在线会话：校验 sessionId 非空，先清理已过期会话，再按 SessionId 查找目标会话；
    /// 会话不存在或已过期时抛出 404 业务异常；命中后执行统一撤销流程（写撤销标记、作废刷新令牌、
    /// 删除会话并推送强制下线通知），并输出包含操作人与目标账号的强制下线审计日志。
    /// </summary>
    /// <param name="sessionId">要强制下线的会话标识。</param>
    /// <param name="operatorAccount">执行强制下线操作的管理员账号，用于审计日志。</param>
    public async Task ForceLogoutAsync(string sessionId, string operatorAccount)
    {
        if (string.IsNullOrWhiteSpace(sessionId))
        {
            throw new BusinessException("会话标识不能为空");
        }

        var now = DateTime.Now;
        var currentTenantId = TenantContext.CurrentTenantId;
        // 先清理当前租户的已过期会话，避免把实际已失效的会话当作有效会话处理。
        await _db.Deleteable<SysOnlineSession>()
            .Where(x => x.ExpiresAt <= now && x.TenantId == currentTenantId)
            .ExecuteCommandAsync();

        var session = await _db.Queryable<SysOnlineSession>()
            .Where(x => x.SessionId == sessionId && x.TenantId == currentTenantId)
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

    /// <summary>
    /// 撤销指定用户的全部在线会话：查询该用户在 sys_online_session 中的所有会话并逐一执行撤销流程
    /// （写访问令牌撤销标记、作废对应刷新令牌、删除会话，并按需推送强制下线通知），
    /// 用于用户主动登出、修改密码或账号安全事件处置。
    /// </summary>
    /// <param name="userId">要撤销会话的用户主键。</param>
    /// <param name="reason">展示给被下线用户的原因说明，可为空。</param>
    /// <param name="notify">是否通过实时通知器向各会话推送强制下线事件。</param>
    public async Task RevokeUserSessionsAsync(long userId, string? reason, bool notify)
    {
        var currentTenantId = TenantContext.CurrentTenantId;
        var sessions = await _db.Queryable<SysOnlineSession>()
            .Where(x => x.UserId == userId && x.TenantId == currentTenantId)
            .ToListAsync();
        foreach (var session in sessions)
        {
            await RevokeSessionAsync(session, reason, notify);
        }
    }

    /// <summary>
    /// 撤销指定 IP 的全部在线会话（含共享库下不同租户的会话）：按规范化 IP 匹配在线会话并逐一执行撤销流程，
    /// 写入访问令牌撤销标记、作废对应刷新令牌、删除会话记录并推送强制下线通知；用于 IP 拉黑时立即踢出已有会话。
    /// </summary>
    /// <param name="ip">已规范化的客户端 IP 文本。</param>
    /// <param name="reason">展示给被下线用户的原因说明，可为空。</param>
    /// <returns>实际撤销的在线会话数量。</returns>
    public async Task<int> RevokeSessionsByIpAsync(string ip, string? reason)
    {
        var normalizedIp = LoginIpBlacklistService.NormalizeIp(ip);
        if (normalizedIp is null)
        {
            return 0;
        }

        // 在线会话表不参与租户全局过滤，这里读取全部会话后按规范化 IP 精确匹配，保证跨租户共享库会话也能被撤销。
        var sessions = await _db.Queryable<SysOnlineSession>()
            .Where(x => x.Ip != null)
            .ToListAsync();
        var matched = sessions
            .Where(x => string.Equals(LoginIpBlacklistService.NormalizeIp(x.Ip), normalizedIp, StringComparison.OrdinalIgnoreCase))
            .ToList();
        foreach (var session in matched)
        {
            await RevokeSessionAsync(session, reason, true);
        }

        return matched.Count;
    }

    /// <summary>
    /// 执行单个会话的撤销流程：先在缓存写入带 TTL 的撤销标记，使该会话已签发的 Access Token 立即失效；
    /// 再将对应 RefreshTokenHash 的刷新令牌标记为已撤销并记录撤销时间；随后删除在线会话记录；
    /// 当 notify 为 true 时通过实时通知器向该会话推送强制下线消息。
    /// 该私有方法不校验会话是否存在，由调用方保证传入有效会话实体。
    /// </summary>
    /// <param name="session">待撤销的在线会话实体。</param>
    /// <param name="reason">推送或展示给用户的撤销原因，可为空。</param>
    /// <param name="notify">是否推送实时强制下线通知。</param>
    private async Task RevokeSessionAsync(SysOnlineSession session, string? reason, bool notify)
    {
        var now = DateTime.Now;
        // 先写入撤销标记，确保后续携带该会话的 Access Token 立即失效。
        await _cache.SetAsync(RevokedKey(session.SessionId), true, RevokedTtl);

        // 同步作废刷新令牌，防止客户端使用旧 RefreshToken 重新换取新的访问令牌。
        await _db.Updateable<SysRefreshToken>()
            .SetColumns(x => new SysRefreshToken { IsRevoked = true, RevokedAt = now })
            .Where(x => x.TokenHash == session.RefreshTokenHash && !x.IsRevoked)
            .ExecuteCommandAsync();

        // 删除在线会话记录，使其不再出现在在线列表，并阻止刷新流程对该会话续期。
        await _db.Deleteable<SysOnlineSession>()
            .Where(x => x.SessionId == session.SessionId)
            .ExecuteCommandAsync();

        // 需要实时感知时通知在线客户端下线，便于前端立即清理登录态并跳转登录页。
        if (notify)
        {
            await _notifier.ForceLogoutAsync(session.SessionId, reason);
        }
    }

    /// <summary>
    /// 按最大长度截断字符串：空值原样返回，未超长返回原值，超长时截取前 maxLength 个字符，
    /// 用于将客户端 IP 与 UserAgent 限制在数据库列长度内。
    /// </summary>
    /// <param name="value">待截断的原始字符串。</param>
    /// <param name="maxLength">允许保留的最大字符数。</param>
    /// <returns>截断后的字符串或原空值。</returns>
    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        return value.Length <= maxLength ? value : value[..maxLength];
    }
}
