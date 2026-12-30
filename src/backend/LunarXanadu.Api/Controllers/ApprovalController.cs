// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/ApprovalController.cs（Web API 控制器、中间件、过滤器与后台服务）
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
/// ApprovalController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/ApprovalController.cs）
/// </summary>
[ApiController]
[Route("api/approval")]
[Authorize]
public class ApprovalController : ControllerBase
{
    private readonly ApprovalService _approvalService;
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：初始化 ApprovalController 实例及其依赖
    /// </summary>
    public ApprovalController(ApprovalService approvalService, ICurrentUser currentUser)
    {
        _approvalService = approvalService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 获取 Flows（ApprovalController.GetFlows）
    /// </summary>
    [HttpGet("flows")]
    [Permission(PermissionCodes.Approval.FlowList)]
    public async Task<ApiResult<PageResult<ApprovalFlowDto>>> GetFlows([FromQuery] ApprovalFlowQuery query)
        => ApiResult<PageResult<ApprovalFlowDto>>.Ok(await _approvalService.GetFlowsPageAsync(query));

    /// <summary>
    /// 获取已启用 Flows（ApprovalController.GetEnabledFlows）
    /// </summary>
    [HttpGet("flows/enabled")]
    [Permission(PermissionCodes.Approval.InstanceCreate)]
    public async Task<ApiResult<List<ApprovalFlowDto>>> GetEnabledFlows()
        => ApiResult<List<ApprovalFlowDto>>.Ok(await _approvalService.GetEnabledFlowsAsync());

    /// <summary>
    /// 获取流程（ApprovalController.GetFlow）
    /// </summary>
    [HttpGet("flows/{id:long}")]
    [Permission(PermissionCodes.Approval.FlowList)]
    public async Task<ApiResult<ApprovalFlowDto>> GetFlow(long id)
        => ApiResult<ApprovalFlowDto>.Ok(await _approvalService.GetFlowAsync(id));

    /// <summary>
    /// 创建流程（ApprovalController.CreateFlow）
    /// </summary>
    [HttpPost("flows")]
    [Permission(PermissionCodes.Approval.FlowCreate)]
    [OperationLog("审批流程", "新增流程")]
    public async Task<ApiResult<long>> CreateFlow([FromBody] SaveApprovalFlowRequest request)
        => ApiResult<long>.Ok(await _approvalService.CreateFlowAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 更新流程（ApprovalController.UpdateFlow）
    /// </summary>
    [HttpPut("flows/{id:long}")]
    [Permission(PermissionCodes.Approval.FlowUpdate)]
    [OperationLog("审批流程", "编辑流程")]
    public async Task<ApiResult<object?>> UpdateFlow(long id, [FromBody] SaveApprovalFlowRequest request)
    {
        await _approvalService.UpdateFlowAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    /// <summary>
    /// 删除流程（ApprovalController.DeleteFlow）
    /// </summary>
    [HttpDelete("flows/{id:long}")]
    [Permission(PermissionCodes.Approval.FlowDelete)]
    [OperationLog("审批流程", "删除流程")]
    public async Task<ApiResult<object?>> DeleteFlow(long id)
    {
        await _approvalService.DeleteFlowAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }

    /// <summary>
    /// 启动（ApprovalController.Start）
    /// </summary>
    [HttpPost("instances")]
    [Permission(PermissionCodes.Approval.InstanceCreate)]
    [OperationLog("审批中心", "发起申请")]
    public async Task<ApiResult<ApprovalInstanceDto>> Start([FromBody] StartApprovalRequest request)
        => ApiResult<ApprovalInstanceDto>.Ok(
            await _approvalService.StartAsync(request, _currentUser.RequireUserId(), _currentUser.Account, _currentUser.Name),
            "发起成功");

    /// <summary>
    /// 获取 Mine（ApprovalController.GetMine）
    /// </summary>
    [HttpGet("instances/mine")]
    [Permission(PermissionCodes.Approval.InstanceList)]
    public async Task<ApiResult<PageResult<ApprovalInstanceDto>>> GetMine([FromQuery] ApprovalInstanceQuery query)
        => ApiResult<PageResult<ApprovalInstanceDto>>.Ok(await _approvalService.GetMyInstancesAsync(_currentUser.RequireUserId(), query));

    /// <summary>
    /// 获取详情数据（ApprovalController.GetDetail）
    /// </summary>
    [HttpGet("instances/{id:long}")]
    [Permission(PermissionCodes.Approval.InstanceList)]
    public async Task<ApiResult<ApprovalDetailDto>> GetDetail(long id)
        => ApiResult<ApprovalDetailDto>.Ok(await _approvalService.GetDetailAsync(id, _currentUser.RequireUserId(), _currentUser.IsSuperAdmin));

    /// <summary>
    /// 处理 Withdraw 相关业务逻辑（ApprovalController.Withdraw）
    /// </summary>
    [HttpPost("instances/{id:long}/withdraw")]
    [Permission(PermissionCodes.Approval.InstanceCreate)]
    [OperationLog("审批中心", "撤回申请")]
    public async Task<ApiResult<object?>> Withdraw(long id)
    {
        await _approvalService.WithdrawAsync(id, _currentUser.RequireUserId(), _currentUser.Account);
        return ApiResult.Ok(null, "已撤回");
    }

    /// <summary>
    /// 获取 My 任务（ApprovalController.GetMyTasks）
    /// </summary>
    [HttpGet("tasks/mine")]
    [Permission(PermissionCodes.Approval.Approve)]
    public async Task<ApiResult<PageResult<ApprovalTaskDto>>> GetMyTasks([FromQuery] ApprovalInstanceQuery query)
        => ApiResult<PageResult<ApprovalTaskDto>>.Ok(await _approvalService.GetMyPendingTasksAsync(_currentUser.RequireUserId(), query));

    /// <summary>
    /// 处理（ApprovalController.Handle）
    /// </summary>
    [HttpPost("tasks/{id:long}/handle")]
    [Permission(PermissionCodes.Approval.Approve)]
    [OperationLog("审批中心", "处理审批")]
    public async Task<ApiResult<ApprovalDetailDto>> Handle(long id, [FromBody] HandleApprovalRequest request)
        => ApiResult<ApprovalDetailDto>.Ok(
            await _approvalService.HandleAsync(id, _currentUser.RequireUserId(), _currentUser.Account, _currentUser.Name, request),
            request.Approved ? "已通过" : "已驳回");

    /// <summary>
    /// 处理 Transfer 相关业务逻辑（ApprovalController.Transfer）
    /// </summary>
    [HttpPost("tasks/{id:long}/transfer")]
    [Permission(PermissionCodes.Approval.Approve)]
    [OperationLog("审批中心", "转交审批")]
    public async Task<ApiResult<object?>> Transfer(long id, [FromBody] TransferTaskRequest request)
    {
        await _approvalService.TransferAsync(id, _currentUser.RequireUserId(), _currentUser.Account, _currentUser.Name, request);
        return ApiResult.Ok(null, "转交成功");
    }

    /// <summary>
    /// 新增签名（ApprovalController.AddSign）
    /// </summary>
    [HttpPost("tasks/{id:long}/add-sign")]
    [Permission(PermissionCodes.Approval.Approve)]
    [OperationLog("审批中心", "加签审批")]
    public async Task<ApiResult<object?>> AddSign(long id, [FromBody] TransferTaskRequest request)
    {
        await _approvalService.AddSignAsync(id, _currentUser.RequireUserId(), _currentUser.Account, _currentUser.Name, request);
        return ApiResult.Ok(null, "加签成功");
    }
}
