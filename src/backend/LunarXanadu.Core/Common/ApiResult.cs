namespace LunarXanadu.Core.Common;

public interface IApiResult
{
    int Code { get; set; }
    string Message { get; set; }
    string? TraceId { get; set; }
    long Timestamp { get; set; }
}

public class ApiResult<T> : IApiResult
{
    public int Code { get; set; } = 200;
    public string Message { get; set; } = "操作成功";
    public T? Data { get; set; }
    public string? TraceId { get; set; }
    public long Timestamp { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    public static ApiResult<T> Ok(T? data = default, string message = "操作成功")
        => new() { Code = 200, Message = message, Data = data, Timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() };

    public static ApiResult<T> Fail(int code, string message)
        => new() { Code = code, Message = message, Timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() };
}

public static class ApiResult
{
    public static ApiResult<object?> Ok(object? data = null, string message = "操作成功")
        => ApiResult<object?>.Ok(data, message);

    public static ApiResult<object?> Fail(int code, string message)
        => ApiResult<object?>.Fail(code, message);
}

public class PageResult<T>
{
    public List<T> Items { get; set; } = [];
    public int Total { get; set; }
    public int PageIndex { get; set; }
    public int PageSize { get; set; }
}

public class PagedQuery
{
    private const int MaxPageSize = 200;

    public int PageIndex { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    public string? Keyword { get; set; }

    public int NormalizedPageIndex => Math.Max(1, PageIndex);
    public int NormalizedPageSize => Math.Clamp(PageSize, 1, MaxPageSize);
}
