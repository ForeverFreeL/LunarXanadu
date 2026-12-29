using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

[ApiController]
[Route("api/monitor/tasks")]
[Authorize]
public class BackgroundTasksController : ControllerBase
{
    private readonly BackgroundTaskService _taskService;
    private readonly ICurrentUser _currentUser;

    public BackgroundTasksController(BackgroundTaskService taskService, ICurrentUser currentUser)
    {
        _taskService = taskService;
        _currentUser = currentUser;
    }

    [HttpGet]
    [Permission(PermissionCodes.TaskQueue.List)]
    public async Task<ApiResult<PageResult<BackgroundTaskDto>>> GetPage([FromQuery] BackgroundTaskQuery query)
        => ApiResult<PageResult<BackgroundTaskDto>>.Ok(await _taskService.GetPageAsync(query));

    [HttpGet("handlers")]
    [Permission(PermissionCodes.TaskQueue.List)]
    public ApiResult<List<TaskHandlerDto>> GetHandlers()
        => ApiResult<List<TaskHandlerDto>>.Ok(_taskService.GetHandlers());

    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.TaskQueue.List)]
    public async Task<ApiResult<BackgroundTaskDto>> Get(long id)
        => ApiResult<BackgroundTaskDto>.Ok(await _taskService.GetAsync(id));

    [HttpPost]
    [Permission(PermissionCodes.TaskQueue.Create)]
    [OperationLog("后台任务", "创建任务")]
    public async Task<ApiResult<long>> Create([FromBody] CreateBackgroundTaskRequest request)
        => ApiResult<long>.Ok(await _taskService.CreateAsync(request, _currentUser.Account), "已加入队列");

    [HttpPost("{id:long}/cancel")]
    [Permission(PermissionCodes.TaskQueue.Cancel)]
    [OperationLog("后台任务", "取消任务")]
    public async Task<ApiResult<object?>> Cancel(long id)
    {
        await _taskService.CancelAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "已取消");
    }

    [HttpPost("{id:long}/retry")]
    [Permission(PermissionCodes.TaskQueue.Retry)]
    [OperationLog("后台任务", "重试任务")]
    public async Task<ApiResult<object?>> Retry(long id)
    {
        await _taskService.RetryAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "已重新入队");
    }
}
