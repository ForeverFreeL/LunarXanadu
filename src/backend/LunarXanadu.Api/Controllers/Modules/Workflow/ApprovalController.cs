// 审批中心控制器：覆盖审批流程定义的增删改查、启用流程列表、发起审批申请、我的申请与待办任务查询、审批处理、撤回、转交和加签等接口。
// 控制器负责接收请求、按权限码校验并提取当前用户上下文；流程校验、节点推进、事务记录与消息通知均委托给 ApprovalService。
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers.Modules.Workflow;

/// <summary>
/// 审批中心控制器，挂载在 <c>api/approval</c> 路由下，所有接口要求登录。
/// 覆盖完整审批生命周期：流程定义维护（名称、编码、节点 JSON、状态）、按流程发起实例（支持变量条件决定节点是否执行）、
/// 申请人查看或撤回自己的申请、审批人查看待办并通过或驳回、转交与加签；写操作按接口权限校验并记录审批流程或审批中心操作日志。
/// </summary>
[ApiController]
[Route("api/approval")]
[Authorize]
public class ApprovalController : ControllerBase
{
    // 审批业务服务：负责流程定义与节点 JSON 校验、审批实例流转、事务内任务与记录更新、条件节点跳过判断，以及待办/抄送/结果消息通知。
    private readonly ApprovalService _approvalService;
    // 当前登录用户上下文：提供操作人账号、用户编号和姓名，用于校验只能查看或处理自己的申请与任务，并写入审批记录和通知归属。
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 注入审批应用服务与当前登录用户上下文：审批服务承载流程配置、实例流转与消息通知逻辑，用户上下文标识申请人、审批人及操作账号。
    /// </summary>
    /// <param name="approvalService">审批流程与实例流转应用服务。</param>
    /// <param name="currentUser">当前登录用户上下文，提供账号、用户编号、姓名及超级管理员标记。</param>
    public ApprovalController(ApprovalService approvalService, ICurrentUser currentUser)
    {
        _approvalService = approvalService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 分页查询审批流程定义，支持按关键字（匹配流程名称、流程编码或说明）及启用状态（0 停用、1 启用）筛选，结果按编号倒序返回。
    /// 需要审批流程列表权限。
    /// </summary>
    /// <param name="query">分页与筛选参数，包含关键字、状态、页码和每页条数。</param>
    /// <returns>审批流程定义分页结果，包含流程名称、编码、节点 JSON、状态及创建/更新时间。</returns>
    [HttpGet("flows")]
    [Permission(PermissionCodes.Approval.FlowList)]
    public async Task<ApiResult<PageResult<ApprovalFlowDto>>> GetFlows([FromQuery] ApprovalFlowQuery query)
        => ApiResult<PageResult<ApprovalFlowDto>>.Ok(await _approvalService.GetFlowsPageAsync(query));

    /// <summary>
    /// 获取当前可用的审批流程清单，仅返回未删除且状态为启用（1）的流程，按编号倒序排列，供发起申请页面选择流程使用。
    /// 需要审批实例创建权限。
    /// </summary>
    /// <returns>已启用审批流程定义列表。</returns>
    [HttpGet("flows/enabled")]
    [Permission(PermissionCodes.Approval.InstanceCreate)]
    public async Task<ApiResult<List<ApprovalFlowDto>>> GetEnabledFlows()
        => ApiResult<List<ApprovalFlowDto>>.Ok(await _approvalService.GetEnabledFlowsAsync());

    /// <summary>
    /// 根据流程编号查询单个审批流程定义详情，返回名称、编码、说明、节点配置 JSON 与启用状态；流程不存在或已删除时由服务抛出业务异常。
    /// 需要审批流程列表权限。
    /// </summary>
    /// <param name="id">审批流程主键。</param>
    /// <returns>审批流程定义详情。</returns>
    [HttpGet("flows/{id:long}")]
    [Permission(PermissionCodes.Approval.FlowList)]
    public async Task<ApiResult<ApprovalFlowDto>> GetFlow(long id)
        => ApiResult<ApprovalFlowDto>.Ok(await _approvalService.GetFlowAsync(id));

    /// <summary>
    /// 新建审批流程定义：校验流程编码全表唯一并解析校验 NodesJson 中的节点名称、签核方式（any/all/ratio）、审批人、抄送人与条件表达式，
    /// 将节点规范化后保存，创建人取当前登录账号。需要审批流程创建权限并记录“审批流程/新增流程”操作日志。
    /// </summary>
    /// <param name="request">流程定义内容，包含名称、唯一编码、说明、节点 JSON 和启用状态。</param>
    /// <returns>新创建的审批流程主键。</returns>
    [HttpPost("flows")]
    [Permission(PermissionCodes.Approval.FlowCreate)]
    [OperationLog("审批流程", "新增流程")]
    public async Task<ApiResult<long>> CreateFlow([FromBody] SaveApprovalFlowRequest request)
        => ApiResult<long>.Ok(await _approvalService.CreateFlowAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 更新指定审批流程定义：校验新编码不与其他未删除流程冲突，重新解析并校验节点配置后覆盖名称、编码、说明、节点 JSON 与启用状态，
    /// 同时记录修改人和修改时间。需要审批流程更新权限并记录“审批流程/编辑流程”操作日志。
    /// </summary>
    /// <param name="id">待编辑的审批流程主键。</param>
    /// <param name="request">更新后的流程定义内容。</param>
    /// <returns>统一成功响应，无返回数据。</returns>
    [HttpPut("flows/{id:long}")]
    [Permission(PermissionCodes.Approval.FlowUpdate)]
    [OperationLog("审批流程", "编辑流程")]
    public async Task<ApiResult<object?>> UpdateFlow(long id, [FromBody] SaveApprovalFlowRequest request)
    {
        await _approvalService.UpdateFlowAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    /// <summary>
    /// 删除指定审批流程定义：确认流程存在后执行软删除并记录操作人与删除时间，已存在的历史审批实例不受影响。
    /// 需要审批流程删除权限并记录“审批流程/删除流程”操作日志。
    /// </summary>
    /// <param name="id">待删除的审批流程主键。</param>
    /// <returns>统一成功响应，无返回数据。</returns>
    [HttpDelete("flows/{id:long}")]
    [Permission(PermissionCodes.Approval.FlowDelete)]
    [OperationLog("审批流程", "删除流程")]
    public async Task<ApiResult<object?>> DeleteFlow(long id)
    {
        await _approvalService.DeleteFlowAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }

    /// <summary>
    /// 按指定审批流程发起申请：以当前登录用户作为申请人创建审批实例，保存标题、内容与可选的变量 JSON（用于条件节点判断），
    /// 写入提交记录并按条件寻找首个可执行节点生成待办任务、抄送通知，若无满足条件节点则自动通过；整个过程在事务中完成。
    /// 需要审批实例创建权限并记录“审批中心/发起申请”操作日志。
    /// </summary>
    /// <param name="request">发起参数，包含流程编号、申请标题、申请内容和可选的条件变量 JSON。</param>
    /// <returns>新建的审批实例信息，包含流程、申请人、当前节点与状态。</returns>
    [HttpPost("instances")]
    [Permission(PermissionCodes.Approval.InstanceCreate)]
    [OperationLog("审批中心", "发起申请")]
    public async Task<ApiResult<ApprovalInstanceDto>> Start([FromBody] StartApprovalRequest request)
        => ApiResult<ApprovalInstanceDto>.Ok(
            await _approvalService.StartAsync(request, _currentUser.RequireUserId(), _currentUser.Account, _currentUser.Name),
            "发起成功");

    /// <summary>
    /// 分页查询当前登录用户发起的审批申请，支持按状态筛选及按关键字匹配申请标题或流程名称，结果按编号倒序排列。
    /// 需要审批实例列表权限。
    /// </summary>
    /// <param name="query">分页与筛选参数，包含状态、关键字、页码和每页条数。</param>
    /// <returns>当前用户的审批实例分页结果。</returns>
    [HttpGet("instances/mine")]
    [Permission(PermissionCodes.Approval.InstanceList)]
    public async Task<ApiResult<PageResult<ApprovalInstanceDto>>> GetMine([FromQuery] ApprovalInstanceQuery query)
        => ApiResult<PageResult<ApprovalInstanceDto>>.Ok(await _approvalService.GetMyInstancesAsync(_currentUser.RequireUserId(), query));

    /// <summary>
    /// 查询指定审批申请的完整详情，一次返回实例基本信息、各节点审批任务（含处理人与状态）和按时间排序的审批流转记录；
    /// 仅申请人、该实例的任一任务处理人或超级管理员可查看，否则服务返回无权限异常。需要审批实例列表权限。
    /// </summary>
    /// <param name="id">审批实例主键。</param>
    /// <returns>包含实例、任务列表和流转记录的审批详情。</returns>
    [HttpGet("instances/{id:long}")]
    [Permission(PermissionCodes.Approval.InstanceList)]
    public async Task<ApiResult<ApprovalDetailDto>> GetDetail(long id)
        => ApiResult<ApprovalDetailDto>.Ok(await _approvalService.GetDetailAsync(id, _currentUser.RequireUserId(), _currentUser.IsSuperAdmin));

    /// <summary>
    /// 撤回当前用户发起的审批申请：仅申请人本人且实例仍处于审批中（状态 0）时允许撤回，服务会在事务内关闭所有待办任务、
    /// 将实例标记为已撤回（状态 3）并追加撤回记录。需要审批实例创建权限并记录“审批中心/撤回申请”操作日志。
    /// </summary>
    /// <param name="id">待撤回的审批实例主键。</param>
    /// <returns>统一成功响应，无返回数据。</returns>
    [HttpPost("instances/{id:long}/withdraw")]
    [Permission(PermissionCodes.Approval.InstanceCreate)]
    [OperationLog("审批中心", "撤回申请")]
    public async Task<ApiResult<object?>> Withdraw(long id)
    {
        await _approvalService.WithdrawAsync(id, _currentUser.RequireUserId(), _currentUser.Account);
        return ApiResult.Ok(null, "已撤回");
    }

    /// <summary>
    /// 分页查询当前登录用户作为审批人的待办任务（任务状态为待处理 0），支持按关键字匹配所属审批实例的标题或流程名称，
    /// 返回任务及对应实例的标题、流程名、申请人、实例状态等摘要信息。需要审批处理权限。
    /// </summary>
    /// <param name="query">分页与筛选参数，包含关键字、页码和每页条数。</param>
    /// <returns>当前用户待办审批任务的分页结果。</returns>
    [HttpGet("tasks/mine")]
    [Permission(PermissionCodes.Approval.Approve)]
    public async Task<ApiResult<PageResult<ApprovalTaskDto>>> GetMyTasks([FromQuery] ApprovalInstanceQuery query)
        => ApiResult<PageResult<ApprovalTaskDto>>.Ok(await _approvalService.GetMyPendingTasksAsync(_currentUser.RequireUserId(), query));

    /// <summary>
    /// 处理指定待办审批任务：仅任务所属审批人可对未处理任务提交通过（Approved 为 true）或驳回（false）及审批意见；
    /// 服务在事务内更新任务、写入审批记录，并按节点签核方式（any/all/ratio）判断是否推进到下一条件节点、结束为通过或驳回，
    /// 随后发送待办或结果通知。需要审批处理权限并记录“审批中心/处理审批”操作日志。
    /// </summary>
    /// <param name="id">待处理的审批任务主键。</param>
    /// <param name="request">处理结果，包含是否通过及可选审批意见。</param>
    /// <returns>处理完成后的审批实例详情，响应提示按通过或驳回返回“已通过”或“已驳回”。</returns>
    [HttpPost("tasks/{id:long}/handle")]
    [Permission(PermissionCodes.Approval.Approve)]
    [OperationLog("审批中心", "处理审批")]
    public async Task<ApiResult<ApprovalDetailDto>> Handle(long id, [FromBody] HandleApprovalRequest request)
        => ApiResult<ApprovalDetailDto>.Ok(
            await _approvalService.HandleAsync(id, _currentUser.RequireUserId(), _currentUser.Account, _currentUser.Name, request),
            request.Approved ? "已通过" : "已驳回");

    /// <summary>
    /// 将当前用户的待办审批任务转交给其他有效用户：校验任务为本人待处理、目标用户有效且非本人、且不是当前节点已有待办人，
    /// 服务会更新任务处理人、追加转交记录并通知新审批人。需要审批处理权限并记录“审批中心/转交审批”操作日志。
    /// </summary>
    /// <param name="id">待转交的审批任务主键。</param>
    /// <param name="request">转交参数，包含目标用户编号与可选转交说明。</param>
    /// <returns>统一成功响应，无返回数据。</returns>
    [HttpPost("tasks/{id:long}/transfer")]
    [Permission(PermissionCodes.Approval.Approve)]
    [OperationLog("审批中心", "转交审批")]
    public async Task<ApiResult<object?>> Transfer(long id, [FromBody] TransferTaskRequest request)
    {
        await _approvalService.TransferAsync(id, _currentUser.RequireUserId(), _currentUser.Account, _currentUser.Name, request);
        return ApiResult.Ok(null, "转交成功");
    }

    /// <summary>
    /// 为当前用户的待办审批任务加签：在当前节点追加一名新的审批人（保留原审批人任务），校验目标用户有效、非本人且未在该节点重复待办，
    /// 服务会创建新任务、追加加签记录并通知被加签人。需要审批处理权限并记录“审批中心/加签审批”操作日志。
    /// </summary>
    /// <param name="id">发起加签的审批任务主键。</param>
    /// <param name="request">加签参数，包含被加签用户编号与可选说明。</param>
    /// <returns>统一成功响应，无返回数据。</returns>
    [HttpPost("tasks/{id:long}/add-sign")]
    [Permission(PermissionCodes.Approval.Approve)]
    [OperationLog("审批中心", "加签审批")]
    public async Task<ApiResult<object?>> AddSign(long id, [FromBody] TransferTaskRequest request)
    {
        await _approvalService.AddSignAsync(id, _currentUser.RequireUserId(), _currentUser.Account, _currentUser.Name, request);
        return ApiResult.Ok(null, "加签成功");
    }

    /// <summary>
    /// 发布审批流程当前工作副本：草稿首次发布生成 v1，已发布流程内容变化时追加新版本并设为当前版本；
    /// 内容未变化时幂等返回当前版本。需要审批流程更新权限并记录“审批流程/发布流程”操作日志。
    /// </summary>
    /// <param name="id">审批流程主键。</param>
    /// <param name="request">发布请求，包含可选变更说明。</param>
    /// <returns>当前生效版本快照信息。</returns>
    [HttpPost("flows/{id:long}/publish")]
    [Permission(PermissionCodes.Approval.FlowUpdate)]
    [OperationLog("审批流程", "发布流程")]
    public async Task<ApiResult<ApprovalFlowVersionDto>> PublishFlow(long id, [FromBody] PublishApprovalFlowRequest? request)
        => ApiResult<ApprovalFlowVersionDto>.Ok(await _approvalService.PublishFlowAsync(id, request, _currentUser.Account), "发布成功");

    /// <summary>
    /// 查询指定审批流程的发布版本历史，按版本号倒序返回，用于查看发布记录与历史版本内容。需要审批流程列表权限。
    /// </summary>
    /// <param name="id">审批流程主键。</param>
    /// <returns>版本快照列表。</returns>
    [HttpGet("flows/{id:long}/versions")]
    [Permission(PermissionCodes.Approval.FlowList)]
    public async Task<ApiResult<List<ApprovalFlowVersionDto>>> GetFlowVersions(long id)
        => ApiResult<List<ApprovalFlowVersionDto>>.Ok(await _approvalService.GetFlowVersionsAsync(id));

    /// <summary>
    /// 查询指定审批流程某个历史版本的快照详情。需要审批流程列表权限。
    /// </summary>
    /// <param name="id">审批流程主键。</param>
    /// <param name="versionNo">版本号。</param>
    /// <returns>版本快照详情。</returns>
    [HttpGet("flows/{id:long}/versions/{versionNo:int}")]
    [Permission(PermissionCodes.Approval.FlowList)]
    public async Task<ApiResult<ApprovalFlowVersionDto>> GetFlowVersion(long id, int versionNo)
        => ApiResult<ApprovalFlowVersionDto>.Ok(await _approvalService.GetFlowVersionAsync(id, versionNo));

    /// <summary>
    /// 将审批流程回滚到指定历史版本：复制目标版本内容并追加生成新发布版本，不删除历史版本。
    /// 需要审批流程更新权限并记录“审批流程/回滚流程”操作日志。
    /// </summary>
    /// <param name="id">审批流程主键。</param>
    /// <param name="request">回滚请求，包含目标版本号与可选说明。</param>
    /// <returns>回滚后生成的新版本快照。</returns>
    [HttpPost("flows/{id:long}/rollback")]
    [Permission(PermissionCodes.Approval.FlowUpdate)]
    [OperationLog("审批流程", "回滚流程")]
    public async Task<ApiResult<ApprovalFlowVersionDto>> RollbackFlow(long id, [FromBody] RollbackApprovalFlowRequest request)
        => ApiResult<ApprovalFlowVersionDto>.Ok(await _approvalService.RollbackFlowAsync(id, request, _currentUser.Account), "回滚成功");

    /// <summary>
    /// 查询全部未删除的审批流程分类，按排序号升序返回。需要审批流程列表权限。
    /// </summary>
    /// <returns>流程分类列表。</returns>
    [HttpGet("categories")]
    [Permission(PermissionCodes.Approval.FlowList)]
    public async Task<ApiResult<List<ApprovalCategoryDto>>> GetCategories()
        => ApiResult<List<ApprovalCategoryDto>>.Ok(await _approvalService.GetCategoriesAsync());

    /// <summary>
    /// 新增审批流程分类：校验名称与编码唯一性，保存可见角色范围与排序。需要审批流程创建权限并记录操作日志。
    /// </summary>
    /// <param name="request">分类内容。</param>
    /// <returns>新建分类主键。</returns>
    [HttpPost("categories")]
    [Permission(PermissionCodes.Approval.FlowCreate)]
    [OperationLog("审批流程", "新增分类")]
    public async Task<ApiResult<long>> CreateCategory([FromBody] SaveApprovalCategoryRequest request)
        => ApiResult<long>.Ok(await _approvalService.CreateCategoryAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 编辑审批流程分类名称、编码、排序、状态与可见角色范围。需要审批流程更新权限并记录操作日志。
    /// </summary>
    /// <param name="id">分类主键。</param>
    /// <param name="request">分类内容。</param>
    /// <returns>统一成功响应。</returns>
    [HttpPut("categories/{id:long}")]
    [Permission(PermissionCodes.Approval.FlowUpdate)]
    [OperationLog("审批流程", "编辑分类")]
    public async Task<ApiResult<object?>> UpdateCategory(long id, [FromBody] SaveApprovalCategoryRequest request)
    {
        await _approvalService.UpdateCategoryAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    /// <summary>
    /// 删除审批流程分类：分类被流程引用时拒绝删除，否则逻辑删除。需要审批流程删除权限并记录操作日志。
    /// </summary>
    /// <param name="id">分类主键。</param>
    /// <returns>统一成功响应。</returns>
    [HttpDelete("categories/{id:long}")]
    [Permission(PermissionCodes.Approval.FlowDelete)]
    [OperationLog("审批流程", "删除分类")]
    public async Task<ApiResult<object?>> DeleteCategory(long id)
    {
        await _approvalService.DeleteCategoryAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }

    /// <summary>
    /// 暂停当前用户发起的审批中申请：暂停后审批任务不可处理，恢复后继续。需要审批实例创建权限并记录操作日志。
    /// </summary>
    /// <param name="id">审批实例主键。</param>
    /// <returns>统一成功响应。</returns>
    [HttpPost("instances/{id:long}/pause")]
    [Permission(PermissionCodes.Approval.InstanceCreate)]
    [OperationLog("审批中心", "暂停审批")]
    public async Task<ApiResult<object?>> PauseInstance(long id)
    {
        await _approvalService.PauseInstanceAsync(id, _currentUser.RequireUserId(), _currentUser.Name, _currentUser.Account, _currentUser.IsSuperAdmin);
        return ApiResult.Ok(null, "已暂停");
    }

    /// <summary>
    /// 恢复当前用户已暂停的审批申请。需要审批实例创建权限并记录操作日志。
    /// </summary>
    /// <param name="id">审批实例主键。</param>
    /// <returns>统一成功响应。</returns>
    [HttpPost("instances/{id:long}/resume")]
    [Permission(PermissionCodes.Approval.InstanceCreate)]
    [OperationLog("审批中心", "恢复审批")]
    public async Task<ApiResult<object?>> ResumeInstance(long id)
    {
        await _approvalService.ResumeInstanceAsync(id, _currentUser.RequireUserId(), _currentUser.Name, _currentUser.Account, _currentUser.IsSuperAdmin);
        return ApiResult.Ok(null, "已恢复");
    }

    /// <summary>
    /// 取消当前用户审批中或已暂停的申请：关闭待办并发布状态变更事件。需要审批实例创建权限并记录操作日志。
    /// </summary>
    /// <param name="id">审批实例主键。</param>
    /// <returns>统一成功响应。</returns>
    [HttpPost("instances/{id:long}/cancel")]
    [Permission(PermissionCodes.Approval.InstanceCreate)]
    [OperationLog("审批中心", "取消审批")]
    public async Task<ApiResult<object?>> CancelInstance(long id)
    {
        await _approvalService.CancelInstanceAsync(id, _currentUser.RequireUserId(), _currentUser.Name, _currentUser.Account, _currentUser.IsSuperAdmin);
        return ApiResult.Ok(null, "已取消");
    }

    /// <summary>
    /// 删除当前用户的审批申请：运行中或暂停的申请会先自动取消并留痕，随后软删除隐藏；已结束申请直接软删除。
    /// 需要审批实例创建权限并记录操作日志。
    /// </summary>
    /// <param name="id">审批实例主键。</param>
    /// <returns>统一成功响应。</returns>
    [HttpDelete("instances/{id:long}")]
    [Permission(PermissionCodes.Approval.InstanceCreate)]
    [OperationLog("审批中心", "删除审批申请")]
    public async Task<ApiResult<object?>> DeleteInstance(long id)
    {
        await _approvalService.DeleteInstanceAsync(id, _currentUser.RequireUserId(), _currentUser.Name, _currentUser.Account, _currentUser.IsSuperAdmin);
        return ApiResult.Ok(null, "删除成功");
    }

    /// <summary>
    /// 催办当前用户发起的审批申请：向全部待办审批人发送催办消息，同一实例 5 分钟内仅可催办一次。
    /// 需要审批实例创建权限并记录操作日志。
    /// </summary>
    /// <param name="id">审批实例主键。</param>
    /// <returns>被催办的待办人数。</returns>
    [HttpPost("instances/{id:long}/urge")]
    [Permission(PermissionCodes.Approval.InstanceCreate)]
    [OperationLog("审批中心", "催办审批")]
    public async Task<ApiResult<int>> UrgeInstance(long id)
        => ApiResult<int>.Ok(
            await _approvalService.UrgeAsync(id, _currentUser.RequireUserId(), _currentUser.Name, _currentUser.Account, _currentUser.IsSuperAdmin),
            "已发送催办");

    /// <summary>
    /// 新增审批评论：审批申请人、参与人或超级管理员可在审批实例下发表评论并附挂已上传文件。
    /// 需要审批实例列表权限并记录操作日志。
    /// </summary>
    /// <param name="id">审批实例主键。</param>
    /// <param name="request">评论内容与附件主键列表。</param>
    /// <returns>新增的评论信息。</returns>
    [HttpPost("instances/{id:long}/comments")]
    [Permission(PermissionCodes.Approval.InstanceList)]
    [OperationLog("审批中心", "新增评论")]
    public async Task<ApiResult<ApprovalCommentDto>> AddComment(long id, [FromBody] AddApprovalCommentRequest request)
        => ApiResult<ApprovalCommentDto>.Ok(
            await _approvalService.AddCommentAsync(id, _currentUser.RequireUserId(), _currentUser.Name, _currentUser.Account, _currentUser.IsSuperAdmin, request),
            "评论成功");

    /// <summary>
    /// 删除审批评论：仅评论作者本人或超级管理员可删除。需要审批实例列表权限并记录操作日志。
    /// </summary>
    /// <param name="commentId">评论主键。</param>
    /// <returns>统一成功响应。</returns>
    [HttpDelete("comments/{commentId:long}")]
    [Permission(PermissionCodes.Approval.InstanceList)]
    [OperationLog("审批中心", "删除评论")]
    public async Task<ApiResult<object?>> DeleteComment(long commentId)
    {
        await _approvalService.DeleteCommentAsync(commentId, _currentUser.RequireUserId(), _currentUser.Account, _currentUser.IsSuperAdmin);
        return ApiResult.Ok(null, "删除成功");
    }

    /// <summary>
    /// 查询当前用户相关的审批委托代理列表（本人设置的委托与委托给本人的记录），返回生效状态与时间段。
    /// 需要审批处理权限。
    /// </summary>
    /// <returns>委托代理列表。</returns>
    [HttpGet("delegations")]
    [Permission(PermissionCodes.Approval.Approve)]
    public async Task<ApiResult<List<ApprovalDelegationDto>>> GetMyDelegations()
        => ApiResult<List<ApprovalDelegationDto>>.Ok(await _approvalService.GetMyDelegationsAsync(_currentUser.RequireUserId()));

    /// <summary>
    /// 新增审批委托代理：委托人在有效时间段内将分配给自己的审批任务转由代理人处理。
    /// 需要审批处理权限并记录“审批中心/新增委托”操作日志。
    /// </summary>
    /// <param name="request">委托配置。</param>
    /// <returns>新建委托主键。</returns>
    [HttpPost("delegations")]
    [Permission(PermissionCodes.Approval.Approve)]
    [OperationLog("审批中心", "新增委托")]
    public async Task<ApiResult<long>> CreateDelegation([FromBody] SaveApprovalDelegationRequest request)
        => ApiResult<long>.Ok(
            await _approvalService.CreateDelegationAsync(request, _currentUser.RequireUserId(), _currentUser.Account, _currentUser.Name),
            "新增成功");

    /// <summary>
    /// 编辑当前用户本人设置的审批委托代理。需要审批处理权限并记录“审批中心/编辑委托”操作日志。
    /// </summary>
    /// <param name="id">委托主键。</param>
    /// <param name="request">委托配置。</param>
    /// <returns>统一成功响应。</returns>
    [HttpPut("delegations/{id:long}")]
    [Permission(PermissionCodes.Approval.Approve)]
    [OperationLog("审批中心", "编辑委托")]
    public async Task<ApiResult<object?>> UpdateDelegation(long id, [FromBody] SaveApprovalDelegationRequest request)
    {
        await _approvalService.UpdateDelegationAsync(id, request, _currentUser.RequireUserId(), _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    /// <summary>
    /// 删除当前用户本人设置的审批委托代理。需要审批处理权限并记录“审批中心/删除委托”操作日志。
    /// </summary>
    /// <param name="id">委托主键。</param>
    /// <returns>统一成功响应。</returns>
    [HttpDelete("delegations/{id:long}")]
    [Permission(PermissionCodes.Approval.Approve)]
    [OperationLog("审批中心", "删除委托")]
    public async Task<ApiResult<object?>> DeleteDelegation(long id)
    {
        await _approvalService.DeleteDelegationAsync(id, _currentUser.RequireUserId(), _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }

    /// <summary>
    /// 手动触发一次审批超时任务扫描：处理已到截止时间的待办任务（超时提醒一次或按节点配置自动通过/驳回），
    /// 供运维排查与自动化回归验证使用；后台定时扫描服务使用同一处理逻辑。需要审批流程更新权限并记录操作日志。
    /// </summary>
    /// <returns>本次处理的任务数量。</returns>
    [HttpPost("timeout/scan")]
    [Permission(PermissionCodes.Approval.FlowUpdate)]
    [OperationLog("审批中心", "扫描超时任务")]
    public async Task<ApiResult<int>> ScanTimeoutTasks()
        => ApiResult<int>.Ok(await _approvalService.ScanTimeoutTasksAsync(), "扫描完成");

    /// <summary>
    /// 查询发起流程中心数据：按关键字、分类与表单类型筛选当前用户可见的已发布启用流程，
    /// 返回流程总数、已发布数、表单类型统计与流程卡片列表（含分类与绑定表单名称）。需要发起流程中心权限。
    /// </summary>
    /// <param name="query">筛选条件。</param>
    /// <returns>发起流程中心聚合数据。</returns>
    [HttpGet("start-center")]
    [Permission(PermissionCodes.Approval.StartCenter)]
    public async Task<ApiResult<ApprovalStartCenterDto>> GetStartCenter([FromQuery] ApprovalStartCenterQuery query)
        => ApiResult<ApprovalStartCenterDto>.Ok(await _approvalService.GetStartCenterAsync(query));

    /// <summary>
    /// 分页查询当前用户已办任务（已通过或已驳回的任务），支持关键字与状态筛选，返回任务及实例扩展字段。
    /// 需要已办任务菜单权限。
    /// </summary>
    /// <param name="query">分页与筛选条件。</param>
    /// <returns>已办任务分页结果。</returns>
    [HttpGet("tasks/done")]
    [Permission(PermissionCodes.Approval.DoneList)]
    public async Task<ApiResult<PageResult<ApprovalTaskDto>>> GetMyDoneTasks([FromQuery] ApprovalInstanceQuery query)
        => ApiResult<PageResult<ApprovalTaskDto>>.Ok(await _approvalService.GetMyDoneTasksAsync(_currentUser.RequireUserId(), query));

    /// <summary>
    /// 分页查询抄送我的审批记录，支持按实例标题或流程名称关键字筛选，返回抄送节点与实例当前状态等信息。
    /// 需要抄送我的菜单权限。
    /// </summary>
    /// <param name="query">分页与筛选条件。</param>
    /// <returns>抄送记录分页结果。</returns>
    [HttpGet("cc/mine")]
    [Permission(PermissionCodes.Approval.CcList)]
    public async Task<ApiResult<PageResult<ApprovalCcDto>>> GetMyCc([FromQuery] ApprovalInstanceQuery query)
        => ApiResult<PageResult<ApprovalCcDto>>.Ok(await _approvalService.GetMyCcAsync(_currentUser.RequireUserId(), query));

    /// <summary>
    /// 查询当前登录用户的审批中心统计卡片数据（我发起的、待办、超时待办、已办与抄送数量），
    /// 仅返回本人统计数据，供独立审批列表页面顶部统计卡片展示。
    /// </summary>
    /// <returns>审批统计聚合数据。</returns>
    [HttpGet("stats/overview")]
    public async Task<ApiResult<ApprovalOverviewStatsDto>> GetOverviewStats()
        => ApiResult<ApprovalOverviewStatsDto>.Ok(await _approvalService.GetOverviewStatsAsync(_currentUser.RequireUserId()));
}
