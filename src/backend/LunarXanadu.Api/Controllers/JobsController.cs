// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/JobsController.cs（Web API 控制器、中间件、过滤器与后台服务）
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
/// JobsController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/JobsController.cs）
/// </summary>
[ApiController]
[Route("api/system/jobs")]
[Authorize]
public class JobsController : ControllerBase
{
    private readonly JobService _jobService;
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：初始化 JobsController 实例及其依赖
    /// </summary>
    public JobsController(JobService jobService, ICurrentUser currentUser)
    {
        _jobService = jobService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 分页查询（JobsController.GetPage）
    /// </summary>
    [HttpGet]
    [Permission(PermissionCodes.Job.List)]
    public async Task<ApiResult<PageResult<JobDto>>> GetPage([FromQuery] JobQuery query)
        => ApiResult<PageResult<JobDto>>.Ok(await _jobService.GetPageAsync(query));

    /// <summary>
    /// 获取 Handlers（JobsController.GetHandlers）
    /// </summary>
    [HttpGet("handlers")]
    [Permission(PermissionCodes.Job.List)]
    public ApiResult<List<TaskHandlerDto>> GetHandlers()
        => ApiResult<List<TaskHandlerDto>>.Ok(_jobService.GetHandlers());

    /// <summary>
    /// 预览 Cron（JobsController.PreviewCron）
    /// </summary>
    [HttpPost("cron/preview")]
    [Permission(PermissionCodes.Job.List)]
    public ApiResult<CronPreviewDto> PreviewCron([FromBody] CronPreviewRequest request)
        => ApiResult<CronPreviewDto>.Ok(_jobService.PreviewCron(request.Cron));

    /// <summary>
    /// 获取日志（JobsController.GetLogs）
    /// </summary>
    [HttpGet("logs")]
    [Permission(PermissionCodes.Job.List)]
    public async Task<ApiResult<PageResult<JobLogDto>>> GetLogs([FromQuery] JobLogQuery query)
        => ApiResult<PageResult<JobLogDto>>.Ok(await _jobService.GetLogsAsync(query));

    /// <summary>
    /// 获取（JobsController.Get）
    /// </summary>
    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.Job.List)]
    public async Task<ApiResult<JobDto>> Get(long id)
        => ApiResult<JobDto>.Ok(await _jobService.GetAsync(id));

    /// <summary>
    /// 创建（JobsController.Create）
    /// </summary>
    [HttpPost]
    [Permission(PermissionCodes.Job.Create)]
    [OperationLog("定时任务", "新增任务")]
    public async Task<ApiResult<long>> Create([FromBody] SaveJobRequest request)
        => ApiResult<long>.Ok(await _jobService.CreateAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 更新（JobsController.Update）
    /// </summary>
    [HttpPut("{id:long}")]
    [Permission(PermissionCodes.Job.Update)]
    [OperationLog("定时任务", "编辑任务")]
    public async Task<ApiResult<object?>> Update(long id, [FromBody] SaveJobRequest request)
    {
        await _jobService.UpdateAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    /// <summary>
    /// 删除（JobsController.Delete）
    /// </summary>
    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.Job.Delete)]
    [OperationLog("定时任务", "删除任务")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _jobService.DeleteAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }

    /// <summary>
    /// 运行（JobsController.Run）
    /// </summary>
    [HttpPost("{id:long}/run")]
    [Permission(PermissionCodes.Job.Run)]
    [OperationLog("定时任务", "立即执行")]
    public async Task<ApiResult<JobLogDto>> Run(long id)
        => ApiResult<JobLogDto>.Ok(await _jobService.RunAsync(id, _currentUser.Account), "执行完成");

    /// <summary>
    /// 处理 Pause 相关业务逻辑（JobsController.Pause）
    /// </summary>
    [HttpPost("{id:long}/pause")]
    [Permission(PermissionCodes.Job.Update)]
    [OperationLog("定时任务", "暂停任务")]
    public async Task<ApiResult<object?>> Pause(long id)
    {
        await _jobService.SetStatusAsync(id, 0, _currentUser.Account);
        return ApiResult.Ok(null, "已暂停");
    }

    /// <summary>
    /// 处理 Resume 相关业务逻辑（JobsController.Resume）
    /// </summary>
    [HttpPost("{id:long}/resume")]
    [Permission(PermissionCodes.Job.Update)]
    [OperationLog("定时任务", "恢复任务")]
    public async Task<ApiResult<object?>> Resume(long id)
    {
        await _jobService.SetStatusAsync(id, 1, _currentUser.Account);
        return ApiResult.Ok(null, "已恢复");
    }
}
