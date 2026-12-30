// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Middleware/ApiKeyAuthMiddleware.cs
// 主要职责：保护 /api/open 开放平台接口，校验 API Key、时间窗口、HMAC-SHA256 请求签名与 Nonce 防重放，并在请求结束后清理租户上下文。
// ------------------------------------------------------------
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SqlSugar;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Entities;
using CacheService = LunarXanadu.Core.Abstractions.ICacheService;

namespace LunarXanadu.Api.Middleware;

/// <summary>
/// 开放平台 API Key 签名鉴权中间件，在请求管道中位于认证与租户上下文之后、授权之前。
/// 仅拦截 /api/open 路径：要求提供 X-Api-Key、X-Timestamp、X-Nonce、X-Signature 四个请求头，校验 Unix 秒时间戳与服务器时间相差不超过 300 秒、Nonce 长度不超过 64、API Key 存在且启用未过期，再按“请求方法 + 路径与查询串 + 时间戳 + Nonce + 请求体 SHA-256”计算 HMAC-SHA256 签名并做固定时间比较。签名通过后检查并写入 300 秒 Nonce 缓存防重放、更新密钥最近使用时间、把密钥信息写入 HttpContext.Items 并设置租户上下文；finally 中始终重置 TenantContext。任何校验失败直接写出 401 JSON 响应并短路请求。
/// </summary>
public class ApiKeyAuthMiddleware
{
    /// <summary>
    /// 鉴权失败响应的 JSON 序列化配置，采用 Web 默认规则（camelCase 属性名、宽松编码），保证错误响应字段风格与 MVC 统一响应一致。
    /// </summary>
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    /// <summary>
    /// 请求管道中的下一个中间件委托，鉴权通过或非开放平台路径时调用，用于继续后续处理。
    /// </summary>
    private readonly RequestDelegate _next;

    /// <summary>
    /// 初始化 API Key 鉴权中间件并保存后续管道委托。
    /// next 参数由 ASP.NET Core 在构建管道时注入；构造阶段不解析配置也不访问数据库。
    /// </summary>
    public ApiKeyAuthMiddleware(RequestDelegate next) => _next = next;

    /// <summary>
    /// 对当前请求执行 API Key 签名鉴权或直接放行，并在结束时清理租户上下文。
    /// 非 /api/open 路径直接调用 _next 不做校验；开放平台请求按“请求头完整性、时间戳窗口、Nonce 长度、密钥状态、请求体读取与复位、签名固定时间比较、Nonce 防重放”的顺序校验，任一失败调用 FailAsync 返回 401 并返回。通过后记录密钥使用时间，把 ApiKeyId、ApiKeyName、ApiKeyTenantId 写入 HttpContext.Items 并把密钥租户写入 TenantContext，再调用 _next；无论成功、鉴权失败短路还是下游抛出异常，finally 都会执行 TenantContext.Reset。数据库或缓存访问异常不在本中间件吞掉，交由全局异常处理中间件转换为 500 响应。
    /// </summary>
    public async Task InvokeAsync(HttpContext context, ISqlSugarClient db, CacheService cache)
    {
        // 仅开放平台路由需要 API Key 鉴权，其余后台请求直接放行，避免额外的查库、读取请求体和缓存开销。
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
                // 四个签名要素缺一不可，缺失任一请求头都无法完成身份与完整性校验，直接短路返回 401。
                await FailAsync(context, "缺少 API Key 鉴权请求头");
                return;
            }

            // 时间戳采用 Unix 秒并要求与服务器时间相差不超过 300 秒，限制旧请求重放同时容忍一定时钟偏差。
            if (!long.TryParse(timestamp, out var unixSeconds)
                || Math.Abs(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - unixSeconds) > 300)
            {
                await FailAsync(context, "请求时间戳无效或已过期");
                return;
            }

