// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/ApiKeysController.cs（Web API 控制器、中间件、过滤器与后台服务）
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
/// ApiKeysController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/ApiKeysController.cs）
/// </summary>
[ApiController]
[Route("api/system/api-keys")]
[Authorize]
public class ApiKeysController : ControllerBase
{
    private readonly ApiKeyService _apiKeyService;
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：初始化 ApiKeysController 实例及其依赖
    /// </summary>
    public ApiKeysController(ApiKeyService apiKeyService, ICurrentUser currentUser)
    {
        _apiKeyService = apiKeyService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 分页查询（ApiKeysController.GetPage）
    /// </summary>
    [HttpGet]
    [Permission(PermissionCodes.ApiKey.List)]
    public async Task<ApiResult<PageResult<ApiKeyDto>>> GetPage([FromQuery] ApiKeyQuery query)
        => ApiResult<PageResult<ApiKeyDto>>.Ok(await _apiKeyService.GetPageAsync(query));

    /// <summary>
    /// 创建（ApiKeysController.Create）
    /// </summary>
    [HttpPost]
    [Permission(PermissionCodes.ApiKey.Manage)]
    [OperationLog("开放平台", "创建 API Key")]
    public async Task<ApiResult<ApiKeySecretDto>> Create([FromBody] CreateApiKeyRequest request)
        => ApiResult<ApiKeySecretDto>.Ok(await _apiKeyService.CreateAsync(request, _currentUser.Account), "创建成功");

    /// <summary>
    /// 更新（ApiKeysController.Update）
    /// </summary>
    [HttpPut("{id:long}")]
    [Permission(PermissionCodes.ApiKey.Manage)]
    [OperationLog("开放平台", "编辑 API Key")]
    public async Task<ApiResult<object?>> Update(long id, [FromBody] UpdateApiKeyRequest request)
    {
        await _apiKeyService.UpdateAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    /// <summary>
    /// 重置凭证（ApiKeysController.ResetSecret）
    /// </summary>
    [HttpPost("{id:long}/reset-secret")]
    [Permission(PermissionCodes.ApiKey.Manage)]
    [OperationLog("开放平台", "重置 API Key 密钥")]
    public async Task<ApiResult<ApiKeySecretDto>> ResetSecret(long id)
        => ApiResult<ApiKeySecretDto>.Ok(await _apiKeyService.ResetSecretAsync(id, _currentUser.Account), "密钥已重置");

    /// <summary>
    /// 删除（ApiKeysController.Delete）
    /// </summary>
    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.ApiKey.Manage)]
    [OperationLog("开放平台", "删除 API Key")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _apiKeyService.DeleteAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }
}
