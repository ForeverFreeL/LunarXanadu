// ------------------------------------------------------------
// 在线用户监控控制器：提供当前有效在线会话的分页查询与按会话标识强制下线接口（路由 api/system/online）。
// 会话数据来自 SysOnlineSession，查询前会清理已过期记录并补充 IP 归属地；
// 强制下线会同步撤销 Access Token 与 Refresh Token、删除会话并推送实时下线通知。
// ------------------------------------------------------------
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Common;
using LunarXanadu.Api.Filters;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers.Framework.Monitor;

/// <summary>
/// 在线用户监控模块的 HTTP 入口，面向系统管理员提供在线会话查看和强制下线能力。
/// 查询接口按关键字过滤未过期会话并返回登录时间、最近活跃时间、过期时间与 IP 归属地；
/// 强制下线接口使指定会话的访问令牌立即失效并解除刷新令牌，所有接口均需登录及对应监控权限。
/// </summary>
[ApiController]
[Route("api/system/online")]
[Authorize]
public class OnlineController : ControllerBase
{
    /// <summary>
    /// 在线会话应用服务：负责清理过期会话、分页检索有效会话并解析 IP 归属地，
    /// 以及在强制下线时写入会话撤销缓存、撤销关联 Refresh Token、删除会话记录并推送强制下线通知。
    /// </summary>
    private readonly OnlineSessionService _onlineSessionService;

    /// <summary>
    /// 当前登录用户上下文：提供执行强制下线的管理员账号，用于服务层记录审计日志。
    /// </summary>
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 登录 IP 黑名单服务：负责黑名单查询、拉黑与取消拉黑，并在拉黑时强制下线该 IP 的现有会话。
    /// </summary>
    private readonly LoginIpBlacklistService _blacklistService;

    /// <summary>
    /// 注入在线会话服务、当前登录用户上下文与登录 IP 黑名单服务。
    /// </summary>
    /// <param name="onlineSessionService">在线会话应用服务，负责会话查询、撤销与实时通知。</param>
    /// <param name="currentUser">当前请求的登录用户信息，用于获取管理员操作账号。</param>
    /// <param name="blacklistService">登录 IP 黑名单服务，负责拉黑、取消拉黑与列表查询。</param>
    public OnlineController(
        OnlineSessionService onlineSessionService,
        ICurrentUser currentUser,
        LoginIpBlacklistService blacklistService)
    {
        _onlineSessionService = onlineSessionService;
        _currentUser = currentUser;
        _blacklistService = blacklistService;
    }

    /// <summary>
    /// 分页查询在线会话：query.Status 支持 1=当前在线（默认，仅返回未过期且最近活跃时间在
    /// Security:Online:IdleMinutes 窗口内的会话）、0=离线（会话过期或超过活跃窗口无心跳）、-1=全部。
    /// Keyword 可模糊匹配账号、用户名、IP 或 UserAgent；结果按登录时间倒序分页返回，
    /// 同时为每条会话补充 IP 归属地与实时在线状态。
    /// </summary>
    /// <param name="query">分页、关键字与在线状态筛选条件。</param>
    /// <returns>会话 DTO 分页结果。</returns>
    [HttpGet]
    [Permission(PermissionCodes.Online.List)]
    public async Task<ApiResult<PageResult<OnlineSessionDto>>> GetPage([FromQuery] OnlineQuery query)
        => ApiResult<PageResult<OnlineSessionDto>>.Ok(await _onlineSessionService.GetPageAsync(query));

    /// <summary>
    /// 按会话标识强制下线指定在线用户。
    /// 服务层会校验会话存在并写入撤销标记，使该会话的 Access Token 立即失效，同时撤销对应 Refresh Token、
    /// 删除在线会话记录，并通过 SignalR 向客户端推送“被管理员强制下线”的原因；操作管理员账号会写入日志。
    /// </summary>
    /// <param name="sessionId">待强制下线的在线会话标识。</param>
    /// <returns>不带业务数据的成功响应。</returns>
    [HttpDelete("{sessionId}")]
    [Permission(PermissionCodes.Online.ForceLogout)]
    [OperationLog("在线用户", "强制下线")]
    public async Task<ApiResult<object?>> ForceLogout(string sessionId)
    {
        await _onlineSessionService.ForceLogoutAsync(sessionId, _currentUser.Account);
        return ApiResult.Ok(null, "强制下线成功");
    }

    /// <summary>
    /// 查询登录 IP 黑名单列表，支持按 IP、拉黑原因或操作人关键字模糊过滤，按拉黑时间倒序返回（最多 500 条）。
    /// 供在线用户页“IP 黑名单”弹窗展示与取消拉黑操作；要求具备在线用户列表查看权限。
    /// </summary>
    /// <param name="keyword">可选关键字筛选条件。</param>
    /// <returns>黑名单记录列表。</returns>
    [HttpGet("blacklist")]
    [Permission(PermissionCodes.Online.List)]
    public async Task<ApiResult<List<IpBlacklistDto>>> GetBlacklist([FromQuery] string? keyword)
        => ApiResult<List<IpBlacklistDto>>.Ok(await _blacklistService.GetListAsync(keyword));

    /// <summary>
    /// 拉黑指定 IP：校验 IP 格式并禁止拉黑当前操作终端 IP，写入黑名单记录后立即强制下线该 IP 的所有在线会话；
    /// 拉黑后该 IP 在账号登录、LDAP/OAuth/微信/扫码登录及刷新令牌入口均会被拒绝访问。
    /// 成功写入“在线用户/拉黑 IP”操作日志并返回新记录主键。
    /// </summary>
    /// <param name="request">包含待拉黑 IP 与可选原因。</param>
    /// <returns>新创建的黑名单记录主键。</returns>
    [HttpPost("blacklist")]
    [Permission(PermissionCodes.Online.Blacklist)]
    [OperationLog("在线用户", "拉黑IP")]
    public async Task<ApiResult<long>> AddBlacklist([FromBody] AddIpBlacklistRequest request)
        => ApiResult<long>.Ok(
            await _blacklistService.AddAsync(request, HttpContext.GetClientIp(), _currentUser.Account),
            "拉黑成功");

    /// <summary>
    /// 取消拉黑指定 IP：通过查询参数传入待解除的 IP，物理删除黑名单记录后该 IP 可重新登录；
    /// 记录不存在时返回 404 业务异常，成功写入“在线用户/取消拉黑IP”操作日志。
    /// </summary>
    /// <param name="ip">待取消拉黑的 IP 地址。</param>
    /// <returns>不带业务数据的成功响应。</returns>
    [HttpDelete("blacklist")]
    [Permission(PermissionCodes.Online.Blacklist)]
    [OperationLog("在线用户", "取消拉黑IP")]
    public async Task<ApiResult<object?>> RemoveBlacklist([FromQuery] string ip)
    {
        await _blacklistService.RemoveAsync(ip, _currentUser.Account);
        return ApiResult.Ok(null, "已取消拉黑");
    }
}
