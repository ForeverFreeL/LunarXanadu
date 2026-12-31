// ------------------------------------------------------------
// 文件说明：CaptchaService.cs 负责登录图形验证码的开关读取、随机码生成、SVG 图片渲染、
//          进程内一次性存储与校验核销，以及过期条目的清理。
// 存储说明：验证码保存在进程内 ConcurrentDictionary 中，适用于单实例部署；多实例部署时需改用共享缓存。
// 生命周期：验证码需在“获取验证码”与“提交登录”两个独立 HTTP 请求之间共享，因此注册为 Singleton；
//          读取系统配置时通过 IServiceScopeFactory 创建作用域解析请求级数据库客户端，避免单例捕获 Scoped 服务。
// ------------------------------------------------------------
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Framework.Auth;

/// <summary>
/// 登录图形验证码服务。从系统配置读取是否启用验证码，生成去除易混淆字符（I/O/0/1）的 4 位大写字母数字验证码，
/// 渲染带随机干扰线和噪点的 Base64 SVG 图片，并以验证码 ID 为键在进程内保存明文和过期时间；
/// 校验采用一次性核销语义，无论成功、过期还是失败都会移除记录，防止重放与暴力枚举。
/// 服务标注为单例以在多次请求之间共享验证码存储，读取配置时按次创建 DI 作用域获取数据库客户端。
/// </summary>
[AutoService(AutoServiceLifetime.Singleton)]
public class CaptchaService
{
    /// <summary>系统配置表中控制登录验证码开关的键名，值忽略大小写等于 true 时才启用验证码。</summary>
    private const string ConfigKey = "system.login.captcha.enabled";
    /// <summary>验证码字符集，去掉了易混淆的 I、O、0、1，降低用户识别难度。</summary>
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    /// <summary>验证码进程内存储表，键为随机 CaptchaId，值为明文验证码及 UTC 过期时间；并发访问安全。</summary>
    private readonly ConcurrentDictionary<string, CaptchaEntry> _store = new();
    /// <summary>依赖注入作用域工厂，用于在单例服务中按次创建作用域解析请求级数据库客户端。</summary>
    private readonly IServiceScopeFactory _scopeFactory;
    /// <summary>安全配置，提供验证码有效秒数等登录策略参数。</summary>
    private readonly SecuritySettings _settings;

    /// <summary>
    /// 注入依赖注入作用域工厂与安全配置，构造时仅初始化内存存储字典，不预加载配置也不触发生成逻辑。
    /// </summary>
    public CaptchaService(IServiceScopeFactory scopeFactory, SecuritySettings settings)
    {
        _scopeFactory = scopeFactory;
        _settings = settings;
    }

    /// <summary>
    /// 查询系统配置中登录验证码是否启用。仅当存在未删除的配置项且值去除空白后忽略大小写等于 "true" 时返回 true，
    /// 配置缺失、被删除或为其他值均视为关闭。
    /// </summary>
    public async Task<bool> IsEnabledAsync()
    {
        // 验证码服务为单例，不能直接持有请求作用域的数据库客户端；每次按当前请求上下文创建作用域读取配置。
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ISqlSugarClient>();
        var config = await db.Queryable<SysConfig>()
            .Where(x => x.ConfigKey == ConfigKey && !x.IsDeleted)
            .FirstAsync();

        return config?.ConfigValue?.Trim().Equals("true", StringComparison.OrdinalIgnoreCase) == true;
    }

    /// <summary>
    /// 生成一份图形验证码结果。验证码未启用时返回 Enabled=false；启用时先清理过期条目，
    /// 再生成随机 CaptchaId 与 4 位验证码写入内存存储（按配置的 CaptchaExpireSeconds 过期），
    /// 最后渲染 SVG 并编码为 data:image/svg+xml;base64 图片返回给前端。
    /// </summary>
    public async Task<CaptchaResultDto> CreateResultAsync()
    {
        if (!await IsEnabledAsync())
        {
            return new CaptchaResultDto { Enabled = false };
        }

        // 每次签发新验证码时顺手清理已过期条目，防止内存字典无限增长。
        CleanupExpired();
        var captchaId = Guid.NewGuid().ToString("N");
        var code = GenerateCode(4);
        var expiresAt = DateTime.UtcNow.AddSeconds(_settings.Login.CaptchaExpireSeconds);
        _store[captchaId] = new CaptchaEntry(code, expiresAt);

        var svg = BuildSvg(code);
        var image = "data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(svg));
        return new CaptchaResultDto
        {
            Enabled = true,
            CaptchaId = captchaId,
            Image = image
        };
    }

