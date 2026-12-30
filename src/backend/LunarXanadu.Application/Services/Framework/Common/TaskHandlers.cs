// 后台任务处理器集合：按任务类型名称（Name）分发给 BackgroundTaskWorker 执行队列中的任务，载入内置清理、邮件发送与异常模拟任务。
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Framework.Common;

/// <summary>
/// 空操作示例任务：不访问数据库或外部系统，仅把传入负载拼入结果字符串，用于验证后台任务队列、状态流转和前端展示链路。
/// </summary>
public class NoopTaskHandler : ITaskHandler
{
    /// <summary>任务类型标识，与后台任务提交接口传入的 type 匹配。</summary>
    public string Name => "noop";
    /// <summary>任务描述，展示在任务类型列表中，说明该任务只原样返回输入负载。</summary>
    public string Description => "空操作示例任务，直接返回执行结果";

    /// <summary>
    /// 执行空操作：负载为空时返回固定文本 “noop executed”，有负载时附带裁剪后的负载内容，便于在任务日志中确认参数传递。
    /// </summary>
    public Task<string?> ExecuteAsync(string? payload, CancellationToken cancellationToken = default)
        => Task.FromResult<string?>(string.IsNullOrWhiteSpace(payload) ? "noop executed" : $"noop executed: {payload.Trim()}");
}

/// <summary>
/// 在线会话清理任务：删除 sys_online_session 中 ExpiresAt 已早于当前时间的过期会话记录，
/// 通常由定时任务调度，避免失效会话长期堆积影响在线用户统计。
/// </summary>
public class CleanupOnlineSessionsHandler : ITaskHandler
{
    private readonly ISqlSugarClient _db;

    /// <summary>注入 SqlSugar 数据库客户端，用于按过期时间清理在线会话表记录。</summary>
    public CleanupOnlineSessionsHandler(ISqlSugarClient db)
    {
        _db = db;
    }

    /// <summary>任务类型标识：cleanup-online-sessions。</summary>
    public string Name => "cleanup-online-sessions";
    /// <summary>任务描述：清理已过期的在线用户会话。</summary>
    public string Description => "清理已过期的在线用户会话";

    /// <summary>
    /// 执行过期会话清理：按 ExpiresAt ≤ 当前时间批量删除记录，返回实际删除条数用于任务结果展示和日志记录。
    /// </summary>
    public async Task<string?> ExecuteAsync(string? payload, CancellationToken cancellationToken = default)
    {
        var now = DateTime.Now;
        var count = await _db.Deleteable<SysOnlineSession>()
            .Where(x => x.ExpiresAt <= now)
            .ExecuteCommandAsync();
        return $"cleaned {count} expired online sessions";
    }
}

/// <summary>
/// 已结束后台任务清理任务：删除状态为已结束（Status ≥ 2）且 FinishedAt 早于 7 天前的后台任务记录，
/// 防止任务历史无限增长，同时保留最近一周的任务供排查。
/// </summary>
public class CleanupFinishedTasksHandler : ITaskHandler
{
    private readonly ISqlSugarClient _db;

    /// <summary>注入 SqlSugar 数据库客户端，用于清理已结束的后台任务历史记录。</summary>
    public CleanupFinishedTasksHandler(ISqlSugarClient db)
    {
        _db = db;
    }

    /// <summary>任务类型标识：cleanup-finished-tasks。</summary>
    public string Name => "cleanup-finished-tasks";
    /// <summary>任务描述：清理 7 天前已结束的后台任务记录。</summary>
    public string Description => "清理 7 天前已结束的后台任务记录";

    /// <summary>
    /// 执行任务历史清理：仅删除状态已结束且完成时间超过 7 天的记录，返回删除条数。
    /// </summary>
    public async Task<string?> ExecuteAsync(string? payload, CancellationToken cancellationToken = default)
    {
        var threshold = DateTime.Now.AddDays(-7);
        var count = await _db.Deleteable<SysBackgroundTask>()
            .Where(x => x.Status >= 2 && x.FinishedAt != null && x.FinishedAt <= threshold)
            .ExecuteCommandAsync();
        return $"cleaned {count} finished background tasks";
    }
}

