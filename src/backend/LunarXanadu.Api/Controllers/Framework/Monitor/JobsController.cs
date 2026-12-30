// ------------------------------------------------------------
// 定时任务模块 API 控制器（路由前缀：api/system/jobs）。
// 负责定时任务的配置维护、处理器与 Cron 预览、执行日志查询、立即执行以及暂停/恢复；到期任务由后台调度器扫描执行。
// ------------------------------------------------------------
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers.Framework.Monitor;

/// <summary>
/// 定时任务模块的控制器，管理基于 Cron 表达式的后台定时任务。
/// 提供任务分页查询、处理器列表、Cron 下次执行时间预览、执行日志查询、详情查看、新增、编辑、删除、立即执行及暂停/恢复接口。
/// 到期任务由后台调度器按 NextRunTime 扫描并调用注册的任务处理器执行，本控制器允许具备权限的用户手动触发或调整任务状态；
/// 所有接口按定时任务权限码授权，增删改、立即执行与状态变更都会记录操作日志。
/// </summary>
[ApiController]
[Route("api/system/jobs")]
[Authorize]
public class JobsController : ControllerBase
{
    /// <summary>
    /// 定时任务业务服务：负责 Cron 解析与下次执行时间计算、任务处理器校验、任务配置与状态持久化，以及立即执行和记录执行日志。
    /// </summary>
    private readonly JobService _jobService;

