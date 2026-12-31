// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/Monitor/JobService.cs
// 主要职责：负责定时任务的增删改查、启停切换、Cron 表达式校验与未来执行时间预览、
//           手动立即执行、到期任务调度、执行日志记录以及任务执行事件发布；
//           任务通过名称路由到已注册的 ITaskHandler 处理器执行。
// ------------------------------------------------------------
using Microsoft.Extensions.Logging;
using SqlSugar;
using LunarXanadu.Application.Common;
using LunarXanadu.Application.Services.Framework.Auth;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Framework.Monitor;

/// <summary>
/// 定时任务应用服务：管理 sys_job 定时任务的创建、更新、软删除、启停、Cron 预览与手动执行，
/// 并负责按 NextRunTime 扫描到期任务进行调度；每次执行都会写入 sys_job_log 日志、
/// 更新任务运行统计与下次执行时间，并通过事件总线发布 JobExecutedEvent。
/// 任务处理器按名称（忽略大小写）从已注册的 ITaskHandler 集合中解析。
/// </summary>
public class JobService
{
    /// <summary>SqlSugar 数据库客户端，用于读写定时任务与执行日志表。</summary>
    private readonly ISqlSugarClient _db;

    /// <summary>进程内事件总线，用于在任务执行结束后发布 JobExecutedEvent。</summary>
    private readonly IEventBus _eventBus;

    /// <summary>日志记录器，用于在发布任务执行事件失败时输出告警。</summary>
    private readonly ILogger<JobService> _logger;

    /// <summary>任务处理器注册表：内置处理器由依赖注入提供，插件处理器由动态目录登记，统一提供列表、元数据与实例解析。</summary>
    private readonly TaskHandlerRegistry _registry;

    /// <summary>任务处理器使用守卫：统一校验处理器存在性、JSON 参数结构、高风险权限与 workflow 子步骤权限。</summary>
    private readonly TaskHandlerGuardService _guard;