/// <summary>
/// 异步发送邮件任务：解析 JSON 负载中的收件人、主题、正文、是否 HTML 与操作账号，
/// 调用 EmailService 按当前邮件模式发送并写入邮件日志，返回日志编号与收件人用于任务结果追踪。
/// </summary>
public class SendEmailTaskHandler : ITaskHandler, ITaskHandlerSchemaProvider
{
    /// <summary>邮件发送处理器的动态表单字段定义：收件人、主题、正文、是否 HTML 与操作账号。</summary>
    private static readonly IReadOnlyList<TaskHandlerFieldDto> SchemaFields = new List<TaskHandlerFieldDto>
    {
        new() { Key = "to", Label = "收件人", Type = "string", Required = true, Placeholder = "user@example.com" },
        new() { Key = "subject", Label = "邮件主题", Type = "string", Required = true, Placeholder = "任务通知" },
        new() { Key = "body", Label = "邮件正文", Type = "textarea", Placeholder = "邮件正文内容" },
        new() { Key = "isHtml", Label = "HTML 正文", Type = "boolean", Help = "开启后正文按 HTML 解析" },
        new() { Key = "account", Label = "操作账号", Type = "string", Placeholder = "task-queue", Help = "记录到邮件发送日志的操作账号，可留空" }
    };

    private readonly EmailService _emailService;

    /// <summary>注入邮件服务，负责实际 SMTP/日志/HTTP 发送与邮件发送日志落库。</summary>
    public SendEmailTaskHandler(EmailService emailService)
    {
        _emailService = emailService;
    }

    /// <summary>任务类型标识：send-email。</summary>
    public string Name => "send-email";
    /// <summary>任务描述：说明负载 JSON 字段结构（to/subject/body/isHtml/account）。</summary>
    public string Description => "异步发送邮件，参数 JSON：{to,subject,body,isHtml,account?}";
    /// <summary>处理器分类：通知。</summary>
    public string Category => "通知";
    /// <summary>风险等级：低，仅发送站内配置的邮件服务。</summary>
    public string RiskLevel => "low";
    /// <summary>参数示例 JSON。</summary>
    public string PayloadExample => "{\"to\":\"user@example.com\",\"subject\":\"任务通知\",\"body\":\"来自定时任务的内容\",\"isHtml\":false,\"account\":\"task-queue\"}";
    /// <summary>动态表单字段定义。</summary>
    public IReadOnlyList<TaskHandlerFieldDto> Fields => SchemaFields;

    /// <summary>
    /// 执行邮件发送：校验负载非空并解析 JSON 字段，调用 EmailService.SendAsync 写入发送日志；
    /// 缺少参数或 JSON 非法时抛出异常，由后台任务 Worker 记录失败状态与错误信息。
    /// </summary>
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

/// <summary>
/// 按邮件模板异步发送任务：根据负载中的 templateCode 查询启用模板，用 variables 渲染主题和正文后发送，
/// 模板停用或缺少参数时直接失败，避免使用错误模板发送邮件。
/// </summary>
public class SendEmailTemplateTaskHandler : ITaskHandler, ITaskHandlerSchemaProvider
{
    /// <summary>模板邮件处理器的动态表单字段定义：收件人、模板编码、模板变量与操作账号。</summary>
    private static readonly IReadOnlyList<TaskHandlerFieldDto> SchemaFields = new List<TaskHandlerFieldDto>
    {
        new() { Key = "to", Label = "收件人", Type = "string", Required = true, Placeholder = "user@example.com" },
        new() { Key = "templateCode", Label = "模板编码", Type = "string", Required = true, Placeholder = "welcome" },
        new() { Key = "variables", Label = "模板变量", Type = "json", Placeholder = "{\"name\":\"张三\"}", Help = "JSON 对象，键名对应模板中的 {{占位符}}" },
        new() { Key = "account", Label = "操作账号", Type = "string", Placeholder = "task-queue", Help = "记录到邮件发送日志的操作账号，可留空" }
    };

    private readonly EmailTemplateService _templateService;
    private readonly EmailService _emailService;

