// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/BackgroundTasksController.cs（Web API 控制器、中间件、过滤器与后台服务）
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
/// BackgroundTasksController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/BackgroundTasksController.cs）
/// </summary>
[ApiController]
[Route("api/monitor/tasks")]
[Authorize]
public class BackgroundTasksController : ControllerBase
{
    private readonly BackgroundTaskService _taskService;
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：初始化 BackgroundTasksController 实例及其依赖
    /// </summary>
    public BackgroundTasksController(BackgroundTaskService taskService, ICurrentUser currentUser)
    {
        _taskService = taskService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 分页查询（BackgroundTasksController.GetPage）
    /// </summary>
    [HttpGet]
    [Permission(PermissionCodes.TaskQueue.List)]
    public async Task<ApiResult<PageResult<BackgroundTaskDto>>> GetPage([FromQuery] BackgroundTaskQuery query)
        => ApiResult<PageResult<BackgroundTaskDto>>.Ok(await _taskService.GetPageAsync(query));

    /// <summary>
    /// 获取 Handlers（BackgroundTasksController.GetHandlers）
    /// </summary>
    [HttpGet("handlers")]
    [Permission(PermissionCodes.TaskQueue.List)]
    public ApiResult<List<TaskHandlerDto>> GetHandlers()
        => ApiResult<List<TaskHandlerDto>>.Ok(_taskService.GetHandlers());

    /// <summary>
    /// 获取（BackgroundTasksController.Get）
    /// </summary>
    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.TaskQueue.List)]
    public async Task<ApiResult<BackgroundTaskDto>> Get(long id)
        => ApiResult<BackgroundTaskDto>.Ok(await _taskService.GetAsync(id));

    /// <summary>
    /// 创建（BackgroundTasksController.Create）
    /// </summary>
    [HttpPost]
    [Permission(PermissionCodes.TaskQueue.Create)]
    [OperationLog("后台任务", "创建任务")]
    public async Task<ApiResult<long>> Create([FromBody] CreateBackgroundTaskRequest request)
        => ApiResult<long>.Ok(await _taskService.CreateAsync(request, _currentUser.Account), "已加入队列");

    /// <summary>
    /// 取消（BackgroundTasksController.Cancel）
    /// </summary>
    [HttpPost("{id:long}/cancel")]
    [Permission(PermissionCodes.TaskQueue.Cancel)]
    [OperationLog("后台任务", "取消任务")]
    public async Task<ApiResult<object?>> Cancel(long id)
    {
        await _taskService.CancelAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "已取消");
    }

    /// <summary>
    /// 重试（BackgroundTasksController.Retry）
    /// </summary>
    [HttpPost("{id:long}/retry")]
    [Permission(PermissionCodes.TaskQueue.Retry)]
    [OperationLog("后台任务", "重试任务")]
    public async Task<ApiResult<object?>> Retry(long id)
    {
        await _taskService.RetryAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "已重新入队");
    }
}
