// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/IpLocationsController.cs（Web API 控制器、中间件、过滤器与后台服务）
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
/// IpLocationsController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/IpLocationsController.cs）
/// </summary>
[ApiController]
[Route("api/system/ip-locations")]
[Authorize]
public class IpLocationsController : ControllerBase
{
    private readonly IpLocationService _ipLocationService;
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：初始化 IpLocationsController 实例及其依赖
    /// </summary>
    public IpLocationsController(IpLocationService ipLocationService, ICurrentUser currentUser)
    {
        _ipLocationService = ipLocationService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 分页查询（IpLocationsController.GetPage）
    /// </summary>
    [HttpGet]
    [Permission(PermissionCodes.IpLocation.List)]
    public async Task<ApiResult<PageResult<IpLocationDto>>> GetPage([FromQuery] IpLocationQuery query)
        => ApiResult<PageResult<IpLocationDto>>.Ok(await _ipLocationService.GetPageAsync(query));

    /// <summary>
    /// 获取（IpLocationsController.Get）
    /// </summary>
    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.IpLocation.List)]
    public async Task<ApiResult<IpLocationDto>> Get(long id)
        => ApiResult<IpLocationDto>.Ok(await _ipLocationService.GetAsync(id));

    /// <summary>
    /// 创建（IpLocationsController.Create）
    /// </summary>
    [HttpPost]
    [Permission(PermissionCodes.IpLocation.Create)]
    [OperationLog("IP 归属地", "新增 IP 段")]
    public async Task<ApiResult<long>> Create([FromBody] SaveIpLocationRequest request)
        => ApiResult<long>.Ok(await _ipLocationService.CreateAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 更新（IpLocationsController.Update）
    /// </summary>
    [HttpPut("{id:long}")]
    [Permission(PermissionCodes.IpLocation.Update)]
    [OperationLog("IP 归属地", "编辑 IP 段")]
    public async Task<ApiResult<object?>> Update(long id, [FromBody] SaveIpLocationRequest request)
    {
        await _ipLocationService.UpdateAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    /// <summary>
    /// 删除（IpLocationsController.Delete）
    /// </summary>
    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.IpLocation.Delete)]
    [OperationLog("IP 归属地", "删除 IP 段")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _ipLocationService.DeleteAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }

    /// <summary>
    /// 处理 Lookup 相关业务逻辑（IpLocationsController.Lookup）
    /// </summary>
    [HttpGet("lookup")]
    [Permission(PermissionCodes.IpLocation.List)]
    public async Task<ApiResult<IpLookupResultDto>> Lookup([FromQuery] string? ip)
        => ApiResult<IpLookupResultDto>.Ok(await _ipLocationService.LookupAsync(ip));
}
