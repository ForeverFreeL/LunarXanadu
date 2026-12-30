// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Middleware/ApiKeyAuthMiddleware.cs（Web API 控制器、中间件、过滤器与后台服务）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Entities;
using CacheService = LunarXanadu.Core.Abstractions.ICacheService;

namespace LunarXanadu.Api.Middleware;

/// <summary>开放平台 API Key 签名鉴权：校验 HMAC-SHA256 签名、时间窗口与 Nonce 防重放。</summary>
public class ApiKeyAuthMiddleware
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly RequestDelegate _next;

    /// <summary>
    /// 构造函数：初始化 ApiKeyAuthMiddleware 实例及其依赖
    /// </summary>
    public ApiKeyAuthMiddleware(RequestDelegate next) => _next = next;

    /// <summary>
    /// 调用（ApiKeyAuthMiddleware.InvokeAsync）
    /// </summary>
    public async Task InvokeAsync(HttpContext context, ISqlSugarClient db, CacheService cache)
    {
        if (!context.Request.Path.StartsWithSegments("/api/open"))
        {
            await _next(context);
            return;
        }

        try
        {
            var accessKey = context.Request.Headers["X-Api-Key"].FirstOrDefault()?.Trim();
            var timestamp = context.Request.Headers["X-Timestamp"].FirstOrDefault()?.Trim();
            var nonce = context.Request.Headers["X-Nonce"].FirstOrDefault()?.Trim();
            var signature = context.Request.Headers["X-Signature"].FirstOrDefault()?.Trim();
            if (string.IsNullOrWhiteSpace(accessKey) || string.IsNullOrWhiteSpace(timestamp)
                || string.IsNullOrWhiteSpace(nonce) || string.IsNullOrWhiteSpace(signature))
            {
                await FailAsync(context, "缺少 API Key 鉴权请求头");
                return;
            }

            if (!long.TryParse(timestamp, out var unixSeconds)
                || Math.Abs(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - unixSeconds) > 300)
            {
                await FailAsync(context, "请求时间戳无效或已过期");
                return;
            }

            if (nonce.Length > 64)
            {
                await FailAsync(context, "Nonce 长度不能超过 64");
                return;
            }

            var apiKey = await db.Queryable<SysApiKey>()
                .Where(x => x.AccessKey == accessKey && !x.IsDeleted)
                .FirstAsync();
            if (apiKey is null || apiKey.Status != 1 || (apiKey.ExpireTime.HasValue && apiKey.ExpireTime.Value <= DateTime.Now))
            {
                await FailAsync(context, "API Key 无效、已停用或已过期");
                return;
            }

            context.Request.EnableBuffering();
            string body;
            using (var reader = new StreamReader(context.Request.Body, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true))
            {
                body = await reader.ReadToEndAsync();
            }

            context.Request.Body.Position = 0;
            var bodyHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(body))).ToLowerInvariant();
            var pathAndQuery = $"{context.Request.Path}{context.Request.QueryString}";
            var canonical = $"{context.Request.Method.ToUpperInvariant()}\n{pathAndQuery}\n{timestamp}\n{nonce}\n{bodyHash}";
            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(apiKey.SecretKey));
            var expected = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
            var actualBytes = Encoding.UTF8.GetBytes(signature.ToLowerInvariant());
            var expectedBytes = Encoding.UTF8.GetBytes(expected);
            if (actualBytes.Length != expectedBytes.Length || !CryptographicOperations.FixedTimeEquals(actualBytes, expectedBytes))
            {
                await FailAsync(context, "签名校验失败");
                return;
            }

            var nonceKey = $"apikey:nonce:{accessKey}:{nonce}";
            if (!string.IsNullOrEmpty(await cache.GetAsync<string>(nonceKey)))
            {
                await FailAsync(context, "重复的 Nonce，请勿重放请求");
                return;
            }

            await cache.SetAsync(nonceKey, "1", TimeSpan.FromSeconds(300));
            var now = DateTime.Now;
            await db.Updateable<SysApiKey>()
                .SetColumns(x => new SysApiKey { LastUsedTime = now })
                .Where(x => x.Id == apiKey.Id)
                .ExecuteCommandAsync();
            context.Items["ApiKeyId"] = apiKey.Id;
            context.Items["ApiKeyName"] = apiKey.Name;
            context.Items["ApiKeyTenantId"] = apiKey.TenantId;
            TenantContext.Set(apiKey.TenantId > 0 ? apiKey.TenantId : 1);
            await _next(context);
        }
        finally
        {
            TenantContext.Reset();
        }
    }

    /// <summary>
    /// 处理 FailAsync 相关业务逻辑（ApiKeyAuthMiddleware.FailAsync）
    /// </summary>
    private static async Task FailAsync(HttpContext context, string message)
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        context.Response.ContentType = "application/json; charset=utf-8";
        await context.Response.WriteAsJsonAsync(ApiResult.Fail(401, message), JsonOptions);
    }
}
