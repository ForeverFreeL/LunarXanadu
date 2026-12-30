// ------------------------------------------------------------
// 插件市场控制器：提供插件市场目录分页、插件版本历史查询，以及插件安装、升级、卸载接口（路由 api/system/plugin-market）。
// 市场目录由 PluginMarketService 在访问时自动同步内置插件清单，并结合 SysPlugin 返回安装状态、当前版本与是否可更新；
// 查询接口校验 system:plugin:list 权限，安装/升级/卸载校验 system:plugin:update 权限并写入“插件市场”操作日志。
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
/// 插件市场模块的 HTTP 入口，负责向管理端暴露插件目录浏览与插件生命周期管理能力。
/// 支持按分类、关键字分页查询已上架插件及其安装/可升级状态，查看指定插件的所有历史版本，
/// 以及执行安装基线版本、升级到最新版本和软卸载操作；业务规则与版本记录维护均由 PluginMarketService 承担。
/// </summary>
[ApiController]
[Route("api/system/plugin-market")]
[Authorize]
public class PluginMarketController : ControllerBase
{
    /// <summary>
    /// 插件市场应用服务：负责同步内置市场目录、分页关联插件安装状态、
    /// 查询版本历史，以及执行安装（写入基线版本与版本记录）、升级（切换当前版本并追加记录）和卸载（软删除插件并取消当前标记）。
    /// </summary>
    private readonly PluginMarketService _marketService;

    /// <summary>
    /// 当前登录用户上下文：提供当前操作账号，写入插件安装、升级、卸载记录及版本历史的创建人/更新人字段。
    /// </summary>
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 注入插件市场应用服务与当前登录用户上下文，用于执行插件市场查询和生命周期操作并记录操作人。
    /// </summary>
    /// <param name="marketService">插件市场应用服务，负责市场目录同步、版本查询与安装升级卸载逻辑。</param>
    /// <param name="currentUser">当前请求的登录用户信息，用于提取操作账号。</param>
    public PluginMarketController(PluginMarketService marketService, ICurrentUser currentUser)
    {
        _marketService = marketService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 分页查询插件市场中的已上架插件列表。
    /// 查询前会同步内置市场目录；支持 Category 按分类精确筛选、Keyword 模糊匹配插件名称、编码或描述，
    /// 每个列表项返回基线版本、最新版本、变更日志，以及基于已安装插件计算的 Installed、Enabled、InstalledVersion 与 UpdateAvailable。
    /// </summary>
    /// <param name="query">分类、关键字与分页参数。</param>
    /// <returns>插件市场条目 DTO 分页结果。</returns>
    [HttpGet]
    [Permission(PermissionCodes.Extension.PluginList)]
    public async Task<ApiResult<PageResult<PluginMarketItemDto>>> GetList([FromQuery] PluginMarketQuery query)
        => ApiResult<PageResult<PluginMarketItemDto>>.Ok(await _marketService.GetListAsync(query));

    /// <summary>
    /// 查询指定插件编码对应的全部版本历史记录。
    /// 服务层会先同步内置目录并校验插件编码存在于已上架市场（不存在返回 404），
    /// 然后按记录编号倒序返回未删除的版本号、变更日志、是否为当前版本及创建信息。
    /// </summary>
    /// <param name="code">插件市场条目的唯一编码（不区分大小写，服务层会去除首尾空格并转小写）。</param>
    /// <returns>该插件的版本历史 DTO 列表。</returns>
    [HttpGet("{code}/versions")]
    [Permission(PermissionCodes.Extension.PluginList)]
    public async Task<ApiResult<List<PluginVersionDto>>> Versions(string code)
        => ApiResult<List<PluginVersionDto>>.Ok(await _marketService.GetVersionsAsync(code));

    /// <summary>
    /// 从插件市场安装指定插件。
    /// 若插件尚未安装则按市场基线版本创建并启用 SysPlugin；若此前被软卸载则恢复记录并重置为基线版本；
    /// 同时写入一条标记为当前版本的 SysPluginVersion 历史记录；若插件当前已处于安装状态则拒绝并提示使用升级。
    /// 返回安装后的市场条目（包含最新安装状态、当前版本与启用状态）。
    /// </summary>
    /// <param name="code">待安装插件的唯一编码。</param>
    /// <returns>安装后的插件市场条目 DTO，并附带“安装成功”提示信息。</returns>
    [HttpPost("{code}/install")]
    [Permission(PermissionCodes.Extension.PluginUpdate)]
    [OperationLog("插件市场", "安装插件")]
    public async Task<ApiResult<PluginMarketItemDto>> Install(string code)
        => ApiResult<PluginMarketItemDto>.Ok(await _marketService.InstallAsync(code, _currentUser.Account), "安装成功");

    /// <summary>
    /// 将已安装插件升级到市场最新版本。
    /// 服务层要求插件已安装且当前版本不是 LatestVersion，会先将旧版本历史标记为非当前，
    /// 再更新 SysPlugin 的版本、名称与描述，并追加一条 IsCurrent 为 true 的最新版本记录（变更日志取市场配置或默认文案）。
    /// </summary>
    /// <param name="code">待升级插件的唯一编码。</param>
    /// <returns>升级后的插件市场条目 DTO，并附带“升级成功”提示信息。</returns>
    [HttpPost("{code}/upgrade")]
    [Permission(PermissionCodes.Extension.PluginUpdate)]
    [OperationLog("插件市场", "升级插件")]
    public async Task<ApiResult<PluginMarketItemDto>> Upgrade(string code)
        => ApiResult<PluginMarketItemDto>.Ok(await _marketService.UpgradeAsync(code, _currentUser.Account), "升级成功");

    /// <summary>
    /// 卸载指定插件（软卸载）。
    /// 要求插件当前已安装且未删除；服务层将 SysPlugin 标记为已删除并记录操作账号与时间，
    /// 同时取消该插件所有当前版本历史记录的 IsCurrent 标记，但保留历史版本数据供后续查询。
    /// </summary>
    /// <param name="code">待卸载插件的唯一编码。</param>
    /// <returns>不带业务数据的成功响应。</returns>
    [HttpDelete("{code}")]
    [Permission(PermissionCodes.Extension.PluginUpdate)]
    [OperationLog("插件市场", "卸载插件")]
    public async Task<ApiResult<object?>> Uninstall(string code)
    {
        await _marketService.UninstallAsync(code, _currentUser.Account);
        return ApiResult.Ok(null, "卸载成功");
    }
}
