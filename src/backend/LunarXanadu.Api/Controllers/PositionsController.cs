// 职位管理控制器：维护系统内的职位字典（名称、编码、排序、启停状态与备注），
// 供用户管理分配职位时引用，并支持分页检索、全量启用职位下拉、详情查看及增删改。
// 路由前缀：api/system/positions
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

/// <summary>
/// 系统管理模块下的职位管理接口控制器，负责职位基础数据的查询和维护。
/// 业务范围覆盖：GET 分页查询职位、GET all 获取全部启用职位、GET {id} 查看职位详情、
/// POST 新增职位、PUT {id} 编辑职位、DELETE {id} 软删除职位。
/// 职位编码全局唯一；已被用户（SysUserPosition）引用的职位不允许删除。
/// </summary>
[ApiController]
[Route("api/system/positions")]
[Authorize]
public class PositionsController : ControllerBase
{
    /// <summary>
    /// 职位业务服务，承担职位分页/全量查询、按编号读取、编码唯一性校验、
    /// 新增与编辑持久化，以及删除前的用户占用检查与软删除处理。
    /// </summary>
    private readonly PositionService _positionService;

    /// <summary>
    /// 当前登录用户上下文，用于提取操作人账号并写入职位的创建人/更新人审计字段。
    /// </summary>
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 注入职位业务服务与当前用户上下文：职位服务负责职位数据的所有查询和写操作，
    /// 当前用户上下文提供新增、编辑、删除时的操作人账号。
    /// </summary>
    public PositionsController(PositionService positionService, ICurrentUser currentUser)
    {
        _positionService = positionService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 分页查询职位列表。查询条件来自 PositionQuery：Keyword 按职位名称或编码模糊匹配，
    /// Status 按启停状态精确筛选，分页参数决定页码和每页条数；结果按排序值和编号升序返回，
    /// 仅包含未删除职位，响应为当前页职位数据及总记录数。
    /// </summary>
    [HttpGet]
    [Permission(PermissionCodes.Position.List)]
    public async Task<ApiResult<PageResult<PositionDto>>> GetPage([FromQuery] PositionQuery query)
        => ApiResult<PageResult<PositionDto>>.Ok(await _positionService.GetPageAsync(query));

    /// <summary>
    /// 获取全部处于启用状态且未删除的职位列表，按排序值和编号升序排列。
    /// 面向用户编辑、用户筛选等只需要可选职位项的下拉场景，不返回禁用或已删除职位。
    /// </summary>
    [HttpGet("all")]
    public async Task<ApiResult<List<PositionDto>>> GetAll()
        => ApiResult<List<PositionDto>>.Ok(await _positionService.GetAllAsync());

    /// <summary>
    /// 按职位编号查询单条职位详情，返回名称、编码、排序、状态、备注及创建时间等信息；
    /// 编号对应职位不存在或已删除时由服务层抛出 404 业务异常。
    /// </summary>
    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.Position.List)]
    public async Task<ApiResult<PositionDto>> Get(long id)
        => ApiResult<PositionDto>.Ok(await _positionService.GetAsync(id));

    /// <summary>
    /// 新增职位。请求体包含职位名称、编码、排序、启停状态和备注；服务端会校验职位编码不被占用，
    /// 以当前登录账号记录创建人后写入职位表，返回新生成的职位主键编号。
    /// </summary>
    [HttpPost]
    [Permission(PermissionCodes.Position.Create)]
    [OperationLog("职位管理", "新增职位")]
    public async Task<ApiResult<long>> Create([FromBody] CreatePositionRequest request)
        => ApiResult<long>.Ok(await _positionService.CreateAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 编辑指定编号的职位。请求体字段与新增一致，服务端会确认职位存在、检查新编码是否与其他职位冲突，
    /// 并更新名称、编码、排序、状态、备注以及更新人和更新时间；成功后返回空数据结果。
    /// </summary>
    [HttpPut("{id:long}")]
    [Permission(PermissionCodes.Position.Update)]
    [OperationLog("职位管理", "编辑职位")]
    public async Task<ApiResult<object?>> Update(long id, [FromBody] UpdatePositionRequest request)
    {
        await _positionService.UpdateAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    /// <summary>
    /// 删除指定编号的职位。服务端先确认职位存在，若该职位已分配给任何用户则拒绝删除；
    /// 校验通过后执行软删除并记录更新人和更新时间，保留历史引用关系，成功后返回空数据结果。
    /// </summary>
    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.Position.Delete)]
    [OperationLog("职位管理", "删除职位")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _positionService.DeleteAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }
}
