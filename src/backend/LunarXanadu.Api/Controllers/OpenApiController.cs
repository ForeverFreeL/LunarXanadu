// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/OpenApiController.cs（Web API 控制器、中间件、过滤器与后台服务）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Api.Controllers;

/// <summary>
/// OpenApiController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/OpenApiController.cs）
/// </summary>
[ApiController]
[Route("api/open")]
[AllowAnonymous]
public class OpenApiController : ControllerBase
{
    private readonly ISqlSugarClient _db;

    /// <summary>
    /// 构造函数：初始化 OpenApiController 实例及其依赖
    /// </summary>
    public OpenApiController(ISqlSugarClient db) => _db = db;

    /// <summary>
    /// 处理 Ping 相关业务逻辑（OpenApiController.Ping）
    /// </summary>
    [HttpGet("ping")]
    public ApiResult<object?> Ping() => ApiResult<object?>.Ok(new
    {
        message = "pong",
        apiKey = HttpContext.Items["ApiKeyName"]?.ToString(),
        tenantId = TenantContext.CurrentTenantId,
        serverTime = DateTime.Now
    });

    /// <summary>
    /// 汇总（OpenApiController.Summary）
    /// </summary>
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
    /// 处理 Notices 相关业务逻辑（OpenApiController.Notices）
    /// </summary>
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
