// ------------------------------------------------------------
// 文件说明：统一 API 响应模型与分页查询模型（Core 通用层）。
// 主要职责：定义所有接口统一返回结构（状态码、提示消息、业务数据、链路标识与时间戳）、
//           成功/失败响应工厂，以及分页请求参数规范化与分页结果载体，供控制器与全局异常处理共用。
// ------------------------------------------------------------
namespace LunarXanadu.Core.Common;

/// <summary>
/// 统一 API 响应公共字段契约。
/// 所有接口响应都包含状态码、消息、链路标识与时间戳，便于前端统一判断成功/失败、
/// 展示错误提示，并通过 TraceId 在服务端日志中定位同一次请求。
/// </summary>
public interface IApiResult
{
    /// <summary>
    /// 响应状态码：200 表示成功；400/401/403/404/409/500 等分别表示参数或业务错误、未认证、无权限、资源不存在、冲突或服务异常，前端据此决定处理分支。
    /// </summary>
    int Code { get; set; }

    /// <summary>
    /// 面向用户的提示消息：成功时默认为“操作成功”，失败时为异常或校验提示，前端可直接展示。
    /// </summary>
    string Message { get; set; }

    /// <summary>
    /// 本次请求的服务端链路追踪标识，用于把响应与后端日志关联排查；无法取得链路上下文时可为 null。
    /// </summary>
    string? TraceId { get; set; }

    /// <summary>
    /// 响应生成时刻的 Unix 时间戳，单位为毫秒（UTC），用于客户端时钟校对与响应新鲜度判断。
    /// </summary>
    long Timestamp { get; set; }
}

/// <summary>
/// 带业务数据的泛型统一响应包装。
/// 成功时 Code 为 200、Data 承载业务载荷；失败时 Code 为业务错误码、Message 说明原因、Data 为默认值。
/// 默认值适用于直接构造响应，实际接口通常通过 <see cref="Ok"/> 与 <see cref="Fail"/> 工厂方法创建。
/// </summary>
/// <typeparam name="T">成功响应中业务数据类型。</typeparam>
public class ApiResult<T> : IApiResult
{
    /// <summary>
    /// 业务/HTTP 语义状态码，默认 200 表示成功；全局异常处理或失败工厂会写入具体错误码（如 400、401、403、404、500）。
    /// </summary>
    public int Code { get; set; } = 200;

    /// <summary>
    /// 返回给用户的结果提示文案，默认“操作成功”；失败时由异常消息或调用方传入具体原因。
    /// </summary>
    public string Message { get; set; } = "操作成功";

    /// <summary>
    /// 成功时的业务数据载荷（DTO、实体集合、操作结果等）；失败或调用方未提供数据时为默认值。
    /// </summary>
    public T? Data { get; set; }

    /// <summary>
    /// 本次响应对应的链路追踪标识，通常由统一响应过滤器从当前请求链路回填，便于串联日志。
    /// </summary>
    public string? TraceId { get; set; }

    /// <summary>
    /// 响应生成时刻的 Unix 毫秒时间戳（UTC），对象初始化与工厂方法创建时都会刷新为当前时间。
    /// </summary>
    public long Timestamp { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    /// <summary>
    /// 创建成功响应：设置状态码为 200、写入数据载荷与提示消息，并把时间戳刷新为当前 UTC 毫秒。
    /// </summary>
    /// <param name="data">成功返回的业务数据，可为默认值（无数据）。</param>
    /// <param name="message">提示文案，默认“操作成功”。</param>
    /// <returns>成功语义的统一响应对象。</returns>
    public static ApiResult<T> Ok(T? data = default, string message = "操作成功")
        => new() { Code = 200, Message = message, Data = data, Timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() };

    /// <summary>
    /// 创建失败响应：写入调用方指定的错误码与错误消息，Data 保持默认值并刷新时间戳。
    /// 常用于业务层或统一异常处理返回可预期的失败结果。
    /// </summary>
    /// <param name="code">失败状态码或业务错误码。</param>
    /// <param name="message">面向用户的错误提示。</param>
    /// <returns>失败语义的统一响应对象。</returns>
    public static ApiResult<T> Fail(int code, string message)
        => new() { Code = code, Message = message, Timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() };
}

/// <summary>
/// 非泛型统一响应工厂辅助类。
/// 用于未确定具体泛型类型或不需要强类型数据的接口场景，实际返回 <see cref="ApiResult{T}"/> 的 object 包装，
/// 让控制器可直接调用简洁的 <c>ApiResult.Ok</c> 与 <c>ApiResult.Fail</c>。
/// </summary>
public static class ApiResult
{
    /// <summary>
    /// 创建携带任意数据对象的成功响应，内部委托泛型成功工厂，将数据装入 object 载荷、状态码设为 200 并刷新时间戳。
    /// </summary>
    /// <param name="data">要返回的业务数据，可为 null。</param>
    /// <param name="message">提示文案，默认“操作成功”。</param>
    /// <returns>成功语义的非泛型响应对象。</returns>
    public static ApiResult<object?> Ok(object? data = null, string message = "操作成功")
        => ApiResult<object?>.Ok(data, message);

