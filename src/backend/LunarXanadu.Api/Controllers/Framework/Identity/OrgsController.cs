// ------------------------------------------------------------
// 组织机构管理控制器：提供机构树的查询、单条机构详情、新建、编辑和软删除接口（路由 api/system/orgs）。
// 机构采用父子树形结构，创建与编辑时校验父节点存在且不形成循环、机构编码唯一；
// 删除前校验无未删除下级机构且无归属用户，所有写操作记录当前账号并通过 OperationLog 写入机构管理日志。
// ------------------------------------------------------------
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers.Framework.Identity;

/// <summary>
/// 组织机构管理模块的 HTTP 入口，负责维护系统的机构树及机构基础信息。
/// 提供机构树查询、按编号查询、创建、更新与软删除接口；业务约束（父机构有效性、禁止循环父子关系、
/// 机构编码唯一、存在下级机构或关联用户时禁止删除）统一由 OrgService 校验执行。
/// </summary>
[ApiController]
[Route("api/system/orgs")]
[Authorize]
public class OrgsController : ControllerBase
{
    /// <summary>
    /// 组织机构应用服务：负责按排序值与编号构建未删除机构树、读取机构详情，
    /// 以及创建/更新时的父节点与编码唯一性校验、删除时的下级机构和用户占用检查与软删除落库。
    /// </summary>
    private readonly OrgService _orgService;

    /// <summary>
    /// 当前登录用户上下文：提供当前操作账号，写入机构创建人、更新人审计字段。
    /// </summary>
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 注入组织机构服务与当前登录用户上下文，用于执行机构树维护并记录操作审计信息。
    /// </summary>
    /// <param name="orgService">组织机构应用服务，负责机构树构建、校验规则与数据持久化。</param>
    /// <param name="currentUser">当前请求的登录用户信息，用于提取操作账号。</param>
    public OrgsController(OrgService orgService, ICurrentUser currentUser)
    {
        _orgService = orgService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 查询完整的组织机构树。
    /// 超级管理员传 allTenants=true 时返回全部租户机构（机构管理页跨租户展示）；否则读取当前租户下全部未删除机构，
    /// 按 Sort 升序、Id 升序排列后组装为带 Children 的嵌套树结构，供机构管理页面展示层级关系以及用户归属机构选择使用。
    /// </summary>
    /// <returns>根节点列表，每个节点包含自身信息与下级机构 Children。</returns>
    [HttpGet("tree")]
    [Permission(PermissionCodes.Org.List)]
    public async Task<ApiResult<List<OrgDto>>> GetTree([FromQuery] bool allTenants = false)
        => ApiResult<List<OrgDto>>.Ok(await _orgService.GetTreeAsync(allTenants));

    /// <summary>
    /// 按机构主键查询单个未删除机构的详细信息，包括父机构、名称、编码、排序、负责人、联系方式、状态与备注。
    /// 机构不存在或已软删除时由 OrgService 抛出 404 业务异常。
    /// </summary>
    /// <param name="id">机构主键编号。</param>
    /// <returns>机构详情 DTO。</returns>
    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.Org.List)]
    public async Task<ApiResult<OrgDto>> Get(long id)
        => ApiResult<OrgDto>.Ok(await _orgService.GetAsync(id));

    /// <summary>
    /// 新建一个组织机构。
    /// 请求体指定父机构编号（0 表示根机构）、机构名称与编码、排序值、负责人、电话、邮箱、状态和备注；
    /// 服务层会校验父机构存在且未删除、机构编码不重复，并以当前登录账号写入创建人。
    /// </summary>
    /// <param name="request">新机构的属性信息。</param>
    /// <returns>新建机构的主键编号，并附带“新增成功”提示信息。</returns>
    [HttpPost]
    [Permission(PermissionCodes.Org.Create)]
    [OperationLog("机构管理", "新增机构")]
    public async Task<ApiResult<long>> Create([FromBody] CreateOrgRequest request)
        => ApiResult<long>.Ok(await _orgService.CreateAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 编辑指定机构的基础信息。
    /// 服务层会校验父机构不能是自身或自身的子孙节点、机构编码除当前机构外不可重复，
    /// 然后更新名称、编码、排序、负责人、联系方式、状态、备注及修改人/修改时间。
    /// </summary>
    /// <param name="id">待编辑机构的主键编号。</param>
    /// <param name="request">机构的新属性信息。</param>
    /// <returns>不带业务数据的成功响应。</returns>
    [HttpPut("{id:long}")]
    [Permission(PermissionCodes.Org.Update)]
    [OperationLog("机构管理", "编辑机构")]
    public async Task<ApiResult<object?>> Update(long id, [FromBody] UpdateOrgRequest request)
    {
        await _orgService.UpdateAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    /// <summary>
    /// 软删除指定机构。
    /// 删除前服务层会检查该机构下是否仍存在未删除的下级机构以及是否仍有未删除用户归属；
    /// 任一条件满足都会拒绝删除并提示业务异常，校验通过后仅标记 IsDeleted 并记录操作账号与时间。
    /// </summary>
    /// <param name="id">待删除机构的主键编号。</param>
    /// <returns>不带业务数据的成功响应。</returns>
    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.Org.Delete)]
    [OperationLog("机构管理", "删除机构")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _orgService.DeleteAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }
}
