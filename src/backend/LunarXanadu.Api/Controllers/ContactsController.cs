// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/ContactsController.cs（Web API 控制器、中间件、过滤器与后台服务）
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
/// ContactsController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/ContactsController.cs）
/// </summary>
[ApiController]
[Route("api/system/contacts")]
[Authorize]
public class ContactsController : ControllerBase
{
    private readonly ContactsService _contactsService;
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：初始化 ContactsController 实例及其依赖
    /// </summary>
    public ContactsController(ContactsService contactsService, ICurrentUser currentUser)
    {
        _contactsService = contactsService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 状态（ContactsController.Status）
    /// </summary>
    [HttpGet("status")]
    [Permission(PermissionCodes.Extension.IntegrationList)]
    public ApiResult<ContactsStatusDto> Status() => ApiResult<ContactsStatusDto>.Ok(_contactsService.GetStatus());

    /// <summary>
    /// 获取通讯录（ContactsController.GetContacts）
    /// </summary>
    [HttpGet("{provider}")]
    [Permission(PermissionCodes.Extension.IntegrationList)]
    public async Task<ApiResult<ExternalContactsDto>> GetContacts(string provider)
        => ApiResult<ExternalContactsDto>.Ok(await _contactsService.GetContactsAsync(provider));

    /// <summary>
    /// 同步（ContactsController.Sync）
    /// </summary>
    [HttpPost("{provider}/sync")]
    [Permission(PermissionCodes.Extension.IntegrationManage)]
    [OperationLog("企业通讯录", "同步通讯录")]
    public async Task<ApiResult<ContactsSyncResultDto>> Sync(string provider)
        => ApiResult<ContactsSyncResultDto>.Ok(await _contactsService.SyncAsync(provider, _currentUser.Account), "同步成功");
}
