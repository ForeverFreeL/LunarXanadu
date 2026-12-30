// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/OrgsController.cs（Web API 控制器、中间件、过滤器与后台服务）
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
/// OrgsController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/OrgsController.cs）
/// </summary>
[ApiController]
[Route("api/system/orgs")]
[Authorize]
public class OrgsController : ControllerBase
{
    private readonly OrgService _orgService;
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：初始化 OrgsController 实例及其依赖
    /// </summary>
    public OrgsController(OrgService orgService, ICurrentUser currentUser)
    {
        _orgService = orgService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 获取树（OrgsController.GetTree）
    /// </summary>
    [HttpGet("tree")]
    [Permission(PermissionCodes.Org.List)]
    public async Task<ApiResult<List<OrgDto>>> GetTree()
        => ApiResult<List<OrgDto>>.Ok(await _orgService.GetTreeAsync());

    /// <summary>
    /// 获取（OrgsController.Get）
    /// </summary>
    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.Org.List)]
    public async Task<ApiResult<OrgDto>> Get(long id)
        => ApiResult<OrgDto>.Ok(await _orgService.GetAsync(id));

    /// <summary>
    /// 创建（OrgsController.Create）
    /// </summary>
    [HttpPost]
    [Permission(PermissionCodes.Org.Create)]
    [OperationLog("机构管理", "新增机构")]
    public async Task<ApiResult<long>> Create([FromBody] CreateOrgRequest request)
        => ApiResult<long>.Ok(await _orgService.CreateAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 更新（OrgsController.Update）
    /// </summary>
    [HttpPut("{id:long}")]
    [Permission(PermissionCodes.Org.Update)]
    [OperationLog("机构管理", "编辑机构")]
    public async Task<ApiResult<object?>> Update(long id, [FromBody] UpdateOrgRequest request)
    {
        await _orgService.UpdateAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    /// <summary>
    /// 删除（OrgsController.Delete）
    /// </summary>
    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.Org.Delete)]
    [OperationLog("机构管理", "删除机构")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _orgService.DeleteAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }
}
