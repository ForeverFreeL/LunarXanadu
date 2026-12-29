using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

[ApiController]
[Route("api/system/dicts")]
[Authorize]
public class DictsController : ControllerBase
{
    private readonly DictService _dictService;
    private readonly ICurrentUser _currentUser;

    public DictsController(DictService dictService, ICurrentUser currentUser)
    {
        _dictService = dictService;
        _currentUser = currentUser;
    }

    [HttpGet("types")]
    [Permission(PermissionCodes.Dict.List)]
    public async Task<ApiResult<PageResult<DictTypeDto>>> GetTypesPage([FromQuery] DictTypeQuery query)
        => ApiResult<PageResult<DictTypeDto>>.Ok(await _dictService.GetTypesPageAsync(query));

    [HttpGet("types/all")]
    public async Task<ApiResult<List<DictTypeDto>>> GetAllTypes()
        => ApiResult<List<DictTypeDto>>.Ok(await _dictService.GetAllTypesAsync());

    [HttpGet("types/{id:long}")]
    [Permission(PermissionCodes.Dict.List)]
    public async Task<ApiResult<DictTypeDto>> GetType(long id)
        => ApiResult<DictTypeDto>.Ok(await _dictService.GetTypeAsync(id));

    [HttpPost("types")]
    [Permission(PermissionCodes.Dict.Create)]
    [OperationLog("字典管理", "新增字典类型")]
    public async Task<ApiResult<long>> CreateType([FromBody] CreateDictTypeRequest request)
        => ApiResult<long>.Ok(await _dictService.CreateTypeAsync(request, _currentUser.Account), "新增成功");

    [HttpPut("types/{id:long}")]
    [Permission(PermissionCodes.Dict.Update)]
    [OperationLog("字典管理", "编辑字典类型")]
    public async Task<ApiResult<object?>> UpdateType(long id, [FromBody] UpdateDictTypeRequest request)
    {
        await _dictService.UpdateTypeAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    [HttpDelete("types/{id:long}")]
    [Permission(PermissionCodes.Dict.Delete)]
    [OperationLog("字典管理", "删除字典类型")]
    public async Task<ApiResult<object?>> DeleteType(long id)
    {
        await _dictService.DeleteTypeAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }

    [HttpGet("data")]
    public async Task<ApiResult<List<DictDataDto>>> GetData([FromQuery] DictDataQuery query)
        => ApiResult<List<DictDataDto>>.Ok(await _dictService.GetDataListAsync(query));

    [HttpGet("data/{id:long}")]
    [Permission(PermissionCodes.Dict.List)]
    public async Task<ApiResult<DictDataDto>> GetDataById(long id)
        => ApiResult<DictDataDto>.Ok(await _dictService.GetDataAsync(id));

    [HttpPost("data")]
    [Permission(PermissionCodes.Dict.Create)]
    [OperationLog("字典管理", "新增字典数据")]
    public async Task<ApiResult<long>> CreateData([FromBody] CreateDictDataRequest request)
        => ApiResult<long>.Ok(await _dictService.CreateDataAsync(request, _currentUser.Account), "新增成功");

    [HttpPut("data/{id:long}")]
    [Permission(PermissionCodes.Dict.Update)]
    [OperationLog("字典管理", "编辑字典数据")]
    public async Task<ApiResult<object?>> UpdateData(long id, [FromBody] UpdateDictDataRequest request)
    {
        await _dictService.UpdateDataAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    [HttpDelete("data/{id:long}")]
    [Permission(PermissionCodes.Dict.Delete)]
    [OperationLog("字典管理", "删除字典数据")]
    public async Task<ApiResult<object?>> DeleteData(long id)
    {
        await _dictService.DeleteDataAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }
}
