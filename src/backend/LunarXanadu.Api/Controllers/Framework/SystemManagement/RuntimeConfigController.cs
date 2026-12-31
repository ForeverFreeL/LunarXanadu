// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/Framework/SystemManagement/RuntimeConfigController.cs
// 主要职责：提供运行配置中心接口（api/system/runtime-config），供系统配置页动态读取配置节元数据/脱敏值、
//           保存运行期配置覆盖并热更新内存配置单例、以及恢复部署默认值。
// ------------------------------------------------------------
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Infrastructure.Configuration;

namespace LunarXanadu.Api.Controllers.Framework.SystemManagement;

/// <summary>
/// 运行配置中心控制器：管理邮件、短信、支付、OAuth、LDAP、MQTT、文件存储、RabbitMQ、Elasticsearch 等运行期配置。
/// </summary>
[ApiController]
[Route("api/system/runtime-config")]
[Authorize]
public class RuntimeConfigController : ControllerBase
{
    private readonly RuntimeConfigService _service;
    private readonly ICurrentUser _currentUser;

    /// <summary>注入运行配置服务与当前用户上下文。</summary>
    public RuntimeConfigController(RuntimeConfigService service, ICurrentUser currentUser)
    {
        _service = service;
        _currentUser = currentUser;
    }

    /// <summary>获取全部运行配置节与字段元数据（敏感字段脱敏）。</summary>
    [HttpGet("schema")]
    [Permission(PermissionCodes.Config.List)]
    public ApiResult<List<RuntimeConfigSectionDto>> GetSchema()
        => ApiResult<List<RuntimeConfigSectionDto>>.Ok(_service.GetSchema());

    /// <summary>保存指定配置节并立即热更新当前进程内的配置单例。</summary>
    [HttpPut("{section}")]
    [Permission(PermissionCodes.Config.Update)]
    [OperationLog("系统配置", "保存运行配置")]
    public async Task<ApiResult<RuntimeConfigSectionDto>> Save(string section, [FromBody] SaveRuntimeConfigRequest request)
        => ApiResult<RuntimeConfigSectionDto>.Ok(await _service.SaveAsync(section, request, _currentUser.Account), "配置已保存并生效");

    /// <summary>重置指定配置节为部署默认值（appsettings / 环境变量）。</summary>
    [HttpPost("{section}/reset")]
    [Permission(PermissionCodes.Config.Update)]
    [OperationLog("系统配置", "重置运行配置")]
    public async Task<ApiResult<object?>> Reset(string section)
    {
        await _service.ResetAsync(section, _currentUser.Account);
        return ApiResult.Ok(null, "已恢复部署默认值");
    }
}
