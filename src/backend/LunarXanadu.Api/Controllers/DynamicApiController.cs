// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/DynamicApiController.cs（Web API 控制器、中间件、过滤器与后台服务）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Api.Controllers;

/// <summary>
/// DynamicApiController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/DynamicApiController.cs）
/// </summary>
[ApiController]
[Route("api/dynamic")]
[Authorize]
public class DynamicApiController : ControllerBase
{
    private readonly IServiceProvider _serviceProvider;

    /// <summary>
    /// 构造函数：初始化 DynamicApiController 实例及其依赖
    /// </summary>
    public DynamicApiController(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    /// <summary>
    /// 处理 Catalog 相关业务逻辑（DynamicApiController.Catalog）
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
    /// 调用（DynamicApiController.Invoke）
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
    /// 处理 Discover 相关业务逻辑（DynamicApiController.Discover）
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
    /// Descriptor：记录类型（src/backend/LunarXanadu.Api/Controllers/DynamicApiController.cs）
    /// </summary>
    private sealed record Descriptor(Type Type, string Name, List<MethodInfo> Methods);
}