    /// <summary>自定义任务处理器服务：合并页面配置的处理器到列表，并在执行时按参数模板渲染后委托基础执行器。</summary>
    private readonly CustomJobHandlerService _customHandlers;
    /// <summary>数据权限服务：定时任务按角色数据范围进行创建人/创建机构维度的行级过滤与单条访问校验。</summary>
    private readonly DataScopeService _dataScopeService;
    /// <summary>当前登录用户上下文：提供用户主键用于数据权限范围计算。</summary>
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 注入数据库客户端、事件总线、日志器、任务处理器注册表、使用守卫、自定义任务处理器服务、
    /// 数据权限服务与当前登录用户上下文；处理器实例、插件目录与页面自定义处理器由注册表及自定义服务统一解析，
    /// 校验失败时抛出业务异常；后台调度扫描方法不调用需登录的数据权限查询。
    /// </summary>
    public JobService(
        ISqlSugarClient db,
        IEventBus eventBus,
        ILogger<JobService> logger,
        TaskHandlerRegistry registry,
        TaskHandlerGuardService guard,
        CustomJobHandlerService customHandlers,
        DataScopeService dataScopeService,
        ICurrentUser currentUser)
    {
        _db = db;
        _eventBus = eventBus;
        _logger = logger;
        _registry = registry;
        _guard = guard;
        _customHandlers = customHandlers;
        _dataScopeService = dataScopeService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 返回所有可用的定时任务处理器元数据（内置 + 插件 + 页面配置的自定义处理器），按名称升序排序，
    /// 包含分类、风险等级、参数示例与动态表单字段定义，供管理端配置定时任务。
    /// </summary>
    /// <returns>任务处理器 DTO 列表。</returns>
    public async Task<List<TaskHandlerDto>> GetHandlersAsync()
    {
        var result = _registry.GetHandlers();
        var names = result.Select(x => x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var custom in await _customHandlers.GetEnabledHandlersAsync())
        {
            // 若插件后安装导致名称冲突，以内置/插件处理器为准，避免同一名称出现两个不同执行逻辑。
            if (names.Add(custom.Name))
            {
                result.Add(custom);
            }
        }

        return result.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// 校验并预览 Cron 表达式：使用 5 段 Cron 解析器校验表达式合法性（格式错误会抛出业务异常），
    /// 从当前时间起最多推算未来 5 次执行时间；若未来 5 年内没有任何可执行时间点则抛出业务异常，
    /// 成功时返回去除首尾空白的表达式文本与执行时间列表。
    /// </summary>
    /// <param name="cron">待校验的 5 段 Cron 表达式（分 时 日 月 周）。</param>
    /// <returns>Cron 预览结果，包含规范化表达式与未来执行时间。</returns>
    public CronPreviewDto PreviewCron(string cron)
    {
        var schedule = CronSchedule.Parse(cron);
        schedule.GetNextOccurrence(DateTime.Now, 5, out var nextRuns);
        if (nextRuns.Count == 0)
        {
            throw new BusinessException("Cron 表达式在未来 5 年内没有可执行时间");
        }

        return new CronPreviewDto
        {
            Cron = cron.Trim(),
            NextRuns = nextRuns
        };
    }

    /// <summary>
    /// 分页查询未删除的定时任务：支持按启用状态筛选，以及按任务名称、Cron 表达式、
    /// 处理器名称或备注关键字模糊搜索，结果按主键倒序返回并映射为 DTO。
    /// </summary>
    /// <param name="query">定时任务分页、状态与关键字查询条件。</param>
    /// <returns>当前页定时任务 DTO 列表及总条数。</returns>
    public async Task<PageResult<JobDto>> GetPageAsync(JobQuery query)
    {
        var keyword = query.Keyword?.Trim();
        var userId = _currentUser.RequireUserId();
        // 读取当前角色在定时任务接口上的生效数据范围（支持角色接口级覆盖），按创建人/创建机构快照过滤任务列表。
        var scope = await _dataScopeService.GetUserScopeAsync(userId, DataScopeApiCatalog.JobList);
        RefAsync<int> total = 0;
        var list = await _db.Queryable<SysJob>()
            .Where(x => !x.IsDeleted)
            .WhereIF(query.Status.HasValue, x => x.Status == query.Status!.Value)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x =>
                x.Name.Contains(keyword!) ||
                x.Cron.Contains(keyword!) ||
                x.Handler.Contains(keyword!) ||
                (x.Remark != null && x.Remark.Contains(keyword!)))
            // 通用行级数据权限：按创建人主键与创建时机构快照过滤定时任务，避免越权管理他人任务。
            .ApplyDataScope(scope, userId)
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);

        return new PageResult<JobDto>
        {
            Items = list.Select(ToDto).ToList(),
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

    /// <summary>
    /// 按主键查询未删除的定时任务详情并返回 DTO；任务不存在或已删除时抛出 404 业务异常。
    /// </summary>
    /// <param name="id">定时任务主键。</param>
    /// <returns>定时任务 DTO。</returns>
    public async Task<JobDto> GetAsync(long id) => ToDto(await FindAsync(id));

    /// <summary>
    /// 新增定时任务：校验处理器已注册并解析 Cron 表达式合法性，清洗名称、Cron、处理器、负载与备注文本；
    /// 仅当请求状态为 1 时启用任务并计算当前时间之后的下次执行时间（5 年内无可执行时间会抛业务异常），
    /// 否则保存为暂停状态且 NextRunTime 为空；运行次数初始化为 0 并记录创建人、创建时间后返回主键。
    /// </summary>
    /// <param name="request">保存定时任务请求，包含名称、Cron、处理器、负载、状态与备注。</param>
    /// <param name="account">创建人账号。</param>
    /// <returns>新建定时任务的主键编号。</returns>
    public async Task<long> CreateAsync(SaveJobRequest request, string account)
    {
        // 保存前统一校验处理器存在性、JSON 参数必填字段与高风险权限（含 workflow 子步骤递归校验）。
        await _guard.EnsureCanUseAsync(request.Handler, request.Payload);
        var schedule = NormalizeSchedule(request);
        var now = DateTime.Now;
        // 仅 status 为 1 视为启用，其余值统一归一化为 0（暂停）。
        var status = request.Status == 1 ? 1 : 0;
        var entity = new SysJob
        {
            Name = request.Name.Trim(),
            ScheduleType = schedule.ScheduleType,
            IntervalSeconds = schedule.IntervalSeconds,
            Cron = schedule.Cron,
            Handler = request.Handler.Trim(),
            Payload = NormalizeText(request.Payload),
            Status = status,
            // 启用任务必须预先算出下次执行时间；暂停任务不参与调度，清空 NextRunTime。
            NextRunTime = status == 1 ? RequireNextRun(schedule.ScheduleType, schedule.Cron, schedule.IntervalSeconds, now) : null,
            RunCount = 0,
            Remark = NormalizeText(request.Remark),
            CreateBy = account,
            CreateTime = now
        };
        return await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
    }

    /// <summary>
    /// 更新定时任务：先按主键加载未删除任务，校验处理器与 Cron 后覆盖名称、Cron、处理器、
    /// 负载、启用状态与备注；启用时按当前时间重新计算 NextRunTime（5 年内无执行时间会抛业务异常），
    /// 暂停时清空 NextRunTime；同时记录更新人与更新时间，不修改运行次数与上次执行时间等统计字段。
    /// </summary>
    /// <param name="id">要更新的定时任务主键。</param>
    /// <param name="request">保存定时任务请求。</param>
    /// <param name="account">执行更新操作的操作人账号。</param>
    public async Task UpdateAsync(long id, SaveJobRequest request, string account)
    {
        var entity = await FindAsync(id);
        // 编辑时重新执行与新增一致的处理器、参数与高风险权限校验，防止通过修改参数绕过创建限制。
        await _guard.EnsureCanUseAsync(request.Handler, request.Payload);
        var schedule = NormalizeSchedule(request);
        var now = DateTime.Now;
        var status = request.Status == 1 ? 1 : 0;
        entity.Name = request.Name.Trim();
        entity.ScheduleType = schedule.ScheduleType;
        entity.IntervalSeconds = schedule.IntervalSeconds;
        entity.Cron = schedule.Cron;
        entity.Handler = request.Handler.Trim();
        entity.Payload = NormalizeText(request.Payload);
        entity.Status = status;
        // 每次修改调度配置或状态都按当前时间重新校准下次执行时间，避免沿用旧计划。
        entity.NextRunTime = status == 1 ? RequireNextRun(schedule.ScheduleType, schedule.Cron, schedule.IntervalSeconds, now) : null;
        entity.Remark = NormalizeText(request.Remark);
        entity.UpdateBy = account;
        entity.UpdateTime = now;
        await _db.Updateable(entity).ExecuteCommandAsync();
    }

    /// <summary>
    /// 软删除定时任务：确认任务存在后设置 IsDeleted 为 true、状态置为 0（暂停）并清空 NextRunTime，
    /// 同时记录操作人与更新时间；不物理删除任务及其历史执行日志。
    /// </summary>
    /// <param name="id">要删除的定时任务主键。</param>
    /// <param name="account">执行删除操作的操作人账号。</param>
    public async Task DeleteAsync(long id, string account)
    {
        _ = await FindAsync(id);
        if (!DeleteModeContext.UseSoftDelete)
        {
            await _db.Deleteable<SysJob>().Where(x => x.Id == id).ExecuteCommandAsync();
            return;
        }
        await _db.Updateable<SysJob>()
            .SetColumns(x => new SysJob
            {
                IsDeleted = true,
                Status = 0,
                NextRunTime = null,
                UpdateBy = account,
                UpdateTime = DateTime.Now
            })
            .Where(x => x.Id == id && !x.IsDeleted)
            .ExecuteCommandAsync();
    }

    /// <summary>
    /// 启用或暂停定时任务：status 为 1 视为启用，否则视为暂停；启用时会重新解析任务 Cron
    /// 并计算当前时间之后的下次执行时间，若未来 5 年内无可执行时间则抛出业务异常；
    /// 暂停时清空 NextRunTime，随后保存状态、操作人与更新时间。
    /// </summary>
    /// <param name="id">定时任务主键。</param>
    /// <param name="status">目标状态，1 为启用，其余值视为暂停。</param>
    /// <param name="account">执行状态切换的操作人账号。</param>
    public async Task SetStatusAsync(long id, int status, string account)
    {
        var entity = await FindAsync(id);
        var target = status == 1 ? 1 : 0;
        DateTime? nextRunTime = null;
        if (target == 1)
        {
            // 启用前按当前调度配置（Cron 或固定间隔）重新计算下次执行时间，防止使用已失效或非法的计划。
            nextRunTime = RequireNextRun(entity.ScheduleType, entity.Cron, entity.IntervalSeconds, DateTime.Now);
        }

        entity.Status = target;
        entity.NextRunTime = nextRunTime;
        entity.UpdateBy = account;
        entity.UpdateTime = DateTime.Now;
        await _db.Updateable(entity).ExecuteCommandAsync();
    }

    /// <summary>
    /// 手动立即执行指定定时任务：按主键查找未删除任务后走统一执行流程，触发人记录为当前操作人账号，
    /// 且不推进任务的 NextRunTime；执行结果会生成一条 SysJobLog 并同步更新任务运行统计，返回日志 DTO。
    /// </summary>
    /// <param name="id">要执行的定时任务主键。</param>
    /// <param name="account">手动触发操作人账号，写入执行日志的触发人字段。</param>
    /// <param name="cancellationToken">传递给任务处理器的取消令牌。</param>
    /// <returns>本次执行生成的定时任务日志 DTO。</returns>
    public async Task<JobLogDto> RunAsync(long id, string account, CancellationToken cancellationToken = default)
    {
        var job = await FindAsync(id);
        // 手动执行前同样校验当前操作人是否具备该高风险处理器的使用权限。
        await _guard.EnsureCanUseAsync(job.Handler, job.Payload);
        // nextRunTime 传 null 表示手动触发不改变任务原有的下次调度时间。
        var log = await ExecuteJobAsync(job, account, null, cancellationToken);
        return ToLogDto(log);
    }

    /// <summary>
    /// 分页查询未删除的定时任务执行日志：支持按任务编号与执行状态筛选，
    /// 以及按任务名称、处理器、执行结果或错误信息关键字模糊搜索，结果按主键倒序返回 DTO。
    /// </summary>
    /// <param name="query">执行日志分页、任务、状态与关键字查询条件。</param>
    /// <returns>当前页执行日志 DTO 列表及总条数。</returns>
    public async Task<PageResult<JobLogDto>> GetLogsAsync(JobLogQuery query)
    {
        var keyword = query.Keyword?.Trim();
        var userId = _currentUser.RequireUserId();
        var scope = await _dataScopeService.GetUserScopeAsync(userId, DataScopeApiCatalog.JobList);
        List<long>? scopedJobIds = null;
        if (!scope.AllData)
        {
            // 非全部数据范围时先计算可见任务主键集合，再据此过滤执行日志，防止通过日志接口查看他人任务内容。
            scopedJobIds = await _db.Queryable<SysJob>()
                .ApplyDataScope(scope, userId)
                .Select(x => x.Id)
                .ToListAsync();
            if (scopedJobIds.Count == 0)
            {
                return new PageResult<JobLogDto>
                {
                    Items = [],
                    Total = 0,
                    PageIndex = query.NormalizedPageIndex,
                    PageSize = query.NormalizedPageSize
                };
            }
        }

        RefAsync<int> total = 0;
        var list = await _db.Queryable<SysJobLog>()
            .Where(x => !x.IsDeleted)
            .WhereIF(query.JobId.HasValue, x => x.JobId == query.JobId!.Value)
            .WhereIF(scopedJobIds is not null, x => scopedJobIds!.Contains(x.JobId))
            .WhereIF(query.Status.HasValue, x => x.Status == query.Status!.Value)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x =>
                x.JobName.Contains(keyword!) ||
                x.Handler.Contains(keyword!) ||
                (x.Result != null && x.Result.Contains(keyword!)) ||
                (x.Error != null && x.Error.Contains(keyword!)))
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);

        return new PageResult<JobLogDto>
        {
            Items = list.Select(ToLogDto).ToList(),
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

    /// <summary>
    /// 扫描并执行已到期的启用定时任务：查询未删除、状态为启用、NextRunTime 非空且不晚于当前时间的任务，
    /// 按 NextRunTime 升序最多取 20 条；逐条重新解析 Cron 计算当前时间之后的下次执行时间
    /// （解析失败时将下次执行时间置空），再以触发人 “schedule” 调用统一执行流程完成落库与事件发布。
    /// </summary>
    /// <param name="cancellationToken">传递给任务处理器的取消令牌。</param>
    public async Task ExecuteDueJobsAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTime.Now;
        // 按到期时间升序限量读取 20 条，避免单轮调度处理过多任务而阻塞调度线程。
        var jobs = await _db.Queryable<SysJob>()
            .Where(x => !x.IsDeleted && x.Status == 1 && x.NextRunTime != null && x.NextRunTime <= now)
            .OrderBy(x => x.NextRunTime)
            .Take(20)
            .ToListAsync();
        foreach (var job in jobs)
        {
            var originalNextRun = job.NextRunTime;
            DateTime? nextRun = null;
            try
            {
                // 以本轮调度时间为基准推进下次执行时间，避免逐条执行耗时导致计划时间漂移；
                // 固定间隔任务错过多个周期时按当前时间加间隔推进，不补跑历史错过的周期。
                nextRun = RequireNextRun(job.ScheduleType, job.Cron, job.IntervalSeconds, DateTime.Now);
            }
            catch
            {
                // 调度配置异常时允许本次到期任务执行但暂不推进时间，便于后续人工修正配置。
                nextRun = null;
            }

            // 以原计划时间作乐观锁抢占本次到期执行权：多实例或并发扫描时只有一个执行者能推进计划并执行任务。
            var claimed = await _db.Updateable<SysJob>()
                .SetColumns(x => new SysJob { NextRunTime = nextRun })
                .Where(x => x.Id == job.Id && !x.IsDeleted && x.Status == 1 && x.NextRunTime == originalNextRun)
                .ExecuteCommandAsync();
            if (claimed == 0)
            {
                continue;
            }

            job.NextRunTime = nextRun;
            // 调度触发统一以 "schedule" 作为触发人写入执行日志，并传入下次执行时间用于内存态记录。
            await ExecuteJobAsync(job, "schedule", nextRun, cancellationToken);
        }
    }

    /// <summary>
    /// 统一执行定时任务并记录执行日志：按 Handler 查找处理器，找不到处理器或执行抛异常时记为失败（状态 0）
    /// 并保存异常消息，成功时记为成功（状态 1）并保存结果；同时统计起止时间与耗时并插入 sys_job_log。
    /// 随后更新任务的最近执行时间与累计执行次数，仅在传入 nextRunTime 时推进下次执行时间
    /// （手动执行不改变原计划）；最后发布 JobExecutedEvent，发布失败仅记录告警不影响执行结果。
    /// </summary>
    /// <param name="job">本次执行的定时任务实体。</param>
    /// <param name="trigger">触发来源标识，手动执行时为操作人账号，调度触发时为 schedule。</param>
    /// <param name="nextRunTime">调度触发计算出的下次执行时间；手动执行传 null 表示不修改。</param>
    /// <param name="cancellationToken">传递给任务处理器的取消令牌。</param>
    /// <returns>本次执行新插入的 SysJobLog 实体。</returns>
    private async Task<SysJobLog> ExecuteJobAsync(
        SysJob job,
        string trigger,
        DateTime? nextRunTime,
        CancellationToken cancellationToken)
    {
        var startTime = DateTime.Now;
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var status = 1;
        string? result = null;
        string? error = null;
        try
        {
            // 调度执行不重复校验用户权限（创建与手动执行已校验），按名称依次解析内置/插件处理器或自定义处理器。
            var handler = _registry.Resolve(job.Handler);
            result = handler is not null
                ? await handler.ExecuteAsync(job.Payload, cancellationToken)
                : await _customHandlers.ExecuteAsync(job.Handler, job.Payload, cancellationToken);
        }
        catch (Exception ex)
        {
            // 处理器缺失或业务执行异常均转为失败日志记录，保证单条任务失败不会中断整体流程。
            status = 0;
            error = ex.Message;
        }
        finally
        {
            stopwatch.Stop();
        }

        var endTime = DateTime.Now;
        // 结果与错误均按长度上限截断后写入执行日志，避免超出数据库列宽。
        var log = new SysJobLog
        {
            JobId = job.Id,
            JobName = job.Name,
            Handler = job.Handler,
            Status = status,
            StartTime = startTime,
            EndTime = endTime,
            DurationMs = stopwatch.ElapsedMilliseconds,
            Result = Truncate(result, 2000),
            Error = Truncate(error, 2000),
            // 参数摘要按敏感字段脱敏并截断后落日志，便于审计排查且避免泄露令牌、密码等明文。
            RequestSummary = TaskPayloadSanitizer.Summarize(job.Payload),
            CreateBy = trigger,
            CreateTime = startTime
        };
        log.Id = await _db.Insertable(log).ExecuteReturnBigIdentityAsync();

        job.LastRunTime = startTime;
        job.RunCount += 1;
        if (nextRunTime.HasValue)
        {
            // 仅调度触发会传入新的 NextRunTime；手动执行传 null，保留任务原有调度计划不变。
            job.NextRunTime = nextRunTime;
        }

        // 仅更新运行统计列，调度触发的 NextRunTime 已在抢占阶段推进，避免覆盖执行期间用户对任务配置的修改。
        await _db.Updateable<SysJob>()
            .SetColumns(x => new SysJob { LastRunTime = startTime, RunCount = job.RunCount })
            .Where(x => x.Id == job.Id)
            .ExecuteCommandAsync();

        try
        {
            // 发布任务已执行事件供审计、通知等订阅方异步消费，通知失败不影响已落库的执行结果。
            await _eventBus.PublishAsync(new JobExecutedEvent
            {
                JobId = job.Id,
                JobName = job.Name,
                Handler = job.Handler,
                Success = status == 1,
                Error = error,
                ExecutedTime = endTime
            });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "发布定时任务事件失败 JobId={JobId}", job.Id);
        }

        return log;
    }

