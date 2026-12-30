// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/ApiJsonController.cs（Web API 控制器、中间件、过滤器与后台服务）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Api.Controllers;

/// <summary>
/// ApiJsonController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/ApiJsonController.cs）
/// </summary>
[ApiController]
[Route("api/apijson")]
[Authorize]
public class ApiJsonController : ControllerBase
{
    private readonly ApiJsonService _service;

    /// <summary>
    /// 构造函数：初始化 ApiJsonController 实例及其依赖
    /// </summary>
    public ApiJsonController(ApiJsonService service) => _service = service;

    /// <summary>
    /// 查询（ApiJsonController.Query）
    /// </summary>
    [HttpPost]
    public async Task<ApiResult<object?>> Query([FromBody] JsonElement request)
        => ApiResult<object?>.Ok(await _service.ExecuteAsync(request));
}
