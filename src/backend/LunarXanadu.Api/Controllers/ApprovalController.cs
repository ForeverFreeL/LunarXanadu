using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

[ApiController]
[Route("api/approval")]
[Authorize]
public class ApprovalController : ControllerBase
{
    private readonly ApprovalService _approvalService;
    private readonly ICurrentUser _currentUser;

    public ApprovalController(ApprovalService approvalService, ICurrentUser currentUser)
    {
        _approvalService = approvalService;
        _currentUser = currentUser;
    }

    [HttpGet("flows")]
    [Permission(PermissionCodes.Approval.FlowList)]
    public async Task<ApiResult<PageResult<ApprovalFlowDto>>> GetFlows([FromQuery] ApprovalFlowQuery query)
        => ApiResult<PageResult<ApprovalFlowDto>>.Ok(await _approvalService.GetFlowsPageAsync(query));

    [HttpGet("flows/enabled")]
    [Permission(PermissionCodes.Approval.InstanceCreate)]
    public async Task<ApiResult<List<ApprovalFlowDto>>> GetEnabledFlows()
        => ApiResult<List<ApprovalFlowDto>>.Ok(await _approvalService.GetEnabledFlowsAsync());

    [HttpGet("flows/{id:long}")]
    [Permission(PermissionCodes.Approval.FlowList)]
    public async Task<ApiResult<ApprovalFlowDto>> GetFlow(long id)
        => ApiResult<ApprovalFlowDto>.Ok(await _approvalService.GetFlowAsync(id));

    [HttpPost("flows")]
    [Permission(PermissionCodes.Approval.FlowCreate)]
    [OperationLog("审批流程", "新增流程")]
    public async Task<ApiResult<long>> CreateFlow([FromBody] SaveApprovalFlowRequest request)
        => ApiResult<long>.Ok(await _approvalService.CreateFlowAsync(request, _currentUser.Account), "新增成功");

    [HttpPut("flows/{id:long}")]
    [Permission(PermissionCodes.Approval.FlowUpdate)]
    [OperationLog("审批流程", "编辑流程")]
    public async Task<ApiResult<object?>> UpdateFlow(long id, [FromBody] SaveApprovalFlowRequest request)
    {
        await _approvalService.UpdateFlowAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    [HttpDelete("flows/{id:long}")]
    [Permission(PermissionCodes.Approval.FlowDelete)]
    [OperationLog("审批流程", "删除流程")]
    public async Task<ApiResult<object?>> DeleteFlow(long id)
    {
        await _approvalService.DeleteFlowAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }

    [HttpPost("instances")]
    [Permission(PermissionCodes.Approval.InstanceCreate)]
    [OperationLog("审批中心", "发起申请")]
    public async Task<ApiResult<ApprovalInstanceDto>> Start([FromBody] StartApprovalRequest request)
        => ApiResult<ApprovalInstanceDto>.Ok(
            await _approvalService.StartAsync(request, _currentUser.RequireUserId(), _currentUser.Account, _currentUser.Name),
            "发起成功");

    [HttpGet("instances/mine")]
    [Permission(PermissionCodes.Approval.InstanceList)]
    public async Task<ApiResult<PageResult<ApprovalInstanceDto>>> GetMine([FromQuery] ApprovalInstanceQuery query)
        => ApiResult<PageResult<ApprovalInstanceDto>>.Ok(await _approvalService.GetMyInstancesAsync(_currentUser.RequireUserId(), query));

    [HttpGet("instances/{id:long}")]
    [Permission(PermissionCodes.Approval.InstanceList)]
    public async Task<ApiResult<ApprovalDetailDto>> GetDetail(long id)
        => ApiResult<ApprovalDetailDto>.Ok(await _approvalService.GetDetailAsync(id, _currentUser.RequireUserId(), _currentUser.IsSuperAdmin));

    [HttpPost("instances/{id:long}/withdraw")]
    [Permission(PermissionCodes.Approval.InstanceCreate)]
    [OperationLog("审批中心", "撤回申请")]
    public async Task<ApiResult<object?>> Withdraw(long id)
    {
        await _approvalService.WithdrawAsync(id, _currentUser.RequireUserId(), _currentUser.Account);
        return ApiResult.Ok(null, "已撤回");
    }

    [HttpGet("tasks/mine")]
    [Permission(PermissionCodes.Approval.Approve)]
    public async Task<ApiResult<PageResult<ApprovalTaskDto>>> GetMyTasks([FromQuery] ApprovalInstanceQuery query)
        => ApiResult<PageResult<ApprovalTaskDto>>.Ok(await _approvalService.GetMyPendingTasksAsync(_currentUser.RequireUserId(), query));

    [HttpPost("tasks/{id:long}/handle")]
    [Permission(PermissionCodes.Approval.Approve)]
    [OperationLog("审批中心", "处理审批")]
    public async Task<ApiResult<ApprovalDetailDto>> Handle(long id, [FromBody] HandleApprovalRequest request)
        => ApiResult<ApprovalDetailDto>.Ok(
            await _approvalService.HandleAsync(id, _currentUser.RequireUserId(), _currentUser.Account, _currentUser.Name, request),
            request.Approved ? "已通过" : "已驳回");

    [HttpPost("tasks/{id:long}/transfer")]
    [Permission(PermissionCodes.Approval.Approve)]
    [OperationLog("审批中心", "转交审批")]
    public async Task<ApiResult<object?>> Transfer(long id, [FromBody] TransferTaskRequest request)
    {
        await _approvalService.TransferAsync(id, _currentUser.RequireUserId(), _currentUser.Account, _currentUser.Name, request);
        return ApiResult.Ok(null, "转交成功");
    }

    [HttpPost("tasks/{id:long}/add-sign")]
    [Permission(PermissionCodes.Approval.Approve)]
    [OperationLog("审批中心", "加签审批")]
    public async Task<ApiResult<object?>> AddSign(long id, [FromBody] TransferTaskRequest request)
    {
        await _approvalService.AddSignAsync(id, _currentUser.RequireUserId(), _currentUser.Account, _currentUser.Name, request);
        return ApiResult.Ok(null, "加签成功");
    }
}