    /// <summary>
    /// 校验并规范化保存请求的调度配置：支持 cron（5 段 Cron）与 interval（固定间隔秒数，1-86400）两种方式；
    /// 固定间隔模式下 Cron 保存为空字符串，Cron 模式校验表达式合法且未来 5 年内存在可执行时间。
    /// </summary>
    private static (string ScheduleType, int? IntervalSeconds, string Cron) NormalizeSchedule(SaveJobRequest request)
    {
        var scheduleType = string.IsNullOrWhiteSpace(request.ScheduleType)
            ? "cron"
            : request.ScheduleType.Trim().ToLowerInvariant();
        if (scheduleType is not ("cron" or "interval"))
        {
            throw new BusinessException("调度方式仅支持 cron 或 interval");
        }

        if (scheduleType == "interval")
        {
            if (request.IntervalSeconds is null or < 1 or > 86400)
            {
                throw new BusinessException("执行间隔秒数必须在 1-86400 之间");
            }

            return ("interval", request.IntervalSeconds, string.Empty);
        }

        var cron = request.Cron?.Trim() ?? string.Empty;
        if (cron.Length == 0)
        {
            throw new BusinessException("Cron 表达式不能为空");
        }

        var schedule = CronSchedule.Parse(cron);
        _ = schedule.GetNextOccurrence(DateTime.Now) ?? throw new BusinessException("Cron 表达式在未来 5 年内没有可执行时间");
        return ("cron", null, cron);
    }

