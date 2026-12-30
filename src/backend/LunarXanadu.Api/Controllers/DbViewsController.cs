// 系统管理模块 - 数据库视图接口（路由前缀 api/system/db-views）
// 维护受控数据库视图的元数据（名称、编码、SQL 定义、说明、状态），并在新增/更新/删除时将 SQL 定义同步为真实数据库视图 view_{code}；
// 视图 SQL 仅允许单条 SELECT/WITH 只读查询，禁止多语句、注释和写操作关键字；支持预览查询最多前 100 行数据。
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

/// <summary>
/// 数据库视图管理控制器，挂载路由 api/system/db-views。
/// 面向系统管理场景提供数据库视图元数据的分页与详情查询、新增、编辑、逻辑删除和预览能力：
/// 新增或更新时校验编码唯一与 SQL 只读安全，并在数据库中创建或替换名为 view_{code} 的物理视图；
/// 删除时同时 DROP 物理视图；查询与变更分别受 system:dbview:list、system:dbview:manage、system:dbview:execute 权限控制。
/// </summary>
[ApiController]
[Route("api/system/db-views")]
[Authorize]
public class DbViewsController : ControllerBase
{
    /// <summary>
    /// 数据库视图应用服务，负责视图元数据维护、编码唯一性校验、SQL 规范化与只读安全检查、
    /// 物理视图 view_{code} 的创建/替换/删除以及最多 100 行的预览查询。
    /// </summary>
    private readonly DbViewService _service;

    /// <summary>
    /// 当前登录用户上下文，在新增、编辑、删除视图时提供操作人账号，用于写入创建人、修改人和逻辑删除操作人。
    /// </summary>
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：注入数据库视图应用服务与当前登录用户上下文，
    /// 前者执行视图元数据及物理视图的同步操作，后者为写操作提供当前账号用于审计字段。
    /// </summary>
    public DbViewsController(DbViewService service, ICurrentUser currentUser)
    {
        _service = service;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 分页查询数据库视图元数据：可按状态精确筛选，关键字模糊匹配视图名称、编码或描述，仅返回未删除记录并按 Id 倒序排列。
    /// 需要 system:dbview:list 权限，返回当前页视图元数据（含 SQL 定义、创建人、时间等）及分页总数。
    /// </summary>
    [HttpGet]
    [Permission(PermissionCodes.DbView.List)]
    public async Task<ApiResult<PageResult<DbViewDto>>> GetPage([FromQuery] DbViewQuery query)
        => ApiResult<PageResult<DbViewDto>>.Ok(await _service.GetPageAsync(query));

    /// <summary>
    /// 查询单个数据库视图元数据详情：按路由主键 id 返回视图名称、编码、SQL 定义、描述、状态及创建/更新时间；
    /// 视图不存在或已删除时由服务层抛出 404 业务异常。需要 system:dbview:list 权限。
    /// </summary>
    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.DbView.List)]
    public async Task<ApiResult<DbViewDto>> Get(long id)
        => ApiResult<DbViewDto>.Ok(await _service.GetAsync(id));

    /// <summary>
    /// 新增数据库视图：接收名称、编码、只读查询 SQL、描述和状态，校验视图编码全局唯一（编码转为小写），
    /// 在数据库中重建并创建名为 view_{code} 的物理视图后保存元数据，记录创建人为当前登录账号，返回新视图主键 Id；
    /// 元数据入库失败时会回滚删除刚创建的物理视图。需要 system:dbview:manage 权限，写入“数据库视图-新增视图”操作日志。
    /// </summary>
    [HttpPost]
    [Permission(PermissionCodes.DbView.Manage)]
    [OperationLog("数据库视图", "新增视图")]
    public async Task<ApiResult<long>> Create([FromBody] SaveDbViewRequest request)
        => ApiResult<long>.Ok(await _service.CreateAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 编辑数据库视图：根据主键 id 更新名称、编码、SQL 定义、描述和状态，校验新编码不与其他未删除视图冲突；
    /// 随后替换数据库中的物理视图（编码变化时同时清理旧视图名 view_{旧编码}），并记录修改人。
    /// 成功返回无数据的成功结果并提示“修改成功”。需要 system:dbview:manage 权限，写入“数据库视图-编辑视图”操作日志。
    /// </summary>
    [HttpPut("{id:long}")]
    [Permission(PermissionCodes.DbView.Manage)]
    [OperationLog("数据库视图", "编辑视图")]
    public async Task<ApiResult<object?>> Update(long id, [FromBody] SaveDbViewRequest request)
    {
        await _service.UpdateAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    /// <summary>
    /// 删除数据库视图：根据主键 id 先 DROP 对应物理视图 view_{code}，再将视图元数据逻辑删除并记录操作人；
    /// 视图不存在时返回 404 业务异常。成功返回无数据的成功结果并提示“删除成功”。
    /// 需要 system:dbview:manage 权限，写入“数据库视图-删除视图”操作日志。
    /// </summary>
    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.DbView.Manage)]
    [OperationLog("数据库视图", "删除视图")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _service.DeleteAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }

    /// <summary>
    /// 预览数据库视图数据：根据主键 id 定位视图并对其物理表 view_{code} 执行 SELECT 前 100 行查询，
    /// 返回视图标识 Id、物理视图名 ViewName、列名列表 Columns、按列名组织的行数据 Rows 以及实际返回行数 ReturnedCount。
    /// 需要 system:dbview:execute 权限。
    /// </summary>
    [HttpPost("{id:long}/preview")]
    [Permission(PermissionCodes.DbView.Execute)]
    public async Task<ApiResult<DbViewPreviewDto>> Preview(long id)
        => ApiResult<DbViewPreviewDto>.Ok(await _service.PreviewAsync(id));
}
