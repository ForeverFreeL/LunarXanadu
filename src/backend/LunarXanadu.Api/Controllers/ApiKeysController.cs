using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

[ApiController]
[Route("api/system/api-keys")]
[Authorize]
public class ApiKeysController : ControllerBase
{
    private readonly ApiKeyService _apiKeyService;
    private readonly ICurrentUser _currentUser;

    public ApiKeysController(ApiKeyService apiKeyService, ICurrentUser currentUser)
    {
        _apiKeyService = apiKeyService;
        _currentUser = currentUser;
    }

    [HttpGet]
    [Permission(PermissionCodes.ApiKey.List)]
    public async Task<ApiResult<PageResult<ApiKeyDto>>> GetPage([FromQuery] ApiKeyQuery query)
        => ApiResult<PageResult<ApiKeyDto>>.Ok(await _apiKeyService.GetPageAsync(query));

    [HttpPost]
    [Permission(PermissionCodes.ApiKey.Manage)]
    [OperationLog("开放平台", "创建 API Key")]
    public async Task<ApiResult<ApiKeySecretDto>> Create([FromBody] CreateApiKeyRequest request)
        => ApiResult<ApiKeySecretDto>.Ok(await _apiKeyService.CreateAsync(request, _currentUser.Account), "创建成功");

    [HttpPut("{id:long}")]
    [Permission(PermissionCodes.ApiKey.Manage)]
    [OperationLog("开放平台", "编辑 API Key")]
    public async Task<ApiResult<object?>> Update(long id, [FromBody] UpdateApiKeyRequest request)
    {
        await _apiKeyService.UpdateAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    [HttpPost("{id:long}/reset-secret")]
    [Permission(PermissionCodes.ApiKey.Manage)]
    [OperationLog("开放平台", "重置 API Key 密钥")]
    public async Task<ApiResult<ApiKeySecretDto>> ResetSecret(long id)
        => ApiResult<ApiKeySecretDto>.Ok(await _apiKeyService.ResetSecretAsync(id, _currentUser.Account), "密钥已重置");

    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.ApiKey.Manage)]
    [OperationLog("开放平台", "删除 API Key")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _apiKeyService.DeleteAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }
}
