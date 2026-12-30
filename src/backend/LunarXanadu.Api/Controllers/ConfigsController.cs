// 系统管理模块 - 系统参数配置接口（路由前缀 api/system/configs）
// 负责系统配置项的分页与详情查询、新增、编辑和逻辑删除；配置项按分组（GroupName）和配置键（ConfigKey）组织，
// 配置键全局唯一，内置配置（IsBuiltIn）禁止删除，写操作记录当前操作人账号并写入“系统配置”操作日志。
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

/// <summary>
/// 系统参数配置控制器，挂载路由 api/system/configs。
/// 提供系统配置项的查询、新增、修改和删除接口，用于维护后台运行参数、业务开关等键值配置；
/// 配置键全局唯一、支持按分组归类，内置配置只读不可删除，新增、编辑、删除会记录操作人并写入操作日志。
/// </summary>
[ApiController]
[Route("api/system/configs")]
[Authorize]
public class ConfigsController : ControllerBase
{
    /// <summary>
    /// 系统配置应用服务，负责配置项的分页与详情读取、配置键唯一性校验、分组与字段持久化、逻辑删除以及内置配置删除保护。
    /// </summary>
    private readonly ConfigService _configService;

    /// <summary>
    /// 当前登录用户上下文，在新增、编辑、删除配置时提供操作人账号，用于回填 CreateBy/UpdateBy 审计字段和操作日志。
    /// </summary>
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：注入系统配置应用服务与当前登录用户上下文，
    /// 前者承担配置项的数据读写与业务校验，后者为写操作提供当前操作人账号。
    /// </summary>
    public ConfigsController(ConfigService configService, ICurrentUser currentUser)
    {
        _configService = configService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 分页查询系统配置项：按关键字模糊匹配配置名称或配置键，可按配置分组精确过滤，仅返回未删除记录并按 Id 升序排列。
    /// 需要 system:config:list 权限，返回包含当前页配置列表、总数及分页参数的分页结果。
    /// </summary>
    [HttpGet]
    [Permission(PermissionCodes.Config.List)]
    public async Task<ApiResult<PageResult<ConfigDto>>> GetPage([FromQuery] ConfigQuery query)
        => ApiResult<PageResult<ConfigDto>>.Ok(await _configService.GetPageAsync(query));

    /// <summary>
    /// 查询单条系统配置详情：根据路由中的配置主键 id 读取未删除配置项的名称、配置键、配置值、分组、内置标记和备注等信息；
    /// 配置不存在时由服务层抛出 404 业务异常。需要 system:config:list 权限。
    /// </summary>
    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.Config.List)]
    public async Task<ApiResult<ConfigDto>> Get(long id)
        => ApiResult<ConfigDto>.Ok(await _configService.GetAsync(id));

    /// <summary>
    /// 新增系统配置项：接收名称、配置键、配置值、分组和备注，服务层会校验配置键全局唯一（冲突返回 409），
    /// 记录创建人为当前登录账号，返回新配置项的主键 Id 并提示“新增成功”。需要 system:config:create 权限，写入“系统配置-新增配置”操作日志。
    /// </summary>
    [HttpPost]
    [Permission(PermissionCodes.Config.Create)]
    [OperationLog("系统配置", "新增配置")]
    public async Task<ApiResult<long>> Create([FromBody] CreateConfigRequest request)
        => ApiResult<long>.Ok(await _configService.CreateAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 编辑系统配置项：根据主键 id 更新配置名称、配置键、配置值、分组和备注，校验新配置键不与其他配置重复（冲突返回 409），
    /// 记录修改人为当前登录账号；成功时返回无数据的成功结果并提示“修改成功”。需要 system:config:update 权限，写入“系统配置-编辑配置”操作日志。
    /// </summary>
    [HttpPut("{id:long}")]
    [Permission(PermissionCodes.Config.Update)]
    [OperationLog("系统配置", "编辑配置")]
    public async Task<ApiResult<object?>> Update(long id, [FromBody] UpdateConfigRequest request)
    {
        await _configService.UpdateAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    /// <summary>
    /// 删除系统配置项：根据主键 id 对未删除配置执行逻辑删除并记录删除操作人；内置配置（IsBuiltIn）会被服务层拒绝删除，
    /// 配置不存在时返回 404 业务异常。成功返回无数据的成功结果并提示“删除成功”。
    /// 需要 system:config:delete 权限，写入“系统配置-删除配置”操作日志。
    /// </summary>
    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.Config.Delete)]
    [OperationLog("系统配置", "删除配置")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _configService.DeleteAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }
}
