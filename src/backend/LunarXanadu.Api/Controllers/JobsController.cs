using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

[ApiController]
[Route("api/system/jobs")]
[Authorize]
public class JobsController : ControllerBase
{
    private readonly JobService _jobService;
    private readonly ICurrentUser _currentUser;

    public JobsController(JobService jobService, ICurrentUser currentUser)
    {
        _jobService = jobService;
        _currentUser = currentUser;
    }

    [HttpGet]
    [Permission(PermissionCodes.Job.List)]
    public async Task<ApiResult<PageResult<JobDto>>> GetPage([FromQuery] JobQuery query)
        => ApiResult<PageResult<JobDto>>.Ok(await _jobService.GetPageAsync(query));

    [HttpGet("handlers")]
    [Permission(PermissionCodes.Job.List)]
    public ApiResult<List<TaskHandlerDto>> GetHandlers()
        => ApiResult<List<TaskHandlerDto>>.Ok(_jobService.GetHandlers());

    [HttpPost("cron/preview")]
    [Permission(PermissionCodes.Job.List)]
    public ApiResult<CronPreviewDto> PreviewCron([FromBody] CronPreviewRequest request)
        => ApiResult<CronPreviewDto>.Ok(_jobService.PreviewCron(request.Cron));

    [HttpGet("logs")]
    [Permission(PermissionCodes.Job.List)]
    public async Task<ApiResult<PageResult<JobLogDto>>> GetLogs([FromQuery] JobLogQuery query)
        => ApiResult<PageResult<JobLogDto>>.Ok(await _jobService.GetLogsAsync(query));

    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.Job.List)]
    public async Task<ApiResult<JobDto>> Get(long id)
        => ApiResult<JobDto>.Ok(await _jobService.GetAsync(id));

    [HttpPost]
    [Permission(PermissionCodes.Job.Create)]
    [OperationLog("定时任务", "新增任务")]
    public async Task<ApiResult<long>> Create([FromBody] SaveJobRequest request)
        => ApiResult<long>.Ok(await _jobService.CreateAsync(request, _currentUser.Account), "新增成功");

    [HttpPut("{id:long}")]
    [Permission(PermissionCodes.Job.Update)]
    [OperationLog("定时任务", "编辑任务")]
    public async Task<ApiResult<object?>> Update(long id, [FromBody] SaveJobRequest request)
    {
        await _jobService.UpdateAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.Job.Delete)]
    [OperationLog("定时任务", "删除任务")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _jobService.DeleteAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }

    [HttpPost("{id:long}/run")]
    [Permission(PermissionCodes.Job.Run)]
    [OperationLog("定时任务", "立即执行")]
    public async Task<ApiResult<JobLogDto>> Run(long id)
        => ApiResult<JobLogDto>.Ok(await _jobService.RunAsync(id, _currentUser.Account), "执行完成");

    [HttpPost("{id:long}/pause")]
    [Permission(PermissionCodes.Job.Update)]
    [OperationLog("定时任务", "暂停任务")]
    public async Task<ApiResult<object?>> Pause(long id)
    {
        await _jobService.SetStatusAsync(id, 0, _currentUser.Account);
        return ApiResult.Ok(null, "已暂停");
    }

    [HttpPost("{id:long}/resume")]
    [Permission(PermissionCodes.Job.Update)]
    [OperationLog("定时任务", "恢复任务")]
    public async Task<ApiResult<object?>> Resume(long id)
    {
        await _jobService.SetStatusAsync(id, 1, _currentUser.Account);
        return ApiResult.Ok(null, "已恢复");
    }
}
