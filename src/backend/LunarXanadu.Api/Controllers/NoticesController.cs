// ------------------------------------------------------------
// 公告管理控制器：提供系统公告的列表与详情查询、草稿新增、编辑、软删除、发布及关闭接口（路由 api/system/notices）。
// 发布公告时由 NoticeService 在事务中为所有启用用户生成站内消息，并在提交后推送实时通知与领域事件；
// 所有写操作均依赖当前登录用户信息记录操作审计，并通过 OperationLog 写入“公告管理”操作日志。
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
/// 公告管理模块的 HTTP 入口，负责接收后台管理端的公告维护请求并将其委派给 NoticeService。
/// 覆盖公告分页筛选、单条详情、草稿创建与编辑、软删除，以及“发布后面向全员生成站内消息、关闭后终止展示”的完整生命周期操作；
/// 接口默认要求登录并分别校验 PermissionCodes.Notice 下的查看、新增、修改、删除、发布权限。
/// </summary>
[ApiController]
[Route("api/system/notices")]
[Authorize]
public class NoticesController : ControllerBase
{
    /// <summary>
    /// 公告应用服务：承担公告分页与详情查询、敏感词校验、草稿维护、软删除，
    /// 以及发布时的事务处理（更新状态、为启用用户批量写入站内消息）和提交后的实时通知与事件发布。
    /// </summary>
    private readonly NoticeService _noticeService;

    /// <summary>
    /// 当前登录用户上下文：为新增、修改、删除提供操作账号，并在发布公告时提供发布人用户 ID、账号与姓名。
    /// </summary>
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 注入公告业务服务与当前登录用户上下文，供各公告接口委派业务处理并记录操作人信息。
    /// </summary>
    /// <param name="noticeService">公告应用服务，负责公告业务规则、软删除、发布事务与站内消息生成。</param>
    /// <param name="currentUser">当前请求的登录用户信息，用于获取操作账号与发布人身份。</param>
    public NoticesController(NoticeService noticeService, ICurrentUser currentUser)
    {
        _noticeService = noticeService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 分页查询未删除的系统公告，供后台公告管理列表使用。
    /// query 支持 Keyword 对标题或内容模糊匹配、Status 按公告状态筛选（0 草稿、1 已发布、2 已关闭）、
    /// Type 按公告类型筛选（1 通知、2 公告），分页参数会自动规范化；结果按置顶优先、编号倒序排列。
    /// </summary>
    /// <param name="query">公告查询条件与分页参数。</param>
    /// <returns>包含当前页公告 DTO 列表、总条数及规范化分页信息的统一响应。</returns>
    [HttpGet]
    [Permission(PermissionCodes.Notice.List)]
    public async Task<ApiResult<PageResult<NoticeDto>>> GetPage([FromQuery] NoticeQuery query)
        => ApiResult<PageResult<NoticeDto>>.Ok(await _noticeService.GetPageAsync(query));

    /// <summary>
    /// 按公告主键查询未删除公告的完整详情，包括标题、类型、正文、状态、置顶标记、发布信息及创建/更新时间。
    /// 公告不存在或已软删除时由 NoticeService 抛出 404 业务异常。
    /// </summary>
    /// <param name="id">公告主键编号。</param>
    /// <returns>公告详情 DTO。</returns>
    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.Notice.List)]
    public async Task<ApiResult<NoticeDto>> Get(long id)
        => ApiResult<NoticeDto>.Ok(await _noticeService.GetAsync(id));

    /// <summary>
    /// 新增一条公告并保存为草稿（初始状态为 0，尚未发布）。
    /// 请求体提供标题、公告类型、正文和是否置顶；创建前由 NoticeService 校验标题与正文是否包含敏感词，
    /// 并将当前登录账号写入创建人字段。
    /// </summary>
    /// <param name="request">公告标题、类型、正文内容与置顶设置。</param>
    /// <returns>新创建公告的主键编号，并附带“新增成功”提示信息。</returns>
    [HttpPost]
    [Permission(PermissionCodes.Notice.Create)]
    [OperationLog("公告管理", "新增公告")]
    public async Task<ApiResult<long>> Create([FromBody] SaveNoticeRequest request)
        => ApiResult<long>.Ok(await _noticeService.CreateAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 编辑指定公告的标题、类型、正文与置顶设置。
    /// 已发布（状态 1）的公告不允许直接修改，需先关闭后编辑；更新前会执行敏感词校验，
    /// 并记录当前操作账号与更新时间。
    /// </summary>
    /// <param name="id">待编辑公告的主键编号。</param>
    /// <param name="request">新的公告标题、类型、正文内容与置顶设置。</param>
    /// <returns>不带业务数据的成功响应。</returns>
    [HttpPut("{id:long}")]
    [Permission(PermissionCodes.Notice.Update)]
    [OperationLog("公告管理", "编辑公告")]
    public async Task<ApiResult<object?>> Update(long id, [FromBody] SaveNoticeRequest request)
    {
        await _noticeService.UpdateAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    /// <summary>
    /// 软删除指定公告：仅将记录标记为已删除并写入操作账号与时间，不物理移除数据库记录。
    /// 公告不存在或已删除时由 NoticeService 抛出 404 业务异常。
    /// </summary>
    /// <param name="id">待删除公告的主键编号。</param>
    /// <returns>不带业务数据的成功响应。</returns>
    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.Notice.Delete)]
    [OperationLog("公告管理", "删除公告")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _noticeService.DeleteAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }

    /// <summary>
    /// 发布指定公告：将草稿或已关闭的公告置为已发布（状态 1），写入发布时间与发布人。
    /// 服务层会在事务内为全部未删除且启用的用户批量插入站内消息（每批 200 条），
    /// 事务提交后再通过实时通知器推送公告并发布 NoticePublishedEvent 领域事件；重复发布已发布公告会抛出业务异常。
    /// </summary>
    /// <param name="id">待发布公告的主键编号。</param>
    /// <returns>发布后的公告详情 DTO，并附带“发布成功”提示信息。</returns>
    [HttpPost("{id:long}/publish")]
    [Permission(PermissionCodes.Notice.Publish)]
    [OperationLog("公告管理", "发布公告")]
    public async Task<ApiResult<NoticeDto>> Publish(long id)
    {
        var result = await _noticeService.PublishAsync(
            id,
            _currentUser.RequireUserId(),
            _currentUser.Account,
            _currentUser.Name);
        return ApiResult<NoticeDto>.Ok(result, "发布成功");
    }

    /// <summary>
    /// 关闭已发布的公告：仅状态为 1（已发布）的公告允许关闭，关闭后状态变为 2（已关闭）
    /// 并记录操作账号与更新时间，使其不再作为当前生效公告展示。
    /// </summary>
    /// <param name="id">待关闭公告的主键编号。</param>
    /// <returns>关闭后的公告详情 DTO，并附带“已关闭”提示信息。</returns>
    [HttpPost("{id:long}/close")]
    [Permission(PermissionCodes.Notice.Publish)]
    [OperationLog("公告管理", "关闭公告")]
    public async Task<ApiResult<NoticeDto>> Close(long id)
        => ApiResult<NoticeDto>.Ok(await _noticeService.CloseAsync(id, _currentUser.Account), "已关闭");
}