    /// <summary>
    /// 校验用户提交的图形验证码。CaptchaId 或验证码为空直接失败；以原子 TryRemove 取出并立即删除对应记录，
    /// 保证同一验证码只能被核销一次；随后判断是否超过 UTC 过期时间，并忽略大小写比较去除首尾空白后的验证码。
    /// </summary>
    public bool Validate(string? captchaId, string? captchaCode)
    {
        if (string.IsNullOrWhiteSpace(captchaId) || string.IsNullOrWhiteSpace(captchaCode))
        {
            return false;
        }

        // 验证码一次性使用：无论校验成功与否都移除，避免被重复尝试。
        if (!_store.TryRemove(captchaId.Trim(), out var entry))
        {
            return false;
        }

        // 记录已过期时同样按失败处理，过期时间使用 UTC 与生成时保持一致。
        if (entry.ExpiresAt < DateTime.UtcNow)
        {
            return false;
        }

        // 忽略大小写和首尾空白比对，提升用户输入容错率；字符集本身不含易混淆字符。
        return string.Equals(entry.Code, captchaCode.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 使用密码学安全随机数从固定字符集中逐位抽取，生成指定长度的大写字母数字验证码明文。
    /// </summary>
    private static string GenerateCode(int length)
    {
        var chars = new char[length];
        for (var i = 0; i < length; i++)
        {
            chars[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        }

        return new string(chars);
    }

    /// <summary>
    /// 将验证码明文渲染为 120×40 的 SVG 字符串：浅色圆角背景上叠加 5 条随机颜色干扰线、3 个随机圆形噪点，
    /// 并为每个字符随机设置位置偏移、旋转角度和颜色，增加自动识别难度。输出内容直接拼入 SVG，字符仅取自安全字符集。
    /// </summary>
    private static string BuildSvg(string code)
    {
        var palette = new[] { "#1677ff", "#13a8a8", "#52c41a", "#722ed1", "#fa8c16", "#eb2f96" };
        var sb = new StringBuilder();
        sb.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"120\" height=\"40\" viewBox=\"0 0 120 40\">");
        sb.Append("<rect width=\"120\" height=\"40\" rx=\"6\" fill=\"#f4f7fb\"/>");

        for (var i = 0; i < 5; i++)
        {
            var x1 = RandomNumberGenerator.GetInt32(0, 120);
            var y1 = RandomNumberGenerator.GetInt32(0, 40);
            var x2 = RandomNumberGenerator.GetInt32(0, 120);
            var y2 = RandomNumberGenerator.GetInt32(0, 40);
            var color = palette[RandomNumberGenerator.GetInt32(palette.Length)];
            sb.Append($"<line x1=\"{x1}\" y1=\"{y1}\" x2=\"{x2}\" y2=\"{y2}\" stroke=\"{color}\" stroke-width=\"1\" opacity=\"0.35\"/>");
        }

        for (var i = 0; i < 3; i++)
        {
            var cx = RandomNumberGenerator.GetInt32(10, 110);
            var cy = RandomNumberGenerator.GetInt32(8, 32);
            var r = RandomNumberGenerator.GetInt32(2, 5);
            var color = palette[RandomNumberGenerator.GetInt32(palette.Length)];
            sb.Append($"<circle cx=\"{cx}\" cy=\"{cy}\" r=\"{r}\" fill=\"{color}\" opacity=\"0.25\"/>");
        }

        for (var i = 0; i < code.Length; i++)
        {
            var x = 14 + i * 25 + RandomNumberGenerator.GetInt32(-2, 3);
            var y = 27 + RandomNumberGenerator.GetInt32(-3, 4);
            var angle = RandomNumberGenerator.GetInt32(-16, 17);
            var color = palette[RandomNumberGenerator.GetInt32(palette.Length)];
            sb.Append($"<text x=\"{x}\" y=\"{y}\" font-size=\"24\" font-family=\"Arial, sans-serif\" font-weight=\"700\" fill=\"{color}\" transform=\"rotate({angle} {x} {y})\">{code[i]}</text>");
        }

        sb.Append("</svg>");
        return sb.ToString();
    }

    /// <summary>
    /// 遍历进程内验证码存储，移除所有过期时间早于当前 UTC 时间的记录，仅做内存清理，不涉及持久化。
    /// </summary>
    private void CleanupExpired()
    {
        var now = DateTime.UtcNow;
        foreach (var pair in _store)
        {
            if (pair.Value.ExpiresAt < now)
            {
                _store.TryRemove(pair.Key, out _);
            }
        }
    }

    /// <summary>
    /// 进程内保存的单条验证码记录：Code 为未加密的验证码明文（仅比较用，不对外返回），ExpiresAt 为 UTC 过期时间。
    /// </summary>
    private sealed record CaptchaEntry(string Code, DateTime ExpiresAt);
}
