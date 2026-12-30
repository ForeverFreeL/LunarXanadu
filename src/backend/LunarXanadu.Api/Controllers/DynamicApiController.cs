// 扩展能力模块 - 反射式动态 API 示例接口（路由前缀 api/dynamic）
// 扫描应用层标注 [DynamicApi] 的服务类型及其标注 [DynamicApiMethod] 的公共实例方法，
// 提供目录发现（catalog）和按服务名/方法名动态调用（invoke）；调用时从 JSON 对象请求体按参数名绑定实参，
// 支持 Task 异步返回值，业务异常原样透传为 BusinessException。仅要求登录，无额外权限码。
using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Api.Controllers;

/// <summary>
/// 反射式动态 API 控制器，挂载路由 api/dynamic。
/// 用于演示不引入第三方框架的动态接口暴露机制：目录接口列出应用程序集中带 [DynamicApi] 的服务名、CLR 类型名和
/// 带 [DynamicApiMethod] 的方法名；调用接口按服务名与方法名解析 DI 实例并反射执行目标方法，
/// 自动把请求体 JSON 对象的字段绑定到方法形参并等待异步 Task 结果，最后统一包装为 ApiResult 返回。
/// </summary>
[ApiController]
[Route("api/dynamic")]
[Authorize]
public class DynamicApiController : ControllerBase
{
    /// <summary>
    /// DI 服务提供器，在动态调用时根据反射扫描到的服务 Type 解析已注册的服务实例（例如 DemoDynamicApiService）。
    /// </summary>
    private readonly IServiceProvider _serviceProvider;

    /// <summary>
    /// 构造函数：注入 DI 服务提供器，用于在 Invoke 执行阶段按扫描到的服务类型创建或获取对应的动态 API 实例。
    /// </summary>
    public DynamicApiController(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    /// <summary>
    /// 获取动态 API 目录：反射扫描应用程序集中带 [DynamicApi] 的非抽象服务类，
    /// 返回每个服务的标识名 service、CLR 类型名 type 以及所有带 [DynamicApiMethod] 的公共实例方法名 actions 列表，
    /// 供调用方发现当前可用的动态服务和方法。仅要求登录。
    /// </summary>
    [HttpGet("catalog")]
    public ApiResult<object?> Catalog()
    {
        var items = Discover().Select(x => new
        {
            service = x.Name,
            type = x.Type.Name,
            actions = x.Methods.Select(m => m.Name).ToList()
        }).ToList();
        return ApiResult<object?>.Ok(items);
    }

    /// <summary>
    /// 动态调用指定服务方法：路径参数 service 不区分大小写匹配 [DynamicApi] 声明的服务名，methodName 不区分大小写匹配带 [DynamicApiMethod] 的方法名；
    /// 若请求体非空则必须为 JSON 对象，按方法形参名反序列化对应字段（缺失时取参数默认值，引用类型或可空类型补 null，缺少必填值类型参数报错），
    /// 随后通过反射调用方法并在返回 Task 时等待其完成，返回方法执行结果。服务或方法不存在返回 404 业务异常，
    /// 服务未在 DI 注册返回 500 业务异常，被调方法抛出的 BusinessException 原样透传，其余异常包装为业务异常。仅要求登录。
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

    /// <summary>
    /// 反射发现动态 API 服务：以 DemoDynamicApiService 所在程序集为扫描范围，筛选带 [DynamicApi] 特性的非抽象类型，
    /// 读取特性声明的服务名并收集其带 [DynamicApiMethod] 特性的公共实例方法，生成供目录展示与调用分派的描述符列表。
    /// </summary>
    private static List<Descriptor> Discover()
    {
        var types = typeof(DemoDynamicApiService).Assembly.GetTypes()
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
