// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/OnlineController.cs（Web API 控制器、中间件、过滤器与后台服务）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

/// <summary>
/// OnlineController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/OnlineController.cs）
/// </summary>
[ApiController]
[Route("api/system/online")]
[Authorize]
public class OnlineController : ControllerBase
{
    private readonly OnlineSessionService _onlineSessionService;
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：初始化 OnlineController 实例及其依赖
    /// </summary>
    public OnlineController(OnlineSessionService onlineSessionService, ICurrentUser currentUser)
    {
        _onlineSessionService = onlineSessionService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 分页查询（OnlineController.GetPage）
    /// </summary>
    [HttpGet]
    [Permission(PermissionCodes.Online.List)]
    public async Task<ApiResult<PageResult<OnlineSessionDto>>> GetPage([FromQuery] OnlineQuery query)
        => ApiResult<PageResult<OnlineSessionDto>>.Ok(await _onlineSessionService.GetPageAsync(query));

    /// <summary>
    /// Force 退出登录（OnlineController.ForceLogout）
    /// </summary>
    [HttpDelete("{sessionId}")]
    [Permission(PermissionCodes.Online.ForceLogout)]
    [OperationLog("在线用户", "强制下线")]
    public async Task<ApiResult<object?>> ForceLogout(string sessionId)
    {
        await _onlineSessionService.ForceLogoutAsync(sessionId, _currentUser.Account);
        return ApiResult.Ok(null, "强制下线成功");
    }
}
