using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

[ApiController]
[Route("api/system/positions")]
[Authorize]
public class PositionsController : ControllerBase
{
    private readonly PositionService _positionService;
    private readonly ICurrentUser _currentUser;

    public PositionsController(PositionService positionService, ICurrentUser currentUser)
    {
        _positionService = positionService;
        _currentUser = currentUser;
    }

    [HttpGet]
    [Permission(PermissionCodes.Position.List)]
    public async Task<ApiResult<PageResult<PositionDto>>> GetPage([FromQuery] PositionQuery query)
        => ApiResult<PageResult<PositionDto>>.Ok(await _positionService.GetPageAsync(query));

    [HttpGet("all")]
    public async Task<ApiResult<List<PositionDto>>> GetAll()
        => ApiResult<List<PositionDto>>.Ok(await _positionService.GetAllAsync());

    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.Position.List)]
    public async Task<ApiResult<PositionDto>> Get(long id)
        => ApiResult<PositionDto>.Ok(await _positionService.GetAsync(id));

    [HttpPost]
    [Permission(PermissionCodes.Position.Create)]
    [OperationLog("职位管理", "新增职位")]
    public async Task<ApiResult<long>> Create([FromBody] CreatePositionRequest request)
        => ApiResult<long>.Ok(await _positionService.CreateAsync(request, _currentUser.Account), "新增成功");

    [HttpPut("{id:long}")]
    [Permission(PermissionCodes.Position.Update)]
    [OperationLog("职位管理", "编辑职位")]
    public async Task<ApiResult<object?>> Update(long id, [FromBody] UpdatePositionRequest request)
    {
        await _positionService.UpdateAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.Position.Delete)]
    [OperationLog("职位管理", "删除职位")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _positionService.DeleteAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }
}
