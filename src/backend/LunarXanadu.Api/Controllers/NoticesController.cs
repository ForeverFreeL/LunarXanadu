// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/NoticesController.cs（Web API 控制器、中间件、过滤器与后台服务）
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
/// NoticesController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/NoticesController.cs）
/// </summary>
[ApiController]
[Route("api/system/notices")]
[Authorize]
public class NoticesController : ControllerBase
{
    private readonly NoticeService _noticeService;
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：初始化 NoticesController 实例及其依赖
    /// </summary>
    public NoticesController(NoticeService noticeService, ICurrentUser currentUser)
    {
        _noticeService = noticeService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 分页查询（NoticesController.GetPage）
    /// </summary>
    [HttpGet]
    [Permission(PermissionCodes.Notice.List)]
    public async Task<ApiResult<PageResult<NoticeDto>>> GetPage([FromQuery] NoticeQuery query)
        => ApiResult<PageResult<NoticeDto>>.Ok(await _noticeService.GetPageAsync(query));

    /// <summary>
    /// 获取（NoticesController.Get）
    /// </summary>
    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.Notice.List)]
    public async Task<ApiResult<NoticeDto>> Get(long id)
        => ApiResult<NoticeDto>.Ok(await _noticeService.GetAsync(id));

    /// <summary>
    /// 创建（NoticesController.Create）
    /// </summary>
    [HttpPost]
    [Permission(PermissionCodes.Notice.Create)]
    [OperationLog("公告管理", "新增公告")]
    public async Task<ApiResult<long>> Create([FromBody] SaveNoticeRequest request)
        => ApiResult<long>.Ok(await _noticeService.CreateAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 更新（NoticesController.Update）
    /// </summary>
    [HttpPut("{id:long}")]
    [Permission(PermissionCodes.Notice.Update)]
    [OperationLog("公告管理", "编辑公告")]
    public async Task<ApiResult<object?>> Update(long id, [FromBody] SaveNoticeRequest request)
    {
        await _noticeService.UpdateAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    /// <summary>
    /// 删除（NoticesController.Delete）
    /// </summary>
    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.Notice.Delete)]
    [OperationLog("公告管理", "删除公告")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _noticeService.DeleteAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }

    /// <summary>
    /// 发布（NoticesController.Publish）
    /// </summary>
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
    /// 关闭（NoticesController.Close）
    /// </summary>
    [HttpPost("{id:long}/close")]
    [Permission(PermissionCodes.Notice.Publish)]
    [OperationLog("公告管理", "关闭公告")]
    public async Task<ApiResult<NoticeDto>> Close(long id)
        => ApiResult<NoticeDto>.Ok(await _noticeService.CloseAsync(id, _currentUser.Account), "已关闭");
}
