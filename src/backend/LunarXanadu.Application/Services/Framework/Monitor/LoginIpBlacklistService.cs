// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/Monitor/LoginIpBlacklistService.cs
// 主要职责：维护登录 IP 黑名单（sys_login_ip_blacklist）的查询、拉黑、取消拉黑与判定，
//           拉黑后同步强制下线该 IP 的全部在线会话，供登录中间件与在线用户管理页调用。
// ------------------------------------------------------------
using System.Net;
using Microsoft.Extensions.Logging;
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Framework.Monitor;

/// <summary>
/// 登录 IP 黑名单应用服务：统一校验并规范化 IPv4/IPv6 地址，提供黑名单增删查与登录拦截判定；
/// 拉黑时调用在线会话服务撤销该 IP 下所有在线会话并返回记录主键，取消拉黑物理删除记录以允许重新登录。
/// </summary>
public class LoginIpBlacklistService
{
    /// <summary>SqlSugar 数据库客户端，用于读写 sys_login_ip_blacklist 黑名单表。</summary>
    private readonly ISqlSugarClient _db;

    /// <summary>在线会话服务：拉黑 IP 时强制撤销该 IP 的现有在线会话。</summary>
    private readonly OnlineSessionService _onlineSessionService;

    /// <summary>结构化日志记录器：记录拉黑、取消拉黑操作及撤销会话数量。</summary>
    private readonly ILogger<LoginIpBlacklistService> _logger;

    /// <summary>
    /// 注入数据库客户端、在线会话服务与日志记录器，构造时不做数据库访问。
    /// </summary>
    public LoginIpBlacklistService(
        ISqlSugarClient db,
        OnlineSessionService onlineSessionService,
        ILogger<LoginIpBlacklistService> logger)
    {
        _db = db;
        _onlineSessionService = onlineSessionService;
        _logger = logger;
    }

    /// <summary>
    /// 把客户端 IP 文本规范化为统一比较格式：去空白与 IPv6 方括号/作用域、解析为 IPAddress、
    /// IPv4 映射 IPv6 还原为 IPv4、IPv6 回环统一为 127.0.0.1；无法解析时返回 null 表示非法 IP。
    /// </summary>
    /// <param name="raw">原始 IP 文本，可来自请求头、在线会话或管理员输入。</param>
    /// <returns>规范化 IP 字符串；无效输入返回 null。</returns>
    public static string? NormalizeIp(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var value = raw.Trim();
        if (value.Length >= 2 && value[0] == '[' && value[^1] == ']')
        {
            value = value[1..^1];
        }

        // 去掉 IPv6 作用域后缀（如 fe80::1%eth0），只保留纯地址参与比较。
        var scopeIndex = value.IndexOf('%');
        if (scopeIndex > 0)
        {
            value = value[..scopeIndex];
        }

        if (!IPAddress.TryParse(value, out var address))
        {
            return null;
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.Equals(IPAddress.IPv6Loopback))
        {
            return IPAddress.Loopback.ToString();
        }

        return address.ToString();
    }

    /// <summary>
    /// 判断指定 IP 是否在登录黑名单中；空值或无法解析的 IP 视为不在黑名单，避免非法输入造成误拦截。
    /// </summary>
    /// <param name="ip">待检查的客户端 IP。</param>
    /// <returns>在有效黑名单中返回 true，否则返回 false。</returns>
    public async Task<bool> IsBlacklistedAsync(string? ip)
    {
        var normalized = NormalizeIp(ip);
        if (normalized is null)
        {
            return false;
        }

        return await _db.Queryable<SysLoginIpBlacklist>()
            .AnyAsync(x => x.Ip == normalized && !x.IsDeleted);
    }

