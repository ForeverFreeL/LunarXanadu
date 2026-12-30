// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Common/ApiResult.cs（核心领域模型、DTO、通用配置与抽象接口）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
namespace LunarXanadu.Core.Common;

/// <summary>
/// IApiResult：接口定义（src/backend/LunarXanadu.Core/Common/ApiResult.cs）
/// </summary>
public interface IApiResult
{
    /// <summary>
    /// 编码（IApiResult.Code）
    /// </summary>
    int Code { get; set; }
    /// <summary>
    /// 消息（IApiResult.Message）
    /// </summary>
    string Message { get; set; }
    /// <summary>
    /// 链路编号（IApiResult.TraceId）
    /// </summary>
    string? TraceId { get; set; }
    /// <summary>
    /// Timestamp（IApiResult.Timestamp）
    /// </summary>
    long Timestamp { get; set; }
}

/// <summary>
/// ApiResult：数据传输对象（src/backend/LunarXanadu.Core/Common/ApiResult.cs）
/// </summary>
public class ApiResult<T> : IApiResult
{
    /// <summary>
    /// Code 属性：编码
    /// </summary>
    public int Code { get; set; } = 200;
    /// <summary>
    /// Message 属性：消息
    /// </summary>
    public string Message { get; set; } = "操作成功";
    /// <summary>
    /// Data 属性：数据
    /// </summary>
    public T? Data { get; set; }
    /// <summary>
    /// TraceId 属性：链路编号
    /// </summary>
    public string? TraceId { get; set; }
    /// <summary>
    /// Timestamp 属性：Timestamp
    /// </summary>
    public long Timestamp { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    /// <summary>
    /// 处理 Ok 相关业务逻辑（ApiResult.Ok）
    /// </summary>
    public static ApiResult<T> Ok(T? data = default, string message = "操作成功")
        => new() { Code = 200, Message = message, Data = data, Timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() };

    /// <summary>
    /// 处理 Fail 相关业务逻辑（ApiResult.Fail）
    /// </summary>
    public static ApiResult<T> Fail(int code, string message)
        => new() { Code = code, Message = message, Timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() };
}

/// <summary>
/// ApiResult：数据传输对象（src/backend/LunarXanadu.Core/Common/ApiResult.cs）
/// </summary>
public static class ApiResult
{
    /// <summary>
    /// 处理 Ok 相关业务逻辑（ApiResult.Ok）
    /// </summary>
    public static ApiResult<object?> Ok(object? data = null, string message = "操作成功")
        => ApiResult<object?>.Ok(data, message);

    /// <summary>
    /// 处理 Fail 相关业务逻辑（ApiResult.Fail）
    /// </summary>
    public static ApiResult<object?> Fail(int code, string message)
        => ApiResult<object?>.Fail(code, message);
}

/// <summary>
/// PageResult：数据传输对象（src/backend/LunarXanadu.Core/Common/ApiResult.cs）
/// </summary>
public class PageResult<T>
{
    /// <summary>
    /// Items 属性：列表项
    /// </summary>
    public List<T> Items { get; set; } = [];
    /// <summary>
    /// Total 属性：总数
    /// </summary>
    public int Total { get; set; }
    /// <summary>
    /// PageIndex 属性：分页 Index
    /// </summary>
    public int PageIndex { get; set; }
    /// <summary>
    /// PageSize 属性：分页尺寸
    /// </summary>
    public int PageSize { get; set; }
}

/// <summary>
/// PagedQuery：数据传输对象（src/backend/LunarXanadu.Core/Common/ApiResult.cs）
/// </summary>
public class PagedQuery
{
    private const int MaxPageSize = 200;

    /// <summary>
    /// PageIndex 属性：分页 Index
    /// </summary>
    public int PageIndex { get; set; } = 1;
    /// <summary>
    /// PageSize 属性：分页尺寸
    /// </summary>
    public int PageSize { get; set; } = 20;
    /// <summary>
    /// Keyword 属性：关键字
    /// </summary>
    public string? Keyword { get; set; }

    /// <summary>
    /// NormalizedPageIndex 属性：规范化分页 Index
    /// </summary>
    public int NormalizedPageIndex => Math.Max(1, PageIndex);
    /// <summary>
    /// NormalizedPageSize 属性：规范化分页尺寸
    /// </summary>
    public int NormalizedPageSize => Math.Clamp(PageSize, 1, MaxPageSize);
}
