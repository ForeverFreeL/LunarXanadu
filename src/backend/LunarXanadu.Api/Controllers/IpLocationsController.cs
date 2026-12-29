using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

[ApiController]
[Route("api/system/ip-locations")]
[Authorize]
public class IpLocationsController : ControllerBase
{
    private readonly IpLocationService _ipLocationService;
    private readonly ICurrentUser _currentUser;

    public IpLocationsController(IpLocationService ipLocationService, ICurrentUser currentUser)
    {
        _ipLocationService = ipLocationService;
        _currentUser = currentUser;
    }

    [HttpGet]
    [Permission(PermissionCodes.IpLocation.List)]
    public async Task<ApiResult<PageResult<IpLocationDto>>> GetPage([FromQuery] IpLocationQuery query)
        => ApiResult<PageResult<IpLocationDto>>.Ok(await _ipLocationService.GetPageAsync(query));

    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.IpLocation.List)]
    public async Task<ApiResult<IpLocationDto>> Get(long id)
        => ApiResult<IpLocationDto>.Ok(await _ipLocationService.GetAsync(id));

    [HttpPost]
    [Permission(PermissionCodes.IpLocation.Create)]
    [OperationLog("IP 归属地", "新增 IP 段")]
    public async Task<ApiResult<long>> Create([FromBody] SaveIpLocationRequest request)
        => ApiResult<long>.Ok(await _ipLocationService.CreateAsync(request, _currentUser.Account), "新增成功");

    [HttpPut("{id:long}")]
    [Permission(PermissionCodes.IpLocation.Update)]
    [OperationLog("IP 归属地", "编辑 IP 段")]
    public async Task<ApiResult<object?>> Update(long id, [FromBody] SaveIpLocationRequest request)
    {
        await _ipLocationService.UpdateAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.IpLocation.Delete)]
    [OperationLog("IP 归属地", "删除 IP 段")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _ipLocationService.DeleteAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }

    [HttpGet("lookup")]
    [Permission(PermissionCodes.IpLocation.List)]
    public async Task<ApiResult<IpLookupResultDto>> Lookup([FromQuery] string? ip)
        => ApiResult<IpLookupResultDto>.Ok(await _ipLocationService.LookupAsync(ip));
}
