// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Common/ObjectMapper.cs（核心领域模型、DTO、通用配置与抽象接口）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using LunarXanadu.Core.Abstractions;

namespace LunarXanadu.Core.Common;

/// <summary>
/// 轻量对象映射器：按属性名（忽略大小写）映射同类属性，缓存属性访问委托。
/// </summary>
public sealed class ObjectMapper : IObjectMapper
{
    private static readonly ConcurrentDictionary<(Type Source, Type Destination), PropertyMap[]> Maps = new();

    /// <summary>
    /// 映射（ObjectMapper.Map）
    /// </summary>
    public TDestination Map<TDestination>(object source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return (TDestination)MapCore(source, source.GetType(), typeof(TDestination));
    }

    /// <summary>
    /// 映射（ObjectMapper.Map）
    /// </summary>
    public TDestination Map<TSource, TDestination>(TSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return (TDestination)MapCore(source, typeof(TSource), typeof(TDestination));
    }

    /// <summary>
    /// 映射列表（ObjectMapper.MapList）
    /// </summary>
    public List<TDestination> MapList<TSource, TDestination>(IEnumerable<TSource> source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var result = new List<TDestination>();
        foreach (var item in source)
        {
            if (item is null)
            {
                continue;
            }

            result.Add(Map<TSource, TDestination>(item));
        }

        return result;
    }

    /// <summary>
    /// 映射 Core（ObjectMapper.MapCore）
    /// </summary>
    private static object MapCore(object source, Type sourceType, Type destinationType)
    {
        if (destinationType.IsAssignableFrom(sourceType))
        {
            return source;
        }

        if (destinationType.IsInterface || destinationType.IsAbstract)
        {
            throw new InvalidOperationException($"不支持映射到抽象类型或接口：{destinationType.FullName}");
        }

        var maps = Maps.GetOrAdd((sourceType, destinationType), BuildMap);
        var destination = Activator.CreateInstance(destinationType)
            ?? throw new InvalidOperationException($"无法创建目标类型实例：{destinationType.FullName}");

        foreach (var map in maps)
        {
            var value = map.SourceGetter(source);
            if (value is null)
            {
                map.DestinationSetter(destination, null);
                continue;
            }

            if (!map.DestinationType.IsInstanceOfType(value))
            {
                value = ConvertValue(value, map.DestinationType);
            }

            map.DestinationSetter(destination, value);
        }

        return destination;
    }

    /// <summary>
    /// 构建映射（ObjectMapper.BuildMap）
    /// </summary>
    private static PropertyMap[] BuildMap((Type Source, Type Destination) pair)
    {
        var sourceProperties = pair.Source
            .GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Where(p => p.CanRead && p.GetIndexParameters().Length == 0)
            .GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var maps = new List<PropertyMap>();
        foreach (var destinationProperty in pair.Destination
                     .GetProperties(BindingFlags.Instance | BindingFlags.Public)
                     .Where(p => p.CanWrite && p.GetIndexParameters().Length == 0))
        {
            if (!sourceProperties.TryGetValue(destinationProperty.Name, out var sourceProperty))
            {
                continue;
            }

            var getter = BuildGetter(sourceProperty);
            var setter = BuildSetter(destinationProperty);
            maps.Add(new PropertyMap(destinationProperty.PropertyType, getter, setter));
        }

        return maps.ToArray();
    }

    /// <summary>
    /// 构建 Getter（ObjectMapper.BuildGetter）
    /// </summary>
    private static Func<object, object?> BuildGetter(PropertyInfo property)
        => source => property.GetValue(source);

    /// <summary>
    /// 构建 Setter（ObjectMapper.BuildSetter）
    /// </summary>
    private static Action<object, object?> BuildSetter(PropertyInfo property)
        => (target, value) => property.SetValue(target, value);

    /// <summary>
    /// 转换值（ObjectMapper.ConvertValue）
    /// </summary>
    private static object? ConvertValue(object value, Type destinationType)
    {
        var targetType = Nullable.GetUnderlyingType(destinationType) ?? destinationType;
        if (targetType.IsInstanceOfType(value))
        {
            return value;
        }

        if (targetType.IsEnum)
        {
            return value is string text
                ? Enum.Parse(targetType, text, ignoreCase: true)
                : Enum.ToObject(targetType, value);
        }

        if (targetType == typeof(Guid) && value is string guidText)
        {
            return Guid.Parse(guidText);
        }

        if (targetType == typeof(DateTime) && value is string dateText)
        {
            return DateTime.Parse(dateText, CultureInfo.InvariantCulture);
        }

        return Convert.ChangeType(value, targetType, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// PropertyMap：记录类型（src/backend/LunarXanadu.Core/Common/ObjectMapper.cs）
    /// </summary>
    private sealed record PropertyMap(
        Type DestinationType,
        Func<object, object?> SourceGetter,
        Action<object, object?> DestinationSetter);
}
