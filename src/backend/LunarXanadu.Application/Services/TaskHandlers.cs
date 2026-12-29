using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

public class NoopTaskHandler : ITaskHandler
{
    public string Name => "noop";
    public string Description => "空操作示例任务，直接返回执行结果";

    public Task<string?> ExecuteAsync(string? payload, CancellationToken cancellationToken = default)
        => Task.FromResult<string?>(string.IsNullOrWhiteSpace(payload) ? "noop executed" : $"noop executed: {payload.Trim()}");
}

public class CleanupOnlineSessionsHandler : ITaskHandler
{
    private readonly ISqlSugarClient _db;

    public CleanupOnlineSessionsHandler(ISqlSugarClient db)
    {
        _db = db;
    }

    public string Name => "cleanup-online-sessions";
    public string Description => "清理已过期的在线用户会话";

    public async Task<string?> ExecuteAsync(string? payload, CancellationToken cancellationToken = default)
    {
        var now = DateTime.Now;
        var count = await _db.Deleteable<SysOnlineSession>()
            .Where(x => x.ExpiresAt <= now)
            .ExecuteCommandAsync();
        return $"cleaned {count} expired online sessions";
    }
}

public class CleanupFinishedTasksHandler : ITaskHandler
{
    private readonly ISqlSugarClient _db;

    public CleanupFinishedTasksHandler(ISqlSugarClient db)
    {
        _db = db;
    }

    public string Name => "cleanup-finished-tasks";
    public string Description => "清理 7 天前已结束的后台任务记录";

    public async Task<string?> ExecuteAsync(string? payload, CancellationToken cancellationToken = default)
    {
        var threshold = DateTime.Now.AddDays(-7);
        var count = await _db.Deleteable<SysBackgroundTask>()
            .Where(x => x.Status >= 2 && x.FinishedAt != null && x.FinishedAt <= threshold)
            .ExecuteCommandAsync();
        return $"cleaned {count} finished background tasks";
    }
}

public class SendEmailTaskHandler : ITaskHandler
{
    private readonly EmailService _emailService;

    public SendEmailTaskHandler(EmailService emailService)
    {
        _emailService = emailService;
    }

    public string Name => "send-email";
    public string Description => "异步发送邮件，参数 JSON：{to,subject,body,isHtml,account?}";

    public async Task<string?> ExecuteAsync(string? payload, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(payload))
        {
            throw new ArgumentException("send-email 缺少参数 JSON");
        }

        using var doc = System.Text.Json.JsonDocument.Parse(payload);
        var root = doc.RootElement;
        string Get(string name, string fallback = "") =>
            root.TryGetProperty(name, out var el) && el.ValueKind == System.Text.Json.JsonValueKind.String ? el.GetString() ?? fallback : fallback;
        var isHtml = root.TryGetProperty("isHtml", out var htmlEl) && htmlEl.ValueKind == System.Text.Json.JsonValueKind.True;
        var account = Get("account", "task-queue");
        var log = await _emailService.SendAsync(new LunarXanadu.Core.Dtos.SendEmailRequest
        {
            To = Get("to"),
            Subject = Get("subject"),
            Body = Get("body"),
            IsHtml = isHtml
        }, account);
        return $"email sent id={log.Id} to={log.ToAddress}";
    }
}

public class SimulateErrorTaskHandler : ITaskHandler
{
    public string Name => "simulate-error";
    public string Description => "模拟执行失败，用于验证失败状态与重试流程";

    public Task<string?> ExecuteAsync(string? payload, CancellationToken cancellationToken = default)
        => throw new InvalidOperationException(string.IsNullOrWhiteSpace(payload) ? "simulated task failure" : $"simulated task failure: {payload.Trim()}");
}
