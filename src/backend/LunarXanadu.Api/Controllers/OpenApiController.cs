using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Api.Controllers;

[ApiController]
[Route("api/open")]
[AllowAnonymous]
public class OpenApiController : ControllerBase
{
    private readonly ISqlSugarClient _db;

    public OpenApiController(ISqlSugarClient db) => _db = db;

    [HttpGet("ping")]
    public ApiResult<object?> Ping() => ApiResult<object?>.Ok(new
    {
        message = "pong",
        apiKey = HttpContext.Items["ApiKeyName"]?.ToString(),
        tenantId = TenantContext.CurrentTenantId,
        serverTime = DateTime.Now
    });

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
