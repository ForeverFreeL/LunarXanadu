// ------------------------------------------------------------
// 文件说明：租户单据流程配置控制器（DocApprovalFlowsController.cs）
// 主要职责：挂载 api/approval/doc-flows 路由，提供单据流程配置的分页查询、新增、编辑、删除、字段来源菜单字段目录、
//           配置页面选项以及通用单据触发审批接口，按权限码授权并记录操作日志。
// ------------------------------------------------------------
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers.Modules.Workflow;

/// <summary>
/// 租户单据流程配置控制器：所有接口要求登录并按审批权限码校验。
/// 超级管理员可为任意租户配置单据流程，普通租户管理员只能查询和配置本租户；配置启用条件字段必须来自菜单绑定表或视图真实字段。
/// </summary>
[ApiController]
[Route("api/approval/doc-flows")]
[Authorize]
public class DocApprovalFlowsController : ControllerBase
{
    /// <summary>单据流程业务服务：负责配置校验、选项/字段目录读取与触发判断。</summary>
    private readonly DocApprovalFlowService _docApprovalFlowService;
    /// <summary>当前登录用户上下文：提供账号、用户编号与姓名，用于保存审计与发起审批。</summary>
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：注入单据流程服务与当前登录用户上下文，供配置维护与单据触发审批接口使用。
    /// </summary>
    /// <param name="docApprovalFlowService">单据流程业务服务。</param>
    /// <param name="currentUser">当前登录用户上下文。</param>
    public DocApprovalFlowsController(DocApprovalFlowService docApprovalFlowService, ICurrentUser currentUser)
    {
        _docApprovalFlowService = docApprovalFlowService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 分页查询单据流程配置：普通租户管理员强制只返回本租户配置，超级管理员可按租户、单据类型、启用状态与关键字筛选。
    /// 需要单据流程列表权限。
    /// </summary>
    /// <param name="query">分页与筛选条件。</param>
    /// <returns>单据流程配置分页结果。</returns>
    [HttpGet]
    [Permission(PermissionCodes.Approval.DocFlowList)]
    public async Task<ApiResult<PageResult<DocApprovalFlowDto>>> GetPage([FromQuery] DocApprovalFlowQuery query)
        => ApiResult<PageResult<DocApprovalFlowDto>>.Ok(await _docApprovalFlowService.GetPageAsync(query));

    /// <summary>
    /// 获取单据流程配置页面选项：租户、单据类型、指定租户下的在线表单与审批流程、可选字段来源菜单。
    /// 需要单据流程列表权限。
    /// </summary>
    /// <param name="tenantId">超级管理员所选租户主键，可为空。</param>
    /// <returns>配置页面选项集合。</returns>
    [HttpGet("options")]
    [Permission(PermissionCodes.Approval.DocFlowList)]
    public async Task<ApiResult<DocApprovalFlowOptionsDto>> GetOptions([FromQuery] long? tenantId)
        => ApiResult<DocApprovalFlowOptionsDto>.Ok(await _docApprovalFlowService.GetOptionsAsync(tenantId));

    /// <summary>
    /// 查询指定菜单绑定表/视图的真实字段目录，供发起条件字段下拉选择。
    /// 需要单据流程列表权限。
    /// </summary>
    /// <param name="menuId">菜单主键。</param>
    /// <returns>菜单绑定字段目录。</returns>
    [HttpGet("fields")]
    [Permission(PermissionCodes.Approval.DocFlowList)]
    public async Task<ApiResult<DocApprovalMenuFieldsDto>> GetFields([FromQuery] long menuId)
        => ApiResult<DocApprovalMenuFieldsDto>.Ok(await _docApprovalFlowService.GetMenuFieldsAsync(menuId));

    /// <summary>
    /// 新增单据流程配置：校验租户归属、单据、同租户流程、字段来源与同租户同单据启用唯一性后保存。
    /// 需要单据流程创建权限并记录操作日志。
    /// </summary>
    /// <param name="request">配置内容。</param>
    /// <returns>新配置主键。</returns>
    [HttpPost]
    [Permission(PermissionCodes.Approval.DocFlowCreate)]
    [OperationLog("单据流程", "新增配置")]
    public async Task<ApiResult<long>> Create([FromBody] SaveDocApprovalFlowRequest request)
        => ApiResult<long>.Ok(await _docApprovalFlowService.CreateAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 编辑单据流程配置：确认记录存在且可操作所属租户后重新校验并保存。
    /// 需要单据流程更新权限并记录操作日志。
    /// </summary>
    /// <param name="id">配置主键。</param>
    /// <param name="request">配置内容。</param>
    /// <returns>统一成功响应。</returns>
    [HttpPut("{id:long}")]
    [Permission(PermissionCodes.Approval.DocFlowUpdate)]
    [OperationLog("单据流程", "编辑配置")]
    public async Task<ApiResult<object?>> Update(long id, [FromBody] SaveDocApprovalFlowRequest request)
    {
        await _docApprovalFlowService.UpdateAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    /// <summary>
    /// 逻辑删除单据流程配置。
    /// 需要单据流程删除权限并记录操作日志。
    /// </summary>
    /// <param name="id">配置主键。</param>
    /// <returns>统一成功响应。</returns>
    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.Approval.DocFlowDelete)]
    [OperationLog("单据流程", "删除配置")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _docApprovalFlowService.DeleteAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }

    /// <summary>
    /// 通用单据触发审批：按当前租户启用的单据流程配置与发起条件决定是否发起审批；
    /// 未启用配置、流程停用或条件不满足时返回 Started = false 与原因，不抛出业务异常。
    /// 需要审批实例创建权限并记录操作日志。
    /// </summary>
    /// <param name="request">触发参数（单据类型、标识、业务主键、标题与可选变量）。</param>
    /// <returns>是否发起审批及原因/实例摘要。</returns>
    [HttpPost("trigger")]
    [Permission(PermissionCodes.Approval.InstanceCreate)]
    [OperationLog("单据流程", "单据触发审批")]
    public async Task<ApiResult<DocApprovalFlowTriggerResultDto>> Trigger([FromBody] DocApprovalFlowTriggerRequest request)
    {
        var result = await _docApprovalFlowService.TryStartAsync(
            request.DocType,
            request.DocKey,
            request.BizId,
            request.Title,
            request.Content,
            request.VariablesJson,
            _currentUser.RequireUserId(),
            _currentUser.Account,
            _currentUser.Name);
        return ApiResult<DocApprovalFlowTriggerResultDto>.Ok(new DocApprovalFlowTriggerResultDto
        {
            Started = result.Instance is not null,
            Reason = result.Reason,
            DocFlowId = result.DocFlowId,
            FlowId = result.FlowId,
            Instance = result.Instance
        }, result.Instance is not null ? "已发起审批" : result.Reason ?? "未发起审批");
    }
}
