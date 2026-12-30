using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

[ApiController]
[Route("api/system/db-views")]
[Authorize]
public class DbViewsController : ControllerBase
{
    private readonly DbViewService _service;
    private readonly ICurrentUser _currentUser;

    public DbViewsController(DbViewService service, ICurrentUser currentUser)
    {
        _service = service;
        _currentUser = currentUser;
    }

    [HttpGet]
    [Permission(PermissionCodes.DbView.List)]
    public async Task<ApiResult<PageResult<DbViewDto>>> GetPage([FromQuery] DbViewQuery query)
        => ApiResult<PageResult<DbViewDto>>.Ok(await _service.GetPageAsync(query));

    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.DbView.List)]
    public async Task<ApiResult<DbViewDto>> Get(long id)
        => ApiResult<DbViewDto>.Ok(await _service.GetAsync(id));

    [HttpPost]
    [Permission(PermissionCodes.DbView.Manage)]
    [OperationLog("数据库视图", "新增视图")]
    public async Task<ApiResult<long>> Create([FromBody] SaveDbViewRequest request)
        => ApiResult<long>.Ok(await _service.CreateAsync(request, _currentUser.Account), "新增成功");

    [HttpPut("{id:long}")]
    [Permission(PermissionCodes.DbView.Manage)]
    [OperationLog("数据库视图", "编辑视图")]
    public async Task<ApiResult<object?>> Update(long id, [FromBody] SaveDbViewRequest request)
    {
        await _service.UpdateAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.DbView.Manage)]
    [OperationLog("数据库视图", "删除视图")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _service.DeleteAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }

    [HttpPost("{id:long}/preview")]
    [Permission(PermissionCodes.DbView.Execute)]
    public async Task<ApiResult<DbViewPreviewDto>> Preview(long id)
        => ApiResult<DbViewPreviewDto>.Ok(await _service.PreviewAsync(id));
}