    /// <summary>
    /// 创建不带业务数据的失败响应，内部委托泛型失败工厂，写入错误码与提示消息并刷新时间戳。
    /// </summary>
    /// <param name="code">失败状态码或业务错误码。</param>
    /// <param name="message">面向用户的错误提示。</param>
    /// <returns>失败语义的非泛型响应对象。</returns>
    public static ApiResult<object?> Fail(int code, string message)
        => ApiResult<object?>.Fail(code, message);
}

/// <summary>
/// 分页查询结果模型。
/// 同时返回当前页数据、满足条件的总记录数、规范化后的页码与每页条数，
/// 供前端分页器展示总数并计算总页数；应配合 <see cref="PagedQuery"/> 的规范化结果使用。
/// </summary>
/// <typeparam name="T">当前页列表元素类型。</typeparam>
public class PageResult<T>
{
    /// <summary>
    /// 当前页的数据列表，默认空集合；数量不超过请求规范化后的 PageSize。
    /// </summary>
    public List<T> Items { get; set; } = [];

    /// <summary>
    /// 满足查询条件的总记录数（分页前的总数量），用于前端计算总页数与分页控件。
    /// </summary>
    public int Total { get; set; }

    /// <summary>
    /// 当前页码，从 1 开始，应等于请求使用的规范化页码。
    /// </summary>
    public int PageIndex { get; set; }

    /// <summary>
    /// 每页条数，应等于请求使用的规范化每页条数（范围 1 至 200）。
    /// </summary>
    public int PageSize { get; set; }
}

/// <summary>
/// 分页查询请求基类/复用模型。
/// 定义页码、每页条数与通用关键字参数，并提供只读规范化属性把非法分页参数钳制到安全范围，
/// 避免负数页码或超大 PageSize 生成异常 SQL 或一次拉取过多数据。
/// </summary>
public class PagedQuery
{
    /// <summary>
    /// 单页最大条数上限（200）：即使客户端传入更大值，<see cref="NormalizedPageSize"/> 也会钳制到该值，
    /// 防止一次拉取过多数据拖垮数据库或占用过量内存。
    /// </summary>
    private const int MaxPageSize = 200;

    /// <summary>
    /// 请求页码，从 1 开始，默认 1；小于 1 的非法值不会直接使用，查询时应取 <see cref="NormalizedPageIndex"/>。
    /// </summary>
    public int PageIndex { get; set; } = 1;

    /// <summary>
    /// 请求每页条数，默认 20；小于 1 或大于 200 的值会被 <see cref="NormalizedPageSize"/> 钳制到合法范围。
    /// </summary>
    public int PageSize { get; set; } = 20;

    /// <summary>
    /// 可选搜索关键字，通常用于按名称、编码或备注模糊过滤；具体匹配字段由各业务查询实现决定，空白视为不过滤。
    /// </summary>
    public string? Keyword { get; set; }

    /// <summary>
    /// 规范化后的页码：始终不小于 1，当请求传入 0 或负数时自动修正为 1，供查询分页与回填响应使用。
    /// </summary>
    public int NormalizedPageIndex => Math.Max(1, PageIndex);

    /// <summary>
    /// 规范化后的每页条数：将请求值钳制在 1 至 200（<c>MaxPageSize</c>）之间，防止分页参数越界。
    /// </summary>
    public int NormalizedPageSize => Math.Clamp(PageSize, 1, MaxPageSize);
}