    /// <summary>
    /// 计算下一次执行时间：固定间隔模式返回基准时间加间隔秒数；Cron 模式解析表达式取严格晚于基准时间的触发点，
    /// 未来 5 年内无可执行时间时抛出业务异常。
    /// </summary>
    private static DateTime RequireNextRun(string? scheduleType, string? cron, int? intervalSeconds, DateTime from)
    {
        if (string.Equals(scheduleType?.Trim(), "interval", StringComparison.OrdinalIgnoreCase))
        {
            if (intervalSeconds is null or < 1 or > 86400)
            {
                throw new BusinessException("执行间隔秒数必须在 1-86400 之间");
            }

            return from.AddSeconds(intervalSeconds.Value);
        }

        var schedule = CronSchedule.Parse(cron ?? string.Empty);
        return schedule.GetNextOccurrence(from) ?? throw new BusinessException("Cron 表达式在未来 5 年内没有可执行时间");
    }

    /// <summary>
    /// 按主键查询未删除的定时任务实体；任务不存在或已软删除时抛出 404 业务异常。
    /// </summary>
    /// <param name="id">定时任务主键。</param>
    /// <returns>有效的定时任务实体。</returns>
    private async Task<SysJob> FindAsync(long id)
    {
        var entity = await _db.Queryable<SysJob>()
            .Where(x => x.Id == id && !x.IsDeleted)
            .FirstAsync();
        if (entity is null)
        {
            throw new BusinessException("定时任务不存在或已删除", 404);
        }

        // 详情、编辑、删除、启停与手动执行统一复用数据权限校验，越权返回 403。
        var userId = _currentUser.RequireUserId();
        var scope = await _dataScopeService.GetUserScopeAsync(userId, DataScopeApiCatalog.JobList);
        if (!scope.CanAccess(entity, userId))
        {
            throw new BusinessException("无权操作该定时任务", 403);
        }

        return entity;
    }

