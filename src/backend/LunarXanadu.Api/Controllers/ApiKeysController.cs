// 开放平台 API Key 管理控制器：负责系统 API Key 的分页查询、创建、编辑、密钥重置与删除等管理接口。
// 面向系统管理后台的“开放平台”模块，所有接口要求登录并校验 API Key 查看或管理权限；密钥生成、脱敏展示与租户隔离由 ApiKeyService 实现。
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

/// <summary>
/// 开放平台 API Key 管理控制器，挂载在 <c>api/system/api-keys</c> 路由下，所有接口要求登录。
/// 负责维护调用开放接口所需的 AccessKey/SecretKey 凭证：列表仅返回脱敏后的 SecretKey，创建和重置密钥时一次性返回完整密钥并提醒用户保存；
/// 写操作会记录操作人账号并写入“开放平台”模块操作日志，所有数据按当前租户隔离。
/// </summary>
[ApiController]
[Route("api/system/api-keys")]
[Authorize]
public class ApiKeysController : ControllerBase
{
    // API Key 业务服务：按租户分页查询密钥、校验过期时间与 AccessKey 唯一性，并完成创建、编辑、重置密钥和软删除。
    private readonly ApiKeyService _apiKeyService;
    // 当前登录用户上下文：为创建、编辑、重置密钥、删除操作提供操作人账号，写入实体的 CreateBy/UpdateBy 审计字段。
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 注入 API Key 应用服务与当前登录用户上下文：业务服务承担密钥生成、脱敏查询与持久化，用户上下文提供审计所需的操作人账号。
    /// </summary>
    /// <param name="apiKeyService">开放平台 API Key 应用服务。</param>
    /// <param name="currentUser">当前请求用户上下文，提供操作人账号。</param>
    public ApiKeysController(ApiKeyService apiKeyService, ICurrentUser currentUser)
    {
        _apiKeyService = apiKeyService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 分页查询当前租户下的 API Key 列表，支持按关键字匹配名称、AccessKey 或备注，并按状态（0 停用、1 启用）筛选；
    /// 返回的密钥信息仅包含 SecretKey 脱敏串，不返回明文密钥。需要 API Key 列表查看权限。
    /// </summary>
    /// <param name="query">分页与筛选参数，包含关键字、状态、页码和每页条数。</param>
    /// <returns>API Key 分页结果，按编号倒序排列。</returns>
    [HttpGet]
    [Permission(PermissionCodes.ApiKey.List)]
    public async Task<ApiResult<PageResult<ApiKeyDto>>> GetPage([FromQuery] ApiKeyQuery query)
        => ApiResult<PageResult<ApiKeyDto>>.Ok(await _apiKeyService.GetPageAsync(query));

    /// <summary>
    /// 创建新的开放平台 API Key：校验过期时间必须晚于当前时间，随机生成唯一的 AccessKey 与 SecretKey 并归属当前租户，
    /// 当前登录账号记入创建人。明文 SecretKey 仅在本次响应中完整返回一次，需要 API Key 管理权限并记录“开放平台/创建 API Key”操作日志。
    /// </summary>
    /// <param name="request">创建参数，包含凭证名称、可选过期时间和备注。</param>
    /// <returns>包含新生成 AccessKey 与完整 SecretKey 的凭证信息及保存提醒。</returns>
    [HttpPost]
    [Permission(PermissionCodes.ApiKey.Manage)]
    [OperationLog("开放平台", "创建 API Key")]
    public async Task<ApiResult<ApiKeySecretDto>> Create([FromBody] CreateApiKeyRequest request)
        => ApiResult<ApiKeySecretDto>.Ok(await _apiKeyService.CreateAsync(request, _currentUser.Account), "创建成功");

    /// <summary>
    /// 编辑指定 API Key 的基本配置：可修改名称、启用状态（0 停用、1 启用）、过期时间与备注，过期时间必须晚于当前时间；
    /// 不改变 AccessKey 与 SecretKey。需要 API Key 管理权限，操作人账号写入 UpdateBy，并记录“开放平台/编辑 API Key”操作日志。
    /// </summary>
    /// <param name="id">待更新的 API Key 主键。</param>
    /// <param name="request">更新内容，包含名称、状态、过期时间和备注。</param>
    /// <returns>统一成功响应，无返回数据。</returns>
    [HttpPut("{id:long}")]
    [Permission(PermissionCodes.ApiKey.Manage)]
    [OperationLog("开放平台", "编辑 API Key")]
    public async Task<ApiResult<object?>> Update(long id, [FromBody] UpdateApiKeyRequest request)
    {
        await _apiKeyService.UpdateAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    /// <summary>
    /// 重置指定 API Key 的 SecretKey：在保持 AccessKey、名称和状态不变的前提下生成新的 SecretKey，旧密钥立即失效；
    /// 新密钥仅在本次响应中完整展示一次。需要 API Key 管理权限，记录操作人并写入“开放平台/重置 API Key 密钥”操作日志。
    /// </summary>
    /// <param name="id">需要重置密钥的 API Key 主键。</param>
    /// <returns>包含原 AccessKey 与新 SecretKey 的凭证信息及旧密钥失效提示。</returns>
    [HttpPost("{id:long}/reset-secret")]
    [Permission(PermissionCodes.ApiKey.Manage)]
    [OperationLog("开放平台", "重置 API Key 密钥")]
    public async Task<ApiResult<ApiKeySecretDto>> ResetSecret(long id)
        => ApiResult<ApiKeySecretDto>.Ok(await _apiKeyService.ResetSecretAsync(id, _currentUser.Account), "密钥已重置");

    /// <summary>
    /// 删除指定 API Key：由服务校验记录属于当前租户后执行软删除（标记 IsDeleted 并记录操作人与时间），
    /// 删除后该凭证不可再用于开放接口认证。需要 API Key 管理权限并记录“开放平台/删除 API Key”操作日志。
    /// </summary>
    /// <param name="id">待删除的 API Key 主键。</param>
    /// <returns>统一成功响应，无返回数据。</returns>
    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.ApiKey.Manage)]
    [OperationLog("开放平台", "删除 API Key")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _apiKeyService.DeleteAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }
}
