using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

[ApiController]
[Route("api/system/notices")]
[Authorize]
public class NoticesController : ControllerBase
{
    private readonly NoticeService _noticeService;
    private readonly ICurrentUser _currentUser;

    public NoticesController(NoticeService noticeService, ICurrentUser currentUser)
    {
        _noticeService = noticeService;
        _currentUser = currentUser;
    }

    [HttpGet]
    [Permission(PermissionCodes.Notice.List)]
    public async Task<ApiResult<PageResult<NoticeDto>>> GetPage([FromQuery] NoticeQuery query)
        => ApiResult<PageResult<NoticeDto>>.Ok(await _noticeService.GetPageAsync(query));

    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.Notice.List)]
    public async Task<ApiResult<NoticeDto>> Get(long id)
        => ApiResult<NoticeDto>.Ok(await _noticeService.GetAsync(id));

    [HttpPost]
    [Permission(PermissionCodes.Notice.Create)]
    [OperationLog("公告管理", "新增公告")]
    public async Task<ApiResult<long>> Create([FromBody] SaveNoticeRequest request)
        => ApiResult<long>.Ok(await _noticeService.CreateAsync(request, _currentUser.Account), "新增成功");

    [HttpPut("{id:long}")]
    [Permission(PermissionCodes.Notice.Update)]
    [OperationLog("公告管理", "编辑公告")]
    public async Task<ApiResult<object?>> Update(long id, [FromBody] SaveNoticeRequest request)
    {
        await _noticeService.UpdateAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.Notice.Delete)]
    [OperationLog("公告管理", "删除公告")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _noticeService.DeleteAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }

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

    [HttpPost("{id:long}/close")]
    [Permission(PermissionCodes.Notice.Publish)]
    [OperationLog("公告管理", "关闭公告")]
    public async Task<ApiResult<NoticeDto>> Close(long id)
        => ApiResult<NoticeDto>.Ok(await _noticeService.CloseAsync(id, _currentUser.Account), "已关闭");
}
