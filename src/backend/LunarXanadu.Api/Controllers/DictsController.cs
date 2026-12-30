// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/DictsController.cs（Web API 控制器、中间件、过滤器与后台服务）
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
/// DictsController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/DictsController.cs）
/// </summary>
[ApiController]
[Route("api/system/dicts")]
[Authorize]
public class DictsController : ControllerBase
{
    private readonly DictService _dictService;
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：初始化 DictsController 实例及其依赖
    /// </summary>
    public DictsController(DictService dictService, ICurrentUser currentUser)
    {
        _dictService = dictService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 获取类型分页（DictsController.GetTypesPage）
    /// </summary>
    [HttpGet("types")]
    [Permission(PermissionCodes.Dict.List)]
    public async Task<ApiResult<PageResult<DictTypeDto>>> GetTypesPage([FromQuery] DictTypeQuery query)
        => ApiResult<PageResult<DictTypeDto>>.Ok(await _dictService.GetTypesPageAsync(query));

    /// <summary>
    /// 获取全部类型（DictsController.GetAllTypes）
    /// </summary>
    [HttpGet("types/all")]
    public async Task<ApiResult<List<DictTypeDto>>> GetAllTypes()
        => ApiResult<List<DictTypeDto>>.Ok(await _dictService.GetAllTypesAsync());

    /// <summary>
    /// 获取类型（DictsController.GetType）
    /// </summary>
    [HttpGet("types/{id:long}")]
    [Permission(PermissionCodes.Dict.List)]
    public async Task<ApiResult<DictTypeDto>> GetType(long id)
        => ApiResult<DictTypeDto>.Ok(await _dictService.GetTypeAsync(id));

    /// <summary>
    /// 创建类型（DictsController.CreateType）
    /// </summary>
    [HttpPost("types")]
    [Permission(PermissionCodes.Dict.Create)]
    [OperationLog("字典管理", "新增字典类型")]
    public async Task<ApiResult<long>> CreateType([FromBody] CreateDictTypeRequest request)
        => ApiResult<long>.Ok(await _dictService.CreateTypeAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 更新类型（DictsController.UpdateType）
    /// </summary>
    [HttpPut("types/{id:long}")]
    [Permission(PermissionCodes.Dict.Update)]
    [OperationLog("字典管理", "编辑字典类型")]
    public async Task<ApiResult<object?>> UpdateType(long id, [FromBody] UpdateDictTypeRequest request)
    {
        await _dictService.UpdateTypeAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    /// <summary>
    /// 删除类型（DictsController.DeleteType）
    /// </summary>
    [HttpDelete("types/{id:long}")]
    [Permission(PermissionCodes.Dict.Delete)]
    [OperationLog("字典管理", "删除字典类型")]
    public async Task<ApiResult<object?>> DeleteType(long id)
    {
        await _dictService.DeleteTypeAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }

    /// <summary>
    /// 获取数据（DictsController.GetData）
    /// </summary>
    [HttpGet("data")]
    public async Task<ApiResult<List<DictDataDto>>> GetData([FromQuery] DictDataQuery query)
        => ApiResult<List<DictDataDto>>.Ok(await _dictService.GetDataListAsync(query));

    /// <summary>
    /// 获取数据按编号（DictsController.GetDataById）
    /// </summary>
    [HttpGet("data/{id:long}")]
    [Permission(PermissionCodes.Dict.List)]
    public async Task<ApiResult<DictDataDto>> GetDataById(long id)
        => ApiResult<DictDataDto>.Ok(await _dictService.GetDataAsync(id));

    /// <summary>
    /// 创建数据（DictsController.CreateData）
    /// </summary>
    [HttpPost("data")]
    [Permission(PermissionCodes.Dict.Create)]
    [OperationLog("字典管理", "新增字典数据")]
    public async Task<ApiResult<long>> CreateData([FromBody] CreateDictDataRequest request)
        => ApiResult<long>.Ok(await _dictService.CreateDataAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 更新数据（DictsController.UpdateData）
    /// </summary>
    [HttpPut("data/{id:long}")]
    [Permission(PermissionCodes.Dict.Update)]
    [OperationLog("字典管理", "编辑字典数据")]
    public async Task<ApiResult<object?>> UpdateData(long id, [FromBody] UpdateDictDataRequest request)
    {
        await _dictService.UpdateDataAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    /// <summary>
    /// 删除数据（DictsController.DeleteData）
    /// </summary>
    [HttpDelete("data/{id:long}")]
    [Permission(PermissionCodes.Dict.Delete)]
    [OperationLog("字典管理", "删除字典数据")]
    public async Task<ApiResult<object?>> DeleteData(long id)
    {
        await _dictService.DeleteDataAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }
}
