using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

[ApiController]
[Route("api/system/orgs")]
[Authorize]
public class OrgsController : ControllerBase
{
    private readonly OrgService _orgService;
    private readonly ICurrentUser _currentUser;

    public OrgsController(OrgService orgService, ICurrentUser currentUser)
    {
        _orgService = orgService;
        _currentUser = currentUser;
    }

    [HttpGet("tree")]
    [Permission(PermissionCodes.Org.List)]
    public async Task<ApiResult<List<OrgDto>>> GetTree()
        => ApiResult<List<OrgDto>>.Ok(await _orgService.GetTreeAsync());

    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.Org.List)]
    public async Task<ApiResult<OrgDto>> Get(long id)
        => ApiResult<OrgDto>.Ok(await _orgService.GetAsync(id));

    [HttpPost]
    [Permission(PermissionCodes.Org.Create)]
    [OperationLog("机构管理", "新增机构")]
    public async Task<ApiResult<long>> Create([FromBody] CreateOrgRequest request)
        => ApiResult<long>.Ok(await _orgService.CreateAsync(request, _currentUser.Account), "新增成功");

    [HttpPut("{id:long}")]
    [Permission(PermissionCodes.Org.Update)]
    [OperationLog("机构管理", "编辑机构")]
    public async Task<ApiResult<object?>> Update(long id, [FromBody] UpdateOrgRequest request)
    {
        await _orgService.UpdateAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.Org.Delete)]
    [OperationLog("机构管理", "删除机构")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _orgService.DeleteAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }
}
