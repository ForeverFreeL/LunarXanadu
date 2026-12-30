// 系统管理模块 - 数据字典接口（路由前缀 api/system/dicts）
// 管理字典类型（SysDictType）和字典数据项（SysDictData）：类型的分页/全量启用查询与增改删、数据的按类型查询与增改删；
// 修改类型编码时同步迁移其下数据项的 TypeCode，删除类型时一并清理其字典数据；写操作记录当前操作人并写入“字典管理”操作日志。
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

/// <summary>
/// 数据字典控制器，挂载路由 api/system/dicts。
/// 负责字典类型及其字典数据项的维护：支持字典类型分页与全量启用查询、类型增改删，以及按类型编码查询数据项和数据项增改删；
/// 类型编码变更会在事务中联动更新数据项归属编码，删除类型会连带删除其数据项；
/// 此外提供无需列表权限（登录即可访问）的启用类型与启用字典项查询，供前端下拉框和枚举渲染使用。
/// </summary>
[ApiController]
[Route("api/system/dicts")]
[Authorize]
public class DictsController : ControllerBase
{
    /// <summary>
    /// 数据字典应用服务，负责字典类型与字典数据的读写、编码唯一性和类型存在性校验，
    /// 以及在事务中联动迁移或清理字典数据项。
    /// </summary>
    private readonly DictService _dictService;

    /// <summary>
    /// 当前登录用户上下文，在字典类型和数据项的新增、编辑、删除时提供操作人账号，用于 CreateBy/UpdateBy 审计字段。
    /// </summary>
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：注入数据字典应用服务与当前登录用户上下文，
    /// 前者承担字典类型及数据项的业务校验和持久化，后者为写操作提供当前操作人账号。
    /// </summary>
    public DictsController(DictService dictService, ICurrentUser currentUser)
    {
        _dictService = dictService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 分页查询字典类型：关键字模糊匹配类型名称或编码，可按状态筛选，仅返回未删除记录并按 Id 升序排列。
    /// 需要 system:dict:list 权限，返回当前页字典类型及分页总数。
    /// </summary>
    [HttpGet("types")]
    [Permission(PermissionCodes.Dict.List)]
    public async Task<ApiResult<PageResult<DictTypeDto>>> GetTypesPage([FromQuery] DictTypeQuery query)
        => ApiResult<PageResult<DictTypeDto>>.Ok(await _dictService.GetTypesPageAsync(query));

    /// <summary>
    /// 获取全部启用字典类型：返回所有未删除且状态为启用（Status=1）的字典类型列表，不分页，
    /// 供前端下拉选项、枚举常量或字典维护页面快速选择类型使用；仅要求登录，无需额外权限码。
    /// </summary>
    [HttpGet("types/all")]
    public async Task<ApiResult<List<DictTypeDto>>> GetAllTypes()
        => ApiResult<List<DictTypeDto>>.Ok(await _dictService.GetAllTypesAsync());

    /// <summary>
    /// 查询单个字典类型详情：按路由主键 id 读取未删除字典类型的名称、编码、状态、备注和创建时间；
    /// 类型不存在时由服务层抛出 404 业务异常。需要 system:dict:list 权限。
    /// </summary>
    [HttpGet("types/{id:long}")]
    [Permission(PermissionCodes.Dict.List)]
    public async Task<ApiResult<DictTypeDto>> GetType(long id)
        => ApiResult<DictTypeDto>.Ok(await _dictService.GetTypeAsync(id));

    /// <summary>
    /// 新增字典类型：接收名称、编码、状态和备注，服务层校验字典编码全局唯一（冲突返回 409），
    /// 记录创建人为当前登录账号，返回新建类型的主键 Id 并提示“新增成功”。
    /// 需要 system:dict:create 权限，写入“字典管理-新增字典类型”操作日志。
    /// </summary>
    [HttpPost("types")]
    [Permission(PermissionCodes.Dict.Create)]
    [OperationLog("字典管理", "新增字典类型")]
    public async Task<ApiResult<long>> CreateType([FromBody] CreateDictTypeRequest request)
        => ApiResult<long>.Ok(await _dictService.CreateTypeAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 编辑字典类型：根据主键 id 更新名称、编码、状态和备注，校验新编码不与其他类型重复；
    /// 若编码发生变化，会在同一事务中把该类下所有未删除字典数据项的 TypeCode 同步改为新编码，并记录修改人。
    /// 成功返回无数据的成功结果并提示“修改成功”。需要 system:dict:update 权限，写入“字典管理-编辑字典类型”操作日志。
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
    /// 删除字典类型：根据主键 id 逻辑删除该字典类型，并在同一事务中物理删除该编码下的全部字典数据项，记录删除操作人；
    /// 类型不存在时返回 404 业务异常。成功返回无数据的成功结果并提示“删除成功”。
    /// 需要 system:dict:delete 权限，写入“字典管理-删除字典类型”操作日志。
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
    /// 按字典类型编码查询字典数据项：query.TypeCode 指定所属字典编码（必填），OnlyEnabled 控制是否仅返回启用项（默认 true），
    /// Keyword 模糊匹配标签或字典值；结果不分页，按排序号 Sort 和 Id 升序返回。
    /// 仅要求登录，无需额外权限码，供业务表单和下拉框按类型加载选项。
    /// </summary>
    [HttpGet("data")]
    public async Task<ApiResult<List<DictDataDto>>> GetData([FromQuery] DictDataQuery query)
        => ApiResult<List<DictDataDto>>.Ok(await _dictService.GetDataListAsync(query));

    /// <summary>
    /// 查询单条字典数据项详情：按路由主键 id 返回未删除数据项的所属类型编码、标签、值、排序、状态、默认标记和样式类等；
    /// 数据项不存在时由服务层抛出 404 业务异常。需要 system:dict:list 权限。
    /// </summary>
    [HttpGet("data/{id:long}")]
    [Permission(PermissionCodes.Dict.List)]
    public async Task<ApiResult<DictDataDto>> GetDataById(long id)
        => ApiResult<DictDataDto>.Ok(await _dictService.GetDataAsync(id));

    /// <summary>
    /// 新增字典数据项：在请求指定的 TypeCode 字典类型下创建数据项，服务层校验类型存在且同一类型内字典值 Value 不重复；
    /// 记录标签、值、排序、状态、默认标记、样式类和备注，并以当前账号记录创建人，返回新建数据项主键 Id 并提示“新增成功”。
    /// 需要 system:dict:create 权限，写入“字典管理-新增字典数据”操作日志。
    /// </summary>
    [HttpPost("data")]
    [Permission(PermissionCodes.Dict.Create)]
    [OperationLog("字典管理", "新增字典数据")]
    public async Task<ApiResult<long>> CreateData([FromBody] CreateDictDataRequest request)
        => ApiResult<long>.Ok(await _dictService.CreateDataAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 编辑字典数据项：根据主键 id 更新所属类型编码、标签、值、排序、状态、默认标记、样式类和备注，
    /// 服务层校验目标类型存在且同一类型下字典值不与其他数据项重复，并记录修改人；
    /// 成功返回无数据的成功结果并提示“修改成功”。需要 system:dict:update 权限，写入“字典管理-编辑字典数据”操作日志。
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
    /// 删除字典数据项：根据主键 id 对未删除数据项执行逻辑删除并记录删除操作人；
    /// 数据项不存在时返回 404 业务异常。成功返回无数据的成功结果并提示“删除成功”。
    /// 需要 system:dict:delete 权限，写入“字典管理-删除字典数据”操作日志。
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