    /// <summary>
    /// 规范化可选文本字段：去除首尾空白，空字符串或纯空白统一转为 null，
    /// 避免在负载、备注等可空列中保存无意义的空白串。
    /// </summary>
    /// <param name="value">原始文本，可为空。</param>
    /// <returns>清洗后的文本或 null。</returns>
    private static string? NormalizeText(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;
    }

    /// <summary>
    /// 按指定最大长度截断字符串：空值原样返回，超长时截取前 maxLength 个字符，
    /// 用于把任务执行结果与错误信息限制在日志列长度（2000）以内。
    /// </summary>
    /// <param name="value">待截断的原始字符串。</param>
    /// <param name="maxLength">允许保留的最大字符数。</param>
    /// <returns>截断后的字符串或原空值。</returns>
    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        return value.Length <= maxLength ? value : value[..maxLength];
    }

    /// <summary>
    /// 将定时任务实体映射为对外 DTO，包含调度配置（名称、Cron、处理器、负载）、启用状态、
    /// 下次/上次执行时间、运行次数、备注与创建修改信息。
    /// </summary>
    private static JobDto ToDto(SysJob x) => new()
    {
        Id = x.Id,
        Name = x.Name,
        ScheduleType = string.IsNullOrWhiteSpace(x.ScheduleType) ? "cron" : x.ScheduleType,
        IntervalSeconds = x.IntervalSeconds,
        Cron = x.Cron,
        Handler = x.Handler,
        Payload = x.Payload,
        Status = x.Status,
        NextRunTime = x.NextRunTime,
        LastRunTime = x.LastRunTime,
        RunCount = x.RunCount,
        Remark = x.Remark,
        CreateBy = x.CreateBy,
        CreateTime = x.CreateTime,
        UpdateTime = x.UpdateTime
    };

    /// <summary>
    /// 将定时任务执行日志实体映射为 DTO，包含任务编号与名称、处理器、执行成败状态、
    /// 起止时间、耗时以及截断后的结果与错误信息。
    /// </summary>
    private static JobLogDto ToLogDto(SysJobLog x) => new()
    {
        Id = x.Id,
        JobId = x.JobId,
        JobName = x.JobName,
        Handler = x.Handler,
        Status = x.Status,
        StartTime = x.StartTime,
        EndTime = x.EndTime,
        DurationMs = x.DurationMs,
        Result = x.Result,
        Error = x.Error,
        RequestSummary = x.RequestSummary
    };
}
