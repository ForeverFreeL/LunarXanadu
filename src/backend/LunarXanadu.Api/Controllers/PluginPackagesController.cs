// 外部插件包管理控制器：面向系统管理员提供外部插件 ZIP 包的上传安装、运行时已加载清单查询、
// 插件动作调用与卸载能力，作用于插件市场模块中“外部插件包”这一安装来源（Source = package）。
// 路由前缀：api/system/plugin-packages
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

/// <summary>
/// 外部插件包运行时管理接口控制器，负责把插件包 ZIP 上传安装到本地插件目录并在独立
/// AssemblyLoadContext 中加载，同时提供已加载插件查询、插件动作执行和卸载清理入口。
/// 业务范围覆盖：GET loaded（查询运行时已加载插件）、POST install（Base64 上传安装插件包）、
/// POST {code}/invoke（调用插件动作）、DELETE {code}（卸载外部插件包）。
/// 与插件市场控制器不同，本控制器只处理用户上传的外部插件包，不负责市场插件的浏览与版本升级。
/// </summary>
[ApiController]
[Route("api/system/plugin-packages")]
[Authorize]
public class PluginPackagesController : ControllerBase
{
    /// <summary>
    /// 插件运行时服务，负责校验并解压插件包、维护 SysPlugin/SysPluginVersion 记录，
    /// 以及管理内存中已加载插件实例的生命周期和动作调用。
    /// </summary>
    private readonly PluginRuntimeService _runtime;

    /// <summary>
    /// 当前登录用户上下文，用于在安装和卸载插件包时取得操作人账号，
    /// 写入插件主表与版本表的创建人/更新人审计字段。
    /// </summary>
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 注入插件运行时服务与当前用户上下文。插件运行时承担插件包的安装、加载、调用与卸载，
    /// 当前用户上下文提供安装/卸载操作的审计账号。
    /// </summary>
    public PluginPackagesController(PluginRuntimeService runtime, ICurrentUser currentUser)
    {
        _runtime = runtime;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 查询当前进程内已经加载成功的外部插件包列表，返回每个插件的编码、版本号和入口类型。
    /// 该结果来自运行时内存中的已加载字典，不重新读取数据库，可用于确认插件安装或启用后是否生效。
    /// </summary>
    [HttpGet("loaded")]
    [Permission(PermissionCodes.Extension.PluginList)]
    public ApiResult<List<LoadedPluginDto>> Loaded() => ApiResult<List<LoadedPluginDto>>.Ok(_runtime.GetLoaded());

    /// <summary>
    /// 上传并安装外部插件包。请求体中的 PackageBase64 为 ZIP 包的 Base64 内容，
    /// 包内必须包含 plugin.json 清单（描述插件编码、名称、版本、入口类型等）以及入口 DLL。
    /// 服务端会校验包大小、清单格式与文件类型，解压到按“编码/版本”隔离的插件目录，
    /// 更新 SysPlugin 主表并追加当前版本记录，随后卸载旧版本并从新目录加载入口类型；
    /// 操作人账号用于填写创建/更新审计字段，返回安装后的插件信息及加载状态。
    /// </summary>
    [HttpPost("install")]
    [Permission(PermissionCodes.Extension.PluginUpdate)]
    [OperationLog("插件市场", "安装外部插件包")]
    public async Task<ApiResult<PluginPackageResultDto>> Install([FromBody] InstallPluginPackageRequest request)
        => ApiResult<PluginPackageResultDto>.Ok(await _runtime.InstallPackageAsync(request.PackageBase64, _currentUser.Account), "安装成功");

    /// <summary>
    /// 调用指定外部插件包暴露的业务动作。路由参数 code 为插件编码，请求体中的 Action 为插件动作名
    /// （默认 echo），Payload 为传递给动作的可选负载字符串。运行时服务会找到已加载的插件实例并执行其
    /// Execute 方法，将动作返回文本放在结果对象的 Message 中返回；插件未加载或未启用时返回 404 业务异常。
    /// </summary>
    [HttpPost("{code}/invoke")]
    [Permission(PermissionCodes.Extension.PluginList)]
    public async Task<ApiResult<PluginPackageResultDto>> Invoke(string code, [FromBody] PluginInvokeRequest request)
        => ApiResult<PluginPackageResultDto>.Ok(await _runtime.InvokeAsync(code, request.Action, request.Payload));

    /// <summary>
    /// 卸载指定编码的外部插件包。仅允许卸载来源为外部包的插件（内置或市场来源会被拒绝）；
    /// 服务端先将插件从运行时卸载，再软删除插件主表记录并禁用、取消当前版本标记，
    /// 最后递归清理已解压的插件包目录，同时以当前操作人账号记录更新审计信息。
    /// 卸载成功后返回空数据结果。
    /// </summary>
    [HttpDelete("{code}")]
    [Permission(PermissionCodes.Extension.PluginUpdate)]
    [OperationLog("插件市场", "卸载外部插件包")]
    public async Task<ApiResult<object?>> Uninstall(string code)
    {
        await _runtime.UninstallPackageAsync(code, _currentUser.Account);
        return ApiResult.Ok(null, "卸载成功");
    }
}
