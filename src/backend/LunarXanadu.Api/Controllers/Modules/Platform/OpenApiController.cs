// ------------------------------------------------------------
// 开放平台接口控制器：面向第三方集成提供匿名访问的连通性自检、租户数据概览与最新公告摘要接口（路由 api/open）。
// 该路由由 ApiKeyAuthMiddleware 统一拦截，校验 X-Api-Key、X-Timestamp、X-Nonce 与 HMAC-SHA256 签名并绑定租户上下文；
// 控制器本身标记 AllowAnonymous，通过 ISqlSugarClient 读取当前租户下的用户、角色、在线会话和已发布公告数据。
// ------------------------------------------------------------
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Api.Controllers.Modules.Platform;

/// <summary>
/// 开放平台 API 控制器，为已通过 API Key 签名鉴权的第三方系统提供只读数据接口。
/// 接口不经过常规 JWT 登录，由 ApiKeyAuthMiddleware 完成签名、时间窗口、Nonce 防重放和租户绑定校验，
/// 提供连通性检查（Ping）、当前租户核心数量统计（Summary）及最近已发布公告列表（Notices）。
/// </summary>
[ApiController]
[Route("api/open")]
[AllowAnonymous]
public class OpenApiController : ControllerBase
{
    /// <summary>
    /// SqlSugar 数据库客户端：直接执行只读查询，统计数据概览所需的用户、角色、在线会话、公告数量，
    /// 以及查询最近发布的公告摘要；查询处于中间件设置的当前租户上下文中。
    /// </summary>
    private readonly ISqlSugarClient _db;

    /// <summary>
    /// 注入 SqlSugar 数据库客户端，用于开放平台接口的只读统计与公告查询。
    /// </summary>
    /// <param name="db">数据库访问客户端，承载实体查询与聚合计数。</param>
    public OpenApiController(ISqlSugarClient db) => _db = db;

    /// <summary>
    /// 开放平台连通性与鉴权自检接口。
    /// 请求需先通过中间件的 API Key 签名校验；返回固定的 pong 消息、本次鉴权命中的 API Key 名称、
    /// 中间件绑定的当前租户编号以及服务器当前时间，便于第三方确认签名算法、密钥和租户配置是否正确。
    /// </summary>
    /// <returns>包含 message、apiKey、tenantId、serverTime 的连通性信息。</returns>
    [HttpGet("ping")]
    public ApiResult<object?> Ping() => ApiResult<object?>.Ok(new
    {
        message = "pong",
        apiKey = HttpContext.Items["ApiKeyName"]?.ToString(),
        tenantId = TenantContext.CurrentTenantId,
        serverTime = DateTime.Now
    });

    /// <summary>
    /// 获取当前租户的运营概览统计快照。
    /// 统计未删除用户数、未删除角色数、尚未过期的在线会话数、未删除且状态为已发布（Status=1）的公告数，
    /// 并返回统计生成时间，供第三方门户或数据大屏展示租户运行概况。
    /// </summary>
    /// <returns>包含 tenantId、userCount、roleCount、onlineCount、noticeCount、generatedAt 的统计对象。</returns>
    [HttpGet("summary")]
    public async Task<ApiResult<object?>> Summary()
    {
        var now = DateTime.Now;
        return ApiResult<object?>.Ok(new
        {
            tenantId = TenantContext.CurrentTenantId,
            userCount = await _db.Queryable<SysUser>().Where(x => !x.IsDeleted).CountAsync(),
            roleCount = await _db.Queryable<SysRole>().Where(x => !x.IsDeleted).CountAsync(),
            onlineCount = await _db.Queryable<SysOnlineSession>().Where(x => x.ExpiresAt > now).CountAsync(),
            noticeCount = await _db.Queryable<SysNotice>().Where(x => !x.IsDeleted && x.Status == 1).CountAsync(),
            generatedAt = now
        });
    }

    /// <summary>
    /// 获取当前租户最新发布的公告摘要列表。
    /// 仅筛选未删除且状态为已发布（Status=1）的公告，按发布时间倒序最多返回 10 条，
    /// 字段裁剪为 Id、Title、Type、PublishTime，供第三方应用展示最新通知与公告。
    /// </summary>
    /// <returns>最新已发布公告摘要数组。</returns>
    [HttpGet("notices")]
    public async Task<ApiResult<object?>> Notices()
    {
        var items = await _db.Queryable<SysNotice>()
            .Where(x => !x.IsDeleted && x.Status == 1)
            .OrderBy(x => x.PublishTime, OrderByType.Desc)
            .Take(10)
            .Select(x => new { x.Id, x.Title, x.Type, x.PublishTime })
            .ToListAsync();
        return ApiResult<object?>.Ok(items);
    }
}