    /// <summary>注入邮件模板服务（查询/渲染模板）与邮件服务（实际发送并落日志）。</summary>
    public SendEmailTemplateTaskHandler(EmailTemplateService templateService, EmailService emailService)
    {
        _templateService = templateService;
        _emailService = emailService;
    }

    /// <summary>任务类型标识：send-email-template。</summary>
    public string Name => "send-email-template";
    /// <summary>任务描述：说明负载 JSON 字段结构（to/templateCode/variables/account）。</summary>
    public string Description => "按模板异步发送邮件，参数 JSON：{to,templateCode,variables:{},account?}";
    /// <summary>处理器分类：通知。</summary>
    public string Category => "通知";
    /// <summary>风险等级：低，仅使用已配置的模板与邮件服务。</summary>
    public string RiskLevel => "low";
    /// <summary>参数示例 JSON。</summary>
    public string PayloadExample => "{\"to\":\"user@example.com\",\"templateCode\":\"welcome\",\"variables\":{},\"account\":\"task-queue\"}";
    /// <summary>动态表单字段定义。</summary>
    public IReadOnlyList<TaskHandlerFieldDto> Fields => SchemaFields;

    /// <summary>
    /// 执行模板邮件发送：解析并校验 templateCode，读取启用模板，将 variables 中的字符串/非字符串值统一转成字符串后渲染模板，
    /// 再委托 EmailService 发送并返回日志编号、收件人与模板编码。
    /// </summary>
    public async Task<string?> ExecuteAsync(string? payload, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(payload))
        {
            throw new ArgumentException("send-email-template 缺少参数 JSON");
        }

        using var doc = System.Text.Json.JsonDocument.Parse(payload);
        var root = doc.RootElement;
        string Get(string name, string fallback = "") =>
            root.TryGetProperty(name, out var el) && el.ValueKind == System.Text.Json.JsonValueKind.String ? el.GetString() ?? fallback : fallback;
        var templateCode = Get("templateCode");
        if (templateCode.Length == 0) throw new ArgumentException("send-email-template 缺少 templateCode");
        var template = await _templateService.GetByCodeAsync(templateCode);
        if (template.Status != 1) throw new InvalidOperationException($"邮件模板 {templateCode} 已停用");
        var variables = new Dictionary<string, string>();
        if (root.TryGetProperty("variables", out var varsEl) && varsEl.ValueKind == System.Text.Json.JsonValueKind.Object)
        {
            foreach (var property in varsEl.EnumerateObject())
            {
                variables[property.Name] = property.Value.ValueKind == System.Text.Json.JsonValueKind.String
                    ? property.Value.GetString() ?? string.Empty
                    : property.Value.GetRawText();
            }
        }

        var rendered = _templateService.RenderTemplate(template, variables);
        var account = Get("account", "task-queue");
        var log = await _emailService.SendAsync(new LunarXanadu.Core.Dtos.SendEmailRequest
        {
            To = Get("to"),
            Subject = rendered.Subject,
            Body = rendered.Body,
            IsHtml = template.IsHtml
        }, account);
        return $"template email sent id={log.Id} to={log.ToAddress} template={template.Code}";
    }
}

/// <summary>
/// 异常模拟任务：不执行任何业务操作，直接抛出 InvalidOperationException，
/// 用于验证后台任务失败的错误记录、状态展示与重试流程。
/// </summary>
public class SimulateErrorTaskHandler : ITaskHandler
{
    /// <summary>任务类型标识：simulate-error。</summary>
    public string Name => "simulate-error";
    /// <summary>任务描述：模拟执行失败，用于验证失败状态与重试流程。</summary>
    public string Description => "模拟执行失败，用于验证失败状态与重试流程";

    /// <summary>
    /// 始终抛出异常：异常消息包含输入负载（为空时使用固定文案），供测试断言失败原因是否正确写入任务记录。
    /// </summary>
    public Task<string?> ExecuteAsync(string? payload, CancellationToken cancellationToken = default)
        => throw new InvalidOperationException(string.IsNullOrWhiteSpace(payload) ? "simulated task failure" : $"simulated task failure: {payload.Trim()}");
}