    /// <summary>
    /// 查询登录 IP 黑名单列表：支持按 IP、原因或操作人关键字模糊筛选，按拉黑时间与主键倒序返回最多 500 条。
    /// </summary>
    /// <param name="keyword">可选关键字，为空返回全部黑名单记录。</param>
    /// <returns>黑名单 DTO 列表。</returns>
    public async Task<List<IpBlacklistDto>> GetListAsync(string? keyword)
    {
        var kw = keyword?.Trim();
        var list = await _db.Queryable<SysLoginIpBlacklist>()
            .Where(x => !x.IsDeleted)
            .WhereIF(!string.IsNullOrWhiteSpace(kw), x =>
                x.Ip.Contains(kw!) ||
                (x.Reason != null && x.Reason.Contains(kw!)) ||
                x.CreateBy.Contains(kw!))
            .OrderBy(x => x.CreateTime, OrderByType.Desc)
            .OrderBy(x => x.Id, OrderByType.Desc)
            .Take(500)
            .ToListAsync();
        return list.Select(x => new IpBlacklistDto
        {
            Id = x.Id,
            Ip = x.Ip,
            Reason = x.Reason,
            CreateBy = x.CreateBy,
            CreateTime = x.CreateTime
        }).ToList();
    }

    /// <summary>
    /// 新增 IP 黑名单：校验 IP 格式并规范化，禁止拉黑当前操作终端所在 IP 防止管理员自锁；
    /// 校验不重复后写入黑名单，并强制下线该 IP 下所有在线会话（跨租户共享库会话一并撤销）。
    /// </summary>
    /// <param name="request">拉黑请求，包含待拉黑 IP 与可选原因。</param>
    /// <param name="currentIp">当前管理员请求的客户端 IP，用于防止拉黑自己导致无法操作。</param>
    /// <param name="operatorAccount">执行拉黑操作的管理员账号，写入创建人字段用于审计。</param>
    /// <returns>新创建的黑名单记录主键。</returns>
    public async Task<long> AddAsync(AddIpBlacklistRequest request, string? currentIp, string operatorAccount)
    {
        var normalizedIp = NormalizeIp(request.Ip)
            ?? throw new BusinessException("IP 地址格式不正确");
        var normalizedCurrentIp = NormalizeIp(currentIp);
        if (normalizedCurrentIp is not null && string.Equals(normalizedIp, normalizedCurrentIp, StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessException("不能拉黑当前操作终端所在 IP，请换用其他终端操作");
        }

        var reason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim();
        if (reason is not null && reason.Length > 256)
        {
            reason = reason[..256];
        }

        var existing = await _db.Queryable<SysLoginIpBlacklist>()
            .Where(x => x.Ip == normalizedIp)
            .FirstAsync();
        if (existing is not null)
        {
            if (!existing.IsDeleted)
            {
                throw new BusinessException("该 IP 已在黑名单中");
            }

            // 历史软删除记录先物理清理，避免唯一索引冲突后重新插入有效黑名单。
            await _db.Deleteable<SysLoginIpBlacklist>().Where(x => x.Id == existing.Id).ExecuteCommandAsync();
        }

        var entity = new SysLoginIpBlacklist
        {
            Ip = normalizedIp,
            Reason = reason,
            CreateBy = operatorAccount,
            CreateTime = DateTime.Now,
            IsDeleted = false
        };
        var id = await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
        // 拉黑后立即强制下线该 IP 现有会话，防止已登录会话继续访问；返回下线数量用于日志排查。
        var revokedSessions = await _onlineSessionService.RevokeSessionsByIpAsync(normalizedIp, "该 IP 已被管理员加入登录黑名单");
        _logger.LogInformation(
            "登录 IP 拉黑成功 Ip={Ip} Operator={Operator} RevokedSessions={Count}",
            normalizedIp, operatorAccount, revokedSessions);
        return id;
    }

    /// <summary>
    /// 取消 IP 黑名单：规范化并校验 IP，物理删除对应黑名单记录；记录不存在时抛出 404 业务异常。
    /// </summary>
    /// <param name="ip">待取消拉黑的 IP 地址。</param>
    /// <param name="operatorAccount">执行取消拉黑操作的管理员账号，用于审计日志。</param>
    public async Task RemoveAsync(string ip, string operatorAccount)
    {
        var normalizedIp = NormalizeIp(ip)
            ?? throw new BusinessException("IP 地址格式不正确");
        var affected = await _db.Deleteable<SysLoginIpBlacklist>()
            .Where(x => x.Ip == normalizedIp && !x.IsDeleted)
            .ExecuteCommandAsync();
        if (affected == 0)
        {
            throw new BusinessException("该 IP 不在黑名单中", 404);
        }

        _logger.LogInformation("取消登录 IP 拉黑成功 Ip={Ip} Operator={Operator}", normalizedIp, operatorAccount);
    }
}