    /// <summary>
    /// 当前请求的登录用户信息：创建、编辑、删除、暂停/恢复任务时提供操作账号，立即执行时作为本次执行的触发来源写入日志。
    /// </summary>
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：注入定时任务业务服务（任务配置、调度计算、手动执行与执行日志）和当前用户上下文（获取任务操作与立即执行的账号）。
    /// </summary>
    public JobsController(JobService jobService, ICurrentUser currentUser)
    {
        _jobService = jobService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 分页查询未删除的定时任务。query 可按启停状态 Status 过滤，Keyword 可模糊匹配任务名称、Cron 表达式、处理器或备注；
    /// 返回按 ID 倒序的任务分页列表，包含下次执行时间、上次执行时间、累计执行次数和当前状态，供后台任务管理列表展示。
    /// </summary>
    [HttpGet]
    [Permission(PermissionCodes.Job.List)]
    public async Task<ApiResult<PageResult<JobDto>>> GetPage([FromQuery] JobQuery query)
        => ApiResult<PageResult<JobDto>>.Ok(await _jobService.GetPageAsync(query));

    /// <summary>
    /// 查询应用启动时注册的全部定时任务处理器，返回处理器名称与说明，按名称排序；
    /// 用于新增或编辑任务时选择 Handler 并了解其用途，不访问数据库。
    /// </summary>
    [HttpGet("handlers")]
    [Permission(PermissionCodes.Job.List)]
    public async Task<ApiResult<List<TaskHandlerDto>>> GetHandlers()
        => ApiResult<List<TaskHandlerDto>>.Ok(await _jobService.GetHandlersAsync());

    /// <summary>
    /// 校验 Cron 表达式并预览未来执行时间。request.Cron 为待验证的 Cron 表达式；
    /// 服务层解析表达式并从当前时间起最多计算未来 5 次执行时间，若表达式无法解析或未来 5 年内没有任何可执行时间则抛出业务异常。
    /// 返回去除首尾空白后的 Cron 和下次执行时间列表，供任务编辑时即时确认调度配置是否正确。
    /// </summary>
    [HttpPost("cron/preview")]
    [Permission(PermissionCodes.Job.List)]
    public ApiResult<CronPreviewDto> PreviewCron([FromBody] CronPreviewRequest request)
        => ApiResult<CronPreviewDto>.Ok(_jobService.PreviewCron(request.Cron));

    /// <summary>
    /// 分页查询定时任务执行日志。query 可按任务 ID、执行状态 Status 过滤，Keyword 可模糊匹配任务名称、处理器、执行结果或错误信息；
    /// 返回按 ID 倒序的日志分页，包含开始/结束时间、耗时、成功状态、输出结果与错误文本，用于排查任务执行情况。
    /// </summary>
    [HttpGet("logs")]
    [Permission(PermissionCodes.Job.List)]
    public async Task<ApiResult<PageResult<JobLogDto>>> GetLogs([FromQuery] JobLogQuery query)
        => ApiResult<PageResult<JobLogDto>>.Ok(await _jobService.GetLogsAsync(query));

    /// <summary>
    /// 按 ID 查询单个未删除定时任务的完整配置，包括名称、Cron 表达式、处理器、Payload 参数、启停状态、
    /// 下次/上次执行时间、累计执行次数和备注；记录不存在或已删除时抛出 404 业务异常，供编辑任务时回显。
    /// </summary>
    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.Job.List)]
    public async Task<ApiResult<JobDto>> Get(long id)
        => ApiResult<JobDto>.Ok(await _jobService.GetAsync(id));

    /// <summary>
    /// 新增一个定时任务。request 包含任务名称、Cron 表达式、处理器、Payload 参数、启停状态和备注；
    /// 服务层校验 Handler 已注册且 Cron 可解析，状态为启用（1）时计算并写入下次执行时间，状态为暂停（0）时下次执行时间为空。
    /// 成功后返回新任务 ID，记录创建账号与时间，并写入“定时任务/新增任务”操作日志。
    /// </summary>
    [HttpPost]
    [Permission(PermissionCodes.Job.Create)]
    [OperationLog("定时任务", "新增任务")]
    public async Task<ApiResult<long>> Create([FromBody] SaveJobRequest request)
        => ApiResult<long>.Ok(await _jobService.CreateAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 编辑指定 ID 的定时任务。服务层重新校验处理器存在性与 Cron 表达式合法性，更新名称、Cron、处理器、Payload、备注与启停状态；
    /// 状态为启用时重新计算下次执行时间，暂停时清空下次执行时间，同时记录修改账号与时间。
    /// 成功后返回修改成功，并写入“定时任务/编辑任务”操作日志。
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
    /// 软删除指定 ID 的定时任务：写入删除标记，同时将任务状态置为暂停并清空下次执行时间，使其不再被后台调度器扫描执行；
    /// 已有历史执行日志不会被删除。成功后返回删除成功，并写入“定时任务/删除任务”操作日志。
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
    /// 立即执行指定 ID 的定时任务，不要求任务当前处于启用状态，也不会改动任务原有的下次执行时间；
    /// 服务层按任务的处理器与 Payload 同步执行一次，并记录一条触发来源为当前账号的执行日志。
    /// 返回本次执行日志（包含成功或失败状态、起止时间、耗时、结果输出与错误信息），并写入“定时任务/立即执行”操作日志。
    /// </summary>
    [HttpPost("{id:long}/run")]
    [Permission(PermissionCodes.Job.Run)]
    [OperationLog("定时任务", "立即执行")]
    public async Task<ApiResult<JobLogDto>> Run(long id)
        => ApiResult<JobLogDto>.Ok(await _jobService.RunAsync(id, _currentUser.Account), "执行完成");

    /// <summary>
    /// 暂停指定 ID 的定时任务：将状态置为 0 并清空下次执行时间，同时记录操作账号与修改时间，使后台调度器不再自动执行该任务；
    /// 不删除任务配置，后续可通过恢复接口重新启用。成功返回“已暂停”，并写入“定时任务/暂停任务”操作日志。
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
    /// 恢复已暂停的定时任务：将状态置为 1，并按任务的 Cron 表达式从当前时间重新计算下次执行时间，同时记录操作账号与修改时间；
    /// 若 Cron 表达式在未来 5 年内没有可执行时间，服务层会抛出业务异常且不改变任务状态。
    /// 成功返回“已恢复”，并写入“定时任务/恢复任务”操作日志。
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
