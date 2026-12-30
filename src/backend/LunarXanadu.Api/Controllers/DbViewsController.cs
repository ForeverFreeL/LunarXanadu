// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/DbViewsController.cs（Web API 控制器、中间件、过滤器与后台服务）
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
/// DbViewsController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/DbViewsController.cs）
/// </summary>
[ApiController]
[Route("api/system/db-views")]
[Authorize]
public class DbViewsController : ControllerBase
{
    private readonly DbViewService _service;
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：初始化 DbViewsController 实例及其依赖
    /// </summary>
    public DbViewsController(DbViewService service, ICurrentUser currentUser)
    {
        _service = service;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 分页查询（DbViewsController.GetPage）
    /// </summary>
    [HttpGet]
    [Permission(PermissionCodes.DbView.List)]
    public async Task<ApiResult<PageResult<DbViewDto>>> GetPage([FromQuery] DbViewQuery query)
        => ApiResult<PageResult<DbViewDto>>.Ok(await _service.GetPageAsync(query));

    /// <summary>
    /// 获取（DbViewsController.Get）
    /// </summary>
    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.DbView.List)]
    public async Task<ApiResult<DbViewDto>> Get(long id)
        => ApiResult<DbViewDto>.Ok(await _service.GetAsync(id));

    /// <summary>
    /// 创建（DbViewsController.Create）
    /// </summary>
    [HttpPost]
    [Permission(PermissionCodes.DbView.Manage)]
    [OperationLog("数据库视图", "新增视图")]
    public async Task<ApiResult<long>> Create([FromBody] SaveDbViewRequest request)
        => ApiResult<long>.Ok(await _service.CreateAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 更新（DbViewsController.Update）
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
    /// 删除（DbViewsController.Delete）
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
    /// 预览（DbViewsController.Preview）
    /// </summary>
    [HttpPost("{id:long}/preview")]
    [Permission(PermissionCodes.DbView.Execute)]
    public async Task<ApiResult<DbViewPreviewDto>> Preview(long id)
        => ApiResult<DbViewPreviewDto>.Ok(await _service.PreviewAsync(id));
}
