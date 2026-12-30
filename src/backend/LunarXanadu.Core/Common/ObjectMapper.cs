// ------------------------------------------------------------
// 文件说明：轻量对象映射器（Core 通用层）。
// 主要职责：实现 IObjectMapper，在实体、DTO 与视图模型之间按同名属性复制值；
//           通过反射构建源/目标属性映射计划并按类型对缓存，支持常见值类型转换，不依赖第三方映射库。
// ------------------------------------------------------------
using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using LunarXanadu.Core.Abstractions;

namespace LunarXanadu.Core.Common;

/// <summary>
/// 轻量对象映射器。
/// 按公共可读/可写实例属性名（忽略大小写、排除索引器）建立映射计划，并把计划缓存到静态并发字典中复用；
/// 目标类型需为可实例化的具体类型（具有无参构造函数），目标为接口或抽象类型时明确拒绝。
/// 源值与目标属性类型不兼容时尝试枚举、Guid、DateTime 及通用类型转换；映射过程不共享目标实例，可安全并发使用。
/// </summary>
public sealed class ObjectMapper : IObjectMapper
{
    // 属性映射计划缓存：键为（源类型，目标类型），值为已解析的属性读写器数组；首次映射时构建，后续只读复用，ConcurrentDictionary 保证并发安全。
    private static readonly ConcurrentDictionary<(Type Source, Type Destination), PropertyMap[]> Maps = new();

    /// <summary>
    /// 按源对象的运行时类型映射到目标类型。
    /// 使用运行时类型可避免源变量声明为基类时丢失派生类属性；源对象为 null 时抛出参数空异常。
    /// </summary>
    /// <typeparam name="TDestination">目标类型，需为具有无参构造函数的可实例化类型。</typeparam>
    /// <param name="source">非空源对象。</param>
    /// <returns>映射得到的目标类型实例；若目标类型可直接接收源对象则直接返回源对象。</returns>
    public TDestination Map<TDestination>(object source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return (TDestination)MapCore(source, source.GetType(), typeof(TDestination));
    }

    /// <summary>
    /// 按泛型声明的源类型映射到目标类型。
    /// 使用编译期源类型读取其公共属性，适合已知强类型实体与 DTO 之间的转换；源对象为 null 时抛出参数空异常。
    /// </summary>
    /// <typeparam name="TSource">源类型。</typeparam>
    /// <typeparam name="TDestination">目标类型，需为具有无参构造函数的可实例化类型。</typeparam>
    /// <param name="source">非空源对象。</param>
    /// <returns>映射得到的目标类型实例。</returns>
    public TDestination Map<TSource, TDestination>(TSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return (TDestination)MapCore(source, typeof(TSource), typeof(TDestination));
    }

    /// <summary>
    /// 将源序列逐项映射为目标类型列表。
    /// 遍历时跳过 null 元素，保持其余元素原有顺序并返回新的列表实例；源序列为 null 时抛出参数空异常。
    /// </summary>
    /// <typeparam name="TSource">源元素类型。</typeparam>
    /// <typeparam name="TDestination">目标元素类型。</typeparam>
    /// <param name="source">非空源序列。</param>
    /// <returns>按源顺序生成的目标类型列表。</returns>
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
    /// 执行对象映射的核心流程：兼容类型直接返回、拒绝抽象目标、获取或构建属性计划、
    /// 创建目标实例并逐属性读取源值、按需转换类型后写入目标属性；源属性为 null 时向目标写入 null。
    /// 目标为接口/抽象类型或无法创建实例时抛出 <see cref="InvalidOperationException"/>。
    /// </summary>
    /// <param name="source">非空源对象。</param>
    /// <param name="sourceType">用于读取属性的源类型。</param>
    /// <param name="destinationType">目标类型。</param>
    /// <returns>填充属性后的目标实例，或在类型兼容时直接返回源对象。</returns>
    private static object MapCore(object source, Type sourceType, Type destinationType)
    {
        // 目标类型可接收源对象时直接复用，避免不必要的实例创建与属性拷贝。
        if (destinationType.IsAssignableFrom(sourceType))
        {
            return source;
        }

        // 接口和抽象类型无法通过无参构造函数实例化，提前给出明确错误而不是让 Activator 返回模糊失败。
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
                // 源值为 null 时直接把 null 写入目标属性，保留引用类型/可空类型的空值语义。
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
    /// 构建一对源/目标类型的属性映射计划。
    /// 收集源类型公共可读实例属性并按名称忽略大小写去重，再扫描目标类型公共可写实例属性，仅保留能按同名找到源属性的项；
    /// 未匹配的目标属性保持默认值，源侧多余属性被忽略，结果数组会被缓存复用。
    /// </summary>
    /// <param name="pair">源类型与目标类型组成的缓存键。</param>
    /// <returns>已解析的目标属性类型与读写委托列表。</returns>
    private static PropertyMap[] BuildMap((Type Source, Type Destination) pair)
    {
        // 源属性只取可读实例属性并排除索引器；同名属性按忽略大小写去重，避免重名成员导致字典构建失败。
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
    /// 为源属性构建读取委托，把源实例转为属性值；委托随映射计划缓存，避免每次映射重复反射调用属性查找。
    /// </summary>
    /// <param name="property">源类型的公共可读属性。</param>
    /// <returns>接受源对象并返回属性值的委托。</returns>
    private static Func<object, object?> BuildGetter(PropertyInfo property)
        => source => property.GetValue(source);

    /// <summary>
    /// 为目标属性构建写入委托，把转换后的值赋给目标实例；委托随映射计划缓存复用。
    /// </summary>
    /// <param name="property">目标类型的公共可写属性。</param>
    /// <returns>接受目标实例与属性值的赋值委托。</returns>
    private static Action<object, object?> BuildSetter(PropertyInfo property)
        => (target, value) => property.SetValue(target, value);

    /// <summary>
    /// 将源值转换为目标属性所需类型。
    /// 先剥离 <see cref="Nullable{T}"/> 获取实际目标类型，类型已兼容则原样返回；
    /// 枚举支持字符串忽略大小写解析或数值转换，Guid 与 DateTime 支持字符串解析（DateTime 使用固定区域性），
    /// 其余类型交给 <see cref="Convert.ChangeType(object, Type, IFormatProvider)"/> 转换，无法转换时由转换方法抛出异常。
    /// </summary>
    /// <param name="value">非空源属性值。</param>
    /// <param name="destinationType">目标属性声明类型，可能为可空值类型。</param>
    /// <returns>可赋值给目标属性的转换结果。</returns>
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
    /// 单个属性映射的元数据条目：记录目标属性声明类型、源属性读取委托与目标属性写入委托，
    /// 以不可变记录形式缓存到映射计划中，供 <see cref="MapCore"/> 逐项执行赋值与类型转换。
    /// </summary>
    /// <param name="DestinationType">目标属性声明类型，用于判断是否需要值转换。</param>
    /// <param name="SourceGetter">读取源对象对应属性值的委托。</param>
    /// <param name="DestinationSetter">向目标对象写入属性值的委托。</param>
    private sealed record PropertyMap(
        Type DestinationType,
        Func<object, object?> SourceGetter,
        Action<object, object?> DestinationSetter);
}
