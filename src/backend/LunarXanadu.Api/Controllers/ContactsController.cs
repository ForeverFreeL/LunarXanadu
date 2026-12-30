using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

[ApiController]
[Route("api/system/contacts")]
[Authorize]
public class ContactsController : ControllerBase
{
    private readonly ContactsService _contactsService;
    private readonly ICurrentUser _currentUser;

    public ContactsController(ContactsService contactsService, ICurrentUser currentUser)
    {
        _contactsService = contactsService;
        _currentUser = currentUser;
    }

    [HttpGet("status")]
    [Permission(PermissionCodes.Extension.IntegrationList)]
    public ApiResult<ContactsStatusDto> Status() => ApiResult<ContactsStatusDto>.Ok(_contactsService.GetStatus());

    [HttpGet("{provider}")]
    [Permission(PermissionCodes.Extension.IntegrationList)]
    public async Task<ApiResult<ExternalContactsDto>> GetContacts(string provider)
        => ApiResult<ExternalContactsDto>.Ok(await _contactsService.GetContactsAsync(provider));

    [HttpPost("{provider}/sync")]
    [Permission(PermissionCodes.Extension.IntegrationManage)]
    [OperationLog("企业通讯录", "同步通讯录")]
    public async Task<ApiResult<ContactsSyncResultDto>> Sync(string provider)
        => ApiResult<ContactsSyncResultDto>.Ok(await _contactsService.SyncAsync(provider, _currentUser.Account), "同步成功");
}
