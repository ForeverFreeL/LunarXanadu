// ------------------------------------------------------------
// 文件说明：系统菜单单据审批生效事件处理器（ApprovalPendingBizHandler.cs）
// 主要职责：订阅审批状态变更领域事件，按审批实例定位 sys_approval_pending_biz 待生效记录；
//           审批通过时调用业务处理器执行新增数据生效（当前实现用户管理新增用户写入 sys_user），
//           审批驳回或撤回时作废待生效记录不写入业务表，保证“新增进入审批、通过才生效”。
// ------------------------------------------------------------
using Microsoft.Extensions.Logging;
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;
using LunarXanadu.Application.Services.Framework.Identity;

namespace LunarXanadu.Application.Services.Modules.Workflow;

/// <summary>
/// 系统菜单单据待生效数据事件处理器：实现 <see cref="IEventHandler{TEvent}"/> 订阅 <see cref="ApprovalStatusChangedEvent"/>。
/// 审批通过（Status = 1）时根据待生效记录的业务表名调用对应业务生效逻辑并回写业务主键；
/// 驳回（2）或撤回（3）时仅把待生效记录标记为作废；处理器幂等处理重复事件，生效失败记录原因与状态便于追溯。
/// </summary>
public class ApprovalPendingBizHandler : IEventHandler<ApprovalStatusChangedEvent>
{
    /// <summary>SqlSugar 数据库客户端：查询并更新待生效记录；事件作用域独立连接，沿用当前租户上下文。</summary>
    private readonly ISqlSugarClient _db;
    /// <summary>用户服务：提供审批通过后的新增用户生效方法 ApplyPendingUserAsync。</summary>
    private readonly UserService _userService;
    /// <summary>日志记录器：记录待生效数据生效失败原因，不向审批主流程抛出。</summary>
    private readonly ILogger<ApprovalPendingBizHandler> _logger;

    /// <summary>
    /// 构造函数：注入数据库客户端、用户服务与日志记录器，供审批状态变更后执行待生效单据的业务写入或作废。
    /// </summary>
    /// <param name="db">数据库客户端。</param>
    /// <param name="userService">用户业务服务。</param>
    /// <param name="logger">日志记录器。</param>
    public ApprovalPendingBizHandler(ISqlSugarClient db, UserService userService, ILogger<ApprovalPendingBizHandler> logger)
    {
        _db = db;
        _userService = userService;
        _logger = logger;
    }

    /// <summary>
    /// 处理审批状态变更事件：查找与审批实例关联的待生效记录；通过时执行业务生效（当前支持 sys_user 新增用户），
    /// 驳回或撤回时把待生效记录标记为已作废；已生效记录重复投递直接跳过保证幂等。
    /// </summary>
    /// <param name="event">审批状态变更事件。</param>
    /// <param name="cancellationToken">取消令牌，当前实现忽略。</param>
    /// <returns>处理完成的任务。</returns>
    public async Task HandleAsync(ApprovalStatusChangedEvent @event, CancellationToken cancellationToken = default)
    {
        if (@event.InstanceId <= 0) return;
        var pending = await _db.Queryable<SysApprovalPendingBiz>()
            .Where(x => x.InstanceId == @event.InstanceId && !x.IsDeleted)
            .FirstAsync();
        if (pending is null) return;

        if (@event.Status == 1)
        {
            if (pending.Status == 1) return;
            try
            {
                long createdId;
                if (string.Equals(pending.DocType, DocApprovalFlowService.SystemMenuBizType, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(pending.TableName, "sys_user", StringComparison.OrdinalIgnoreCase))
                {
                    createdId = await _userService.ApplyPendingUserAsync(pending.PayloadJson, pending.CreateBy);
                }
                else
                {
                    // 其他业务表尚未实现生效处理器：保留待生效状态并记录说明，不误写业务数据。
                    pending.ResultMessage = $"未实现 {pending.TableName} 的审批生效处理器";
                    pending.UpdateBy = "system";
                    pending.UpdateTime = DateTime.Now;
                    await _db.Updateable(pending).ExecuteCommandAsync();
                    return;
                }

                pending.Status = 1;
                pending.AppliedBizId = createdId;
                pending.ResultMessage = "审批通过，已生效";
            }
            catch (Exception ex)
            {
                var message = $"生效失败：{ex.Message}";
                if (message.Length > 500) message = message[..500];
                pending.Status = 3;
                pending.ResultMessage = message;
                pending.UpdateBy = "system";
                pending.UpdateTime = DateTime.Now;
                await _db.Updateable(pending).ExecuteCommandAsync();
                _logger.LogError(ex, "系统菜单单据审批通过后生效失败 PendingId={PendingId} Table={Table}", pending.Id, pending.TableName);
                return;
            }
        }
        else if (@event.Status is 2 or 3 or 5)
        {
            if (pending.Status != 0) return;
            pending.Status = 2;
            pending.ResultMessage = @event.Status switch
            {
                2 => "审批驳回，未生效",
                5 => "审批取消，未生效",
                _ => "审批撤回，未生效"
            };
        }
        else
        {
            return;
        }

        pending.UpdateBy = "system";
        pending.UpdateTime = DateTime.Now;
        await _db.Updateable(pending).ExecuteCommandAsync();
    }
}
