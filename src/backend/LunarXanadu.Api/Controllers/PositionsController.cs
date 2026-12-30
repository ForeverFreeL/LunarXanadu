// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/PositionsController.cs（Web API 控制器、中间件、过滤器与后台服务）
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
/// PositionsController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/PositionsController.cs）
/// </summary>
[ApiController]
[Route("api/system/positions")]
[Authorize]
public class PositionsController : ControllerBase
{
    private readonly PositionService _positionService;
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：初始化 PositionsController 实例及其依赖
    /// </summary>
    public PositionsController(PositionService positionService, ICurrentUser currentUser)
    {
        _positionService = positionService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 分页查询（PositionsController.GetPage）
    /// </summary>
    [HttpGet]
    [Permission(PermissionCodes.Position.List)]
    public async Task<ApiResult<PageResult<PositionDto>>> GetPage([FromQuery] PositionQuery query)
        => ApiResult<PageResult<PositionDto>>.Ok(await _positionService.GetPageAsync(query));

    /// <summary>
    /// 获取全部（PositionsController.GetAll）
    /// </summary>
    [HttpGet("all")]
    public async Task<ApiResult<List<PositionDto>>> GetAll()
        => ApiResult<List<PositionDto>>.Ok(await _positionService.GetAllAsync());

    /// <summary>
    /// 获取（PositionsController.Get）
    /// </summary>
    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.Position.List)]
    public async Task<ApiResult<PositionDto>> Get(long id)
        => ApiResult<PositionDto>.Ok(await _positionService.GetAsync(id));

    /// <summary>
    /// 创建（PositionsController.Create）
    /// </summary>
    [HttpPost]
    [Permission(PermissionCodes.Position.Create)]
    [OperationLog("职位管理", "新增职位")]
    public async Task<ApiResult<long>> Create([FromBody] CreatePositionRequest request)
        => ApiResult<long>.Ok(await _positionService.CreateAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 更新（PositionsController.Update）
    /// </summary>
    [HttpPut("{id:long}")]
    [Permission(PermissionCodes.Position.Update)]
    [OperationLog("职位管理", "编辑职位")]
    public async Task<ApiResult<object?>> Update(long id, [FromBody] UpdatePositionRequest request)
    {
        await _positionService.UpdateAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    /// <summary>
    /// 删除（PositionsController.Delete）
    /// </summary>
    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.Position.Delete)]
    [OperationLog("职位管理", "删除职位")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _positionService.DeleteAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }
}
