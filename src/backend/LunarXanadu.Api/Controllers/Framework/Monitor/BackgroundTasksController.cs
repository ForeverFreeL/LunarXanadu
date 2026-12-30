// 后台任务监控控制器：面向系统监控模块提供后台任务队列的分页查询、处理器清单、任务详情、手动创建、取消与重试接口。
// 控制器负责权限校验、提取当前操作账号并包装统一响应；任务持久化、入队、处理器校验及取消/重试状态流转由 BackgroundTaskService 完成。
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers.Framework.Monitor;

/// <summary>
/// 后台任务监控控制器，挂载在 <c>api/monitor/tasks</c> 路由下，所有接口要求登录。
/// 用于查看系统异步任务队列（排队、执行中、成功、失败、已取消）及其入参、结果与错误，列出可用的任务处理器，
/// 并支持按处理器类型创建新任务、取消排队任务以及将失败或已取消的任务重新入队；写操作需要对应任务队列权限并记录操作日志。
/// </summary>
[ApiController]
[Route("api/monitor/tasks")]
[Authorize]
public class BackgroundTasksController : ControllerBase
{
    // 后台任务应用服务：维护任务记录、校验任务类型对应的 ITaskHandler、写入后台队列，并执行取消（仅排队中）与失败/取消后的重试入队。
    private readonly BackgroundTaskService _taskService;
    // 当前登录用户上下文：为创建、取消、重试任务提供操作人账号，写入任务的 CreateBy/UpdateBy 审计字段。
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 注入后台任务应用服务与当前登录用户上下文：任务服务负责队列落库、状态流转和处理器校验，用户上下文提供操作人账号用于审计。
    /// </summary>
    /// <param name="taskService">后台任务队列管理与状态流转应用服务。</param>
    /// <param name="currentUser">当前请求用户上下文，提供操作人账号。</param>
    public BackgroundTasksController(BackgroundTaskService taskService, ICurrentUser currentUser)
    {
        _taskService = taskService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 分页查询后台任务列表，支持按任务状态（0 排队、1 执行中、2 成功、3 失败、4 已取消）与任务类型筛选，
    /// 并可用关键字匹配任务类型、负载内容或创建人，结果按编号倒序排列。需要任务队列列表权限。
    /// </summary>
    /// <param name="query">分页与筛选参数，包含状态、任务类型、关键字、页码和每页条数。</param>
    /// <returns>后台任务分页结果，包含任务状态、重试次数、结果、错误与起止时间。</returns>
    [HttpGet]
    [Permission(PermissionCodes.TaskQueue.List)]
    public async Task<ApiResult<PageResult<BackgroundTaskDto>>> GetPage([FromQuery] BackgroundTaskQuery query)
        => ApiResult<PageResult<BackgroundTaskDto>>.Ok(await _taskService.GetPageAsync(query));

    /// <summary>
    /// 获取系统已注册的后台任务处理器清单：返回每个 ITaskHandler 的名称与说明，按名称排序，
    /// 供创建任务页面选择合法的任务类型。需要任务队列列表权限。
    /// </summary>
    /// <returns>任务处理器列表，包含处理器名称与描述。</returns>
    [HttpGet("handlers")]
    [Permission(PermissionCodes.TaskQueue.List)]
    public async Task<ApiResult<List<TaskHandlerDto>>> GetHandlers()
        => ApiResult<List<TaskHandlerDto>>.Ok(await _taskService.GetHandlersAsync());

    /// <summary>
    /// 查询单个后台任务的执行详情：根据任务编号返回任务类型、负载、状态、重试次数、执行结果、错误信息及开始/结束时间；
    /// 任务不存在或已删除时服务返回业务异常。需要任务队列列表权限。
    /// </summary>
    /// <param name="id">后台任务主键。</param>
    /// <returns>后台任务详情。</returns>
    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.TaskQueue.List)]
    public async Task<ApiResult<BackgroundTaskDto>> Get(long id)
        => ApiResult<BackgroundTaskDto>.Ok(await _taskService.GetAsync(id));

    /// <summary>
    /// 手动创建一个后台任务：校验 TaskType 必须是已注册的处理器名称，将任务以排队状态（0）写入数据库并投入后台任务队列，
    /// 当前登录账号记为创建人。需要任务队列创建权限并记录“后台任务/创建任务”操作日志。
    /// </summary>
    /// <param name="request">创建参数，包含任务类型（处理器名称）和可选的任务负载内容。</param>
    /// <returns>新创建的后台任务主键。</returns>
    [HttpPost]
    [Permission(PermissionCodes.TaskQueue.Create)]
    [OperationLog("后台任务", "创建任务")]
    public async Task<ApiResult<long>> Create([FromBody] CreateBackgroundTaskRequest request)
        => ApiResult<long>.Ok(await _taskService.CreateAsync(request, _currentUser.Account), "已加入队列");

    /// <summary>
    /// 取消排队中的后台任务：仅状态为排队（0）的任务允许取消，执行中的任务无法取消；服务将任务状态改为已取消（4）、
    /// 记录完成时间与操作人。需要任务队列取消权限并记录“后台任务/取消任务”操作日志。
    /// </summary>
    /// <param name="id">待取消的后台任务主键。</param>
    /// <returns>统一成功响应，无返回数据。</returns>
    [HttpPost("{id:long}/cancel")]
    [Permission(PermissionCodes.TaskQueue.Cancel)]
    [OperationLog("后台任务", "取消任务")]
    public async Task<ApiResult<object?>> Cancel(long id)
    {
        await _taskService.CancelAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "已取消");
    }

    /// <summary>
    /// 重新入队失败或已取消的后台任务：仅状态为失败（3）或已取消（4）的任务允许重试，服务会清空上次执行结果、错误与起止时间，
    /// 将状态重置为排队（0）并重新投入后台任务队列，记录操作人账号。需要任务队列重试权限并记录“后台任务/重试任务”操作日志。
    /// </summary>
    /// <param name="id">需要重试的后台任务主键。</param>
    /// <returns>统一成功响应，无返回数据。</returns>
    [HttpPost("{id:long}/retry")]
    [Permission(PermissionCodes.TaskQueue.Retry)]
    [OperationLog("后台任务", "重试任务")]
    public async Task<ApiResult<object?>> Retry(long id)
    {
        await _taskService.RetryAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "已重新入队");
    }
}
