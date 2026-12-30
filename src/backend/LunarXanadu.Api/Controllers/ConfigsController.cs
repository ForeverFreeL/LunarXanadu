// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/ConfigsController.cs（Web API 控制器、中间件、过滤器与后台服务）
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
/// ConfigsController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/ConfigsController.cs）
/// </summary>
[ApiController]
[Route("api/system/configs")]
[Authorize]
public class ConfigsController : ControllerBase
{
    private readonly ConfigService _configService;
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：初始化 ConfigsController 实例及其依赖
    /// </summary>
    public ConfigsController(ConfigService configService, ICurrentUser currentUser)
    {
        _configService = configService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 分页查询（ConfigsController.GetPage）
    /// </summary>
    [HttpGet]
    [Permission(PermissionCodes.Config.List)]
    public async Task<ApiResult<PageResult<ConfigDto>>> GetPage([FromQuery] ConfigQuery query)
        => ApiResult<PageResult<ConfigDto>>.Ok(await _configService.GetPageAsync(query));

    /// <summary>
    /// 获取（ConfigsController.Get）
    /// </summary>
    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.Config.List)]
    public async Task<ApiResult<ConfigDto>> Get(long id)
        => ApiResult<ConfigDto>.Ok(await _configService.GetAsync(id));

    /// <summary>
    /// 创建（ConfigsController.Create）
    /// </summary>
    [HttpPost]
    [Permission(PermissionCodes.Config.Create)]
    [OperationLog("系统配置", "新增配置")]
    public async Task<ApiResult<long>> Create([FromBody] CreateConfigRequest request)
        => ApiResult<long>.Ok(await _configService.CreateAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 更新（ConfigsController.Update）
    /// </summary>
    [HttpPut("{id:long}")]
    [Permission(PermissionCodes.Config.Update)]
    [OperationLog("系统配置", "编辑配置")]
    public async Task<ApiResult<object?>> Update(long id, [FromBody] UpdateConfigRequest request)
    {
        await _configService.UpdateAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    /// <summary>
    /// 删除（ConfigsController.Delete）
    /// </summary>
    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.Config.Delete)]
    [OperationLog("系统配置", "删除配置")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _configService.DeleteAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }
}
