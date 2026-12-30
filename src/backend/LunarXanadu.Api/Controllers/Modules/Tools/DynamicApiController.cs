// 扩展能力模块 - 反射式动态 API 接口（路由前缀 api/dynamic）
// 扫描应用层标注 [DynamicApi] 的服务类型及其标注 [DynamicApiMethod] 的公共实例方法，
// 提供目录发现（catalog）和按服务名/方法名动态调用（invoke）；方法可通过 [DynamicApiMethod(权限码)] 声明权限要求，
// 目录按当前用户权限过滤方法，调用时执行权限校验，未声明权限码的方法要求有效登录态即可调用。
using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Application.Services.Framework.Auth;
using LunarXanadu.Application.Services.Framework.Dashboard;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Api.Controllers.Modules.Tools;

/// <summary>
/// 反射式动态 API 控制器，挂载路由 api/dynamic。
/// 扫描应用层标注 [DynamicApi] 的真实业务服务（如 dashboard 仪表盘汇总、screen 数据大屏概览），
/// 按 [DynamicApiMethod] 声明的方法级权限码进行目录过滤与调用鉴权；支持 JSON 参数绑定、Task 异步返回值与统一 ApiResult。
/// </summary>
[ApiController]
[Route("api/dynamic")]
[Authorize]
public class DynamicApiController : ControllerBase
{
    /// <summary>DI 服务提供器，在动态调用时按扫描到的服务类型解析已注册的 Scoped 业务服务实例。</summary>
    private readonly IServiceProvider _serviceProvider;
    /// <summary>权限服务，用于读取当前用户权限集合进行方法级权限校验与目录过滤。</summary>
    private readonly PermissionService _permissionService;
    /// <summary>当前登录用户上下文，用于获取当前用户编号。</summary>
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：注入 DI 服务提供器、权限服务与当前用户上下文，用于动态 API 的方法级权限控制。
    /// </summary>
    public DynamicApiController(IServiceProvider serviceProvider, PermissionService permissionService, ICurrentUser currentUser)
    {
        _serviceProvider = serviceProvider;
        _permissionService = permissionService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 获取动态 API 目录：扫描应用层带 [DynamicApi] 的服务类及其带 [DynamicApiMethod] 的公共实例方法，
    /// 并按当前用户权限过滤方法（未声明权限码的方法对所有已登录用户可见，声明权限码的方法要求具备对应权限或超级管理员）；
    /// 返回服务名 service、CLR 类型名 type 与可见 actions 列表，没有任何可见方法的服务不返回。
    /// </summary>
    [HttpGet("catalog")]
    public async Task<ApiResult<object?>> Catalog()
    {
        var entry = await GetCurrentAuthEntryAsync();
        var items = Discover()
            .Select(x => new
            {
                x.Name,
                x.Type,
                Methods = x.Methods.Where(m => CanAccess(entry, m)).ToList()
            })
            .Where(x => x.Methods.Count > 0)
            .Select(x => new
            {
                service = x.Name,
                type = x.Type.Name,
                actions = x.Methods.Select(m => m.Name).ToList()
            })
            .ToList();
        return ApiResult<object?>.Ok(items);
    }

    /// <summary>
    /// 动态调用指定服务方法：路径参数 service 不区分大小写匹配 [DynamicApi] 声明的服务名，methodName 不区分大小写匹配方法名；
    /// 调用前校验当前用户是否具备 [DynamicApiMethod] 声明的权限码（超级管理员放行，缺失权限返回 403）；
    /// 请求体按方法形参名绑定 JSON 字段并反射调用，Task 返回值等待完成后返回结果。
    /// </summary>
    [HttpPost("{service}/{methodName}")]
    public async Task<ApiResult<object?>> Invoke(string service, string methodName)
    {
        var descriptor = Discover().FirstOrDefault(x => string.Equals(x.Name, service, StringComparison.OrdinalIgnoreCase));
        if (descriptor is null)
        {
            throw new BusinessException($"动态 API 服务不存在：{service}", 404);
        }

        var method = descriptor.Methods.FirstOrDefault(m => string.Equals(m.Name, methodName, StringComparison.OrdinalIgnoreCase));
        if (method is null)
        {
            throw new BusinessException($"动态 API 方法不存在：{methodName}", 404);
        }

        // 方法级权限校验：声明了权限码的动态 API 必须具备对应权限，防止仅登录用户调用管理类查询。
        var authEntry = await GetCurrentAuthEntryAsync();
        if (!CanAccess(authEntry, method))
        {
            var permissionCode = method.GetCustomAttribute<DynamicApiMethodAttribute>()?.PermissionCode;
            throw new BusinessException($"无权调用动态 API，需要权限：{permissionCode}", 403);
        }

        var instance = _serviceProvider.GetService(descriptor.Type);
        if (instance is null)
        {
            throw new BusinessException($"动态 API 服务未注册：{service}", 500);
        }

        Dictionary<string, JsonElement>? args = null;
        using (var reader = new StreamReader(Request.Body))
        {
            var raw = await reader.ReadToEndAsync();
            if (!string.IsNullOrWhiteSpace(raw))
            {
                try
                {
                    args = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(raw, new JsonSerializerOptions(JsonSerializerDefaults.Web));
                }
                catch (JsonException)
                {
                    throw new BusinessException("请求体必须是 JSON 对象");
                }
            }
        }

        var parameters = method.GetParameters();
        var values = new object?[parameters.Length];
        for (var i = 0; i < parameters.Length; i++)
        {
            var p = parameters[i];
            if (args is not null && args.TryGetValue(p.Name!, out var element))
            {
                values[i] = element.Deserialize(p.ParameterType, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            }
            else if (p.HasDefaultValue)
            {
                values[i] = p.DefaultValue;
            }
            else if (!p.ParameterType.IsValueType || Nullable.GetUnderlyingType(p.ParameterType) is not null)
            {
                values[i] = null;
            }
            else
            {
                throw new BusinessException($"缺少参数：{p.Name}");
            }
        }

        try
        {
            var result = method.Invoke(instance, values);
            if (result is Task task)
            {
                await task;
                var resultProperty = task.GetType().GetProperty("Result");
                result = resultProperty?.GetValue(task);
            }

            return ApiResult<object?>.Ok(result);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is BusinessException business)
        {
            throw business;
        }
        catch (TargetInvocationException ex)
        {
            throw new BusinessException(ex.InnerException?.Message ?? "动态 API 调用失败");
        }
    }

    /// <summary>读取当前登录用户有效的权限条目，未登录或账号失效时抛出 401 业务异常。</summary>
    private async Task<UserAuthEntry> GetCurrentAuthEntryAsync()
    {
        var userId = _currentUser.UserId ?? throw new BusinessException("未登录或登录已过期", 401);
        var entry = await _permissionService.GetAuthEntryAsync(userId);
        if (!entry.IsValid)
        {
            throw new BusinessException("账号已失效或未登录", 401);
        }

        return entry;
    }

    /// <summary>判断用户权限条目是否允许访问指定动态 API 方法：无权限码方法放行，超级管理员放行，否则按权限码忽略大小写匹配。</summary>
    private static bool CanAccess(UserAuthEntry entry, MethodInfo method)
    {
        var required = method.GetCustomAttribute<DynamicApiMethodAttribute>()?.PermissionCode;
        if (string.IsNullOrWhiteSpace(required))
        {
            return true;
        }

        return entry.IsSuperAdmin || entry.Permissions.Contains(required.Trim(), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 反射发现动态 API 服务：以 DashboardService 所在应用层程序集为扫描范围，筛选带 [DynamicApi] 特性的非抽象类型，
    /// 读取特性声明的服务名并收集其带 [DynamicApiMethod] 特性的公共实例方法，生成供目录展示与调用分派的描述符列表。
    /// </summary>
    private static List<Descriptor> Discover()
    {
        var types = typeof(DashboardService).Assembly.GetTypes()
            .Select(t => new { Type = t, Attr = t.GetCustomAttribute<DynamicApiAttribute>() })
            .Where(x => x.Attr is not null && !x.Type.IsAbstract)
            .ToList();
        return types.Select(x => new Descriptor(
            x.Type,
            x.Attr!.Name,
            x.Type.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .Where(m => m.GetCustomAttribute<DynamicApiMethodAttribute>() is not null)
                .ToList())).ToList();
    }

    /// <summary>
    /// 动态 API 服务描述符：记录服务对应的 CLR 类型、[DynamicApi] 声明的对外服务名，以及所有可被反射调用的方法列表。
    /// </summary>
    private sealed record Descriptor(Type Type, string Name, List<MethodInfo> Methods);
}