            // 限制 Nonce 长度，避免超长值写入缓存键造成内存与键空间滥用。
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
                // 未找到、已停用或已过期统一返回相同提示，避免向调用方暴露密钥具体处于哪种失效状态。
                await FailAsync(context, "API Key 无效、已停用或已过期");
                return;
            }

            // 开启缓冲以允许重复读取请求体，后续读完后可复位并交给 MVC 模型绑定继续使用。
            context.Request.EnableBuffering();
            string body;
            using (var reader = new StreamReader(context.Request.Body, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true))
            {
                body = await reader.ReadToEndAsync();
            }

            // 读完请求体后必须回到流起始位置，否则后续控制器动作读取到的请求体为空。
            context.Request.Body.Position = 0;
            var bodyHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(body))).ToLowerInvariant();
            var pathAndQuery = $"{context.Request.Path}{context.Request.QueryString}";
            // 规范串按固定字段顺序以换行拼接，方法统一大写、摘要统一小写，保证服务端与签名调用方计算口径一致。
            var canonical = $"{context.Request.Method.ToUpperInvariant()}\n{pathAndQuery}\n{timestamp}\n{nonce}\n{bodyHash}";
            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(apiKey.SecretKey));
            var expected = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
            var actualBytes = Encoding.UTF8.GetBytes(signature.ToLowerInvariant());
            var expectedBytes = Encoding.UTF8.GetBytes(expected);
            // 先比较长度再用固定时间比较，避免普通字符串比较产生时序侧信道；十六进制统一转小写兼容不同大小写签名。
            if (actualBytes.Length != expectedBytes.Length || !CryptographicOperations.FixedTimeEquals(actualBytes, expectedBytes))
            {
                await FailAsync(context, "签名校验失败");
                return;
            }

            var nonceKey = $"apikey:nonce:{accessKey}:{nonce}";
            if (!string.IsNullOrEmpty(await cache.GetAsync<string>(nonceKey)))
            {
                // 同一密钥在有效期内重复使用相同 Nonce 视为重放请求，直接拒绝。
                await FailAsync(context, "重复的 Nonce，请勿重放请求");
                return;
            }

            // 签名校验通过后才写入 Nonce 缓存，避免无效签名请求占用缓存；TTL 与 300 秒时间戳窗口一致。
            // 当前为“先查询后写入”两步操作，极端并发下存在极小竞态窗口，严格防并发重放需依赖原子 SetNX 语义。
            await cache.SetAsync(nonceKey, "1", TimeSpan.FromSeconds(300));
            var now = DateTime.Now;
            await db.Updateable<SysApiKey>()
                .SetColumns(x => new SysApiKey { LastUsedTime = now })
                .Where(x => x.Id == apiKey.Id)
                .ExecuteCommandAsync();
            // 把密钥身份与租户写入请求项，供后续 OpenApi 控制器读取；这里不伪造登录用户主体。
            context.Items["ApiKeyId"] = apiKey.Id;
            context.Items["ApiKeyName"] = apiKey.Name;
            context.Items["ApiKeyTenantId"] = apiKey.TenantId;
            // 绑定密钥所属租户供 ORM 全局过滤与数据隔离使用，租户编号缺失或非法时回退到默认租户 1。
            TenantContext.Set(apiKey.TenantId > 0 ? apiKey.TenantId : 1);
            await _next(context);
        }
        finally
        {
            // 无论请求正常完成、鉴权失败提前返回还是下游抛出异常，都必须清理 AsyncLocal 租户上下文，防止污染后续处理链。
            TenantContext.Reset();
        }
    }

    /// <summary>
    /// 写出 401 鉴权失败响应并结束当前请求。
    /// message 为返回给调用方的失败原因；方法固定 HTTP 状态码 401、设置 UTF-8 JSON 内容类型，并使用与 MVC 相同的 Web JSON 配置序列化 ApiResult.Fail(401, message)。该方法只写响应不抛出异常，调用方在 await 后立即 return 以实现管道短路。
    /// </summary>
    private static async Task FailAsync(HttpContext context, string message)
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        context.Response.ContentType = "application/json; charset=utf-8";
        await context.Response.WriteAsJsonAsync(ApiResult.Fail(401, message), JsonOptions);
    }
}
