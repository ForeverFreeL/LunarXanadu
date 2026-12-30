// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/SystemManagement/EmailService.cs（邮件发送与日志应用服务）
// 主要职责：负责读取邮件配置、分页/详情查询邮件发送日志、发送邮件并记录 sys_email_log。
//           发送支持 Smtp 真实投递与 Log 日志模拟两种模式；无论成功失败都会更新日志状态、
//           发布 EmailSentEvent 领域事件，发送失败时在落库后抛出业务异常。
// ------------------------------------------------------------
using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Logging;
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Framework.SystemManagement;

/// <summary>
/// 邮件发送应用服务：提供邮件配置脱敏查询、发送日志分页/详情查询、邮件发送与状态落库。
/// 发送时先写入一条 Status=0 的 sys_email_log，再按 Mode 选择 Smtp 真实发送或 Log 模拟发送；
/// 结果回写日志（成功 Status=1 并记录 SentTime，失败记录截断后的错误信息），随后发布 EmailSentEvent，
/// 若发送报错还会向调用方抛出 BusinessException，便于前端感知失败同时保留完整审计轨迹。
/// </summary>
public class EmailService
{
    /// <summary>SqlSugar 数据库客户端，用于读写 sys_email_log 邮件发送日志。</summary>
    private readonly ISqlSugarClient _db;
    /// <summary>邮件配置：发送模式（Log/Smtp）、SMTP 主机端口、SSL、发件人、账号密码与超时时间。</summary>
    private readonly EmailSettings _settings;
    /// <summary>领域事件总线，用于在邮件发送完成后发布 EmailSentEvent 通知其他订阅方。</summary>
    private readonly IEventBus _eventBus;
    /// <summary>日志记录器，用于记录 SMTP 发送失败等异常详情。</summary>
    private readonly ILogger<EmailService> _logger;

    /// <summary>
    /// 构造函数：注入数据库客户端、邮件配置、领域事件总线与日志记录器。
    /// </summary>
    public EmailService(
        ISqlSugarClient db,
        EmailSettings settings,
        IEventBus eventBus,
        ILogger<EmailService> logger)
    {
        _db = db;
        _settings = settings;
        _eventBus = eventBus;
        _logger = logger;
    }

    /// <summary>
    /// 获取当前生效的邮件配置（不含 SMTP 用户名/密码等敏感凭证），用于管理端展示发送模式与连接参数。
    /// </summary>
    public EmailConfigDto GetConfig() => new()
    {
        Mode = _settings.Mode,
        Host = _settings.Host,
        Port = _settings.Port,
        UseSsl = _settings.UseSsl,
        FromAddress = _settings.FromAddress,
        FromName = _settings.FromName,
        TimeoutSeconds = _settings.TimeoutSeconds
    };

    /// <summary>
    /// 分页查询邮件发送日志：仅返回未删除记录，可按发送状态（0 失败 / 1 成功）过滤，
    /// 关键字同时模糊匹配收件人地址、主题与正文；结果按 Id 倒序返回。
    /// </summary>
    public async Task<PageResult<EmailLogDto>> GetPageAsync(EmailLogQuery query)
    {
        var keyword = query.Keyword?.Trim();
        RefAsync<int> total = 0;
        var list = await _db.Queryable<SysEmailLog>()
            .Where(x => !x.IsDeleted)
            .WhereIF(query.Status.HasValue, x => x.Status == query.Status!.Value)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x =>
                x.ToAddress.Contains(keyword!) ||
                x.Subject.Contains(keyword!) ||
                (x.Body != null && x.Body.Contains(keyword!)))
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);

        return new PageResult<EmailLogDto>
        {
            Items = list.Select(ToDto).ToList(),
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

    /// <summary>
    /// 查询单条邮件发送日志详情，记录不存在或已逻辑删除时抛出 404 业务异常。
    /// </summary>
    public async Task<EmailLogDto> GetAsync(long id) => ToDto(await FindAsync(id));

    /// <summary>
    /// 发送邮件并记录审计日志：
    /// 1. 校验并规范化收件人邮箱格式（基于 MailAddress 规则）；
    /// 2. 先插入 Status=0 的 sys_email_log，确保发送失败也留下可追溯记录；
    /// 3. 仅当配置 Mode 为 Smtp（忽略大小写）时执行真实 SMTP 投递，其余情况按 Log 模式模拟发送直接视为成功；
    /// 4. 根据发送结果回写状态、SentTime 与截断到 2000 字符的错误信息，并发布 EmailSentEvent 领域事件；
    /// 5. 发送失败时在日志落库并发布事件后抛出 BusinessException 通知调用方。
    /// </summary>
    /// <param name="request">发送请求：收件人、主题、正文与是否 HTML。</param>
    /// <param name="account">当前操作账号，写入日志 CreateBy/UpdateBy。</param>
    /// <returns>发送成功后的日志 DTO；失败时不会返回。</returns>
    public async Task<EmailLogDto> SendAsync(SendEmailRequest request, string account)
    {
        var to = request.To.Trim();
        if (!MailAddress.TryCreate(to, out _))
        {
            throw new BusinessException("收件人邮箱格式不正确");
        }

        var now = DateTime.Now;
        // 仅识别 Smtp 模式为真实发送，其余任意配置值一律降级为 Log 模拟，避免因拼写错误误发真实邮件
        var mode = string.Equals(_settings.Mode, "Smtp", StringComparison.OrdinalIgnoreCase) ? "Smtp" : "Log";
        var entity = new SysEmailLog
        {
            ToAddress = to,
            Subject = request.Subject.Trim(),
            Body = request.Body,
            IsHtml = request.IsHtml,
            // 初始状态置为 0，待真实/模拟发送结束后再更新
            Status = 0,
            Mode = mode,
            CreateBy = account,
            CreateTime = now
        };
        entity.Id = await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();

        Exception? sendError = null;
        try
        {
            // Log 模式不连接 SMTP 服务器，直接跳过发送步骤并记作成功，用于本地开发或邮件审计演示
            if (mode == "Smtp")
            {
                await SendViaSmtpAsync(to, entity.Subject, entity.Body, request.IsHtml);
            }
        }
        catch (Exception ex)
        {
            // 捕获投递异常但不中断流程，先完成失败日志落库与事件发布
            sendError = ex;
        }

        var sentTime = DateTime.Now;
        if (sendError is null)
        {
            entity.Status = 1;
            entity.SentTime = sentTime;
            entity.Error = null;
        }
        else
        {
            // 错误信息按字段长度（2000）截断，防止数据库写入溢出；同时输出含日志 Id 与收件人的告警
            entity.Status = 0;
            entity.Error = Truncate(sendError.Message, 2000);
            _logger.LogWarning(sendError, "邮件发送失败 EmailId={EmailId} To={To}", entity.Id, to);
        }

        entity.UpdateBy = account;
        entity.UpdateTime = sentTime;
        await _db.Updateable(entity).ExecuteCommandAsync();

        // 无论成功失败都发布事件，供审计/通知等订阅方感知发送结果
        await _eventBus.PublishAsync(new EmailSentEvent
        {
            EmailId = entity.Id,
            ToAddress = entity.ToAddress,
            Subject = entity.Subject,
            Success = entity.Status == 1,
            Error = entity.Error,
            SentTime = sentTime
        });

        // 日志与事件均已记录，此时再向调用方抛出业务异常提示发送失败
        if (sendError is not null)
        {
            throw new BusinessException($"邮件发送失败：{sendError.Message}");
        }

        return ToDto(entity);
    }

    /// <summary>
    /// 通过配置的 SMTP 服务器同步发送一封邮件：校验 Host 非空，
    /// 组装发件人（FromAddress/FromName）与收件人，按 UseSsl 开启 SSL，
    /// TimeoutSeconds 被限制在 1~120 秒后换算为毫秒；仅当配置了 UserName 时附带账号密码凭证。
    /// </summary>
    private async Task SendViaSmtpAsync(string to, string subject, string body, bool isHtml)
    {
        if (string.IsNullOrWhiteSpace(_settings.Host))
        {
            throw new BusinessException("未配置 SMTP 主机 Email:Host");
        }

        using var message = new MailMessage();
        message.From = new MailAddress(_settings.FromAddress, _settings.FromName);
        message.To.Add(to);
        message.Subject = subject;
        message.Body = body;
        message.IsBodyHtml = isHtml;

        using var client = new SmtpClient(_settings.Host, _settings.Port)
        {
            EnableSsl = _settings.UseSsl,
            DeliveryMethod = SmtpDeliveryMethod.Network,
            // 将超时限制在 1~120 秒，避免配置为 0/负值导致无限等待或过长阻塞请求线程
            Timeout = Math.Clamp(_settings.TimeoutSeconds, 1, 120) * 1000
        };
        // 部分内网中继无需认证；仅在配置了用户名时设置凭据，密码为空时按空字符串处理
        if (!string.IsNullOrWhiteSpace(_settings.UserName))
        {
            client.Credentials = new NetworkCredential(_settings.UserName, _settings.Password ?? string.Empty);
        }

        await client.SendMailAsync(message);
    }

    /// <summary>
    /// 按主键查找未删除的邮件日志记录，不存在时抛出 404 业务异常，供详情查询与发送流程复用。
    /// </summary>
    private async Task<SysEmailLog> FindAsync(long id)
    {
        var entity = await _db.Queryable<SysEmailLog>()
            .Where(x => x.Id == id && !x.IsDeleted)
            .FirstAsync();
        if (entity is null)
        {
            throw new BusinessException("邮件记录不存在或已删除", 404);
        }

        return entity;
    }

    /// <summary>
    /// 安全截断字符串到指定最大长度：空值原样返回，未超长原样返回，超长则截取前 maxLength 个字符。
    /// 用于将异常消息写入长度受限的 sys_email_log.error 字段。
    /// </summary>
    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        return value.Length <= maxLength ? value : value[..maxLength];
    }

    /// <summary>
    /// 将 SysEmailLog 实体映射为对外 EmailLogDto，保留发送状态、错误信息与模式等审计字段。
    /// </summary>
    private static EmailLogDto ToDto(SysEmailLog x) => new()
    {
        Id = x.Id,
        ToAddress = x.ToAddress,
        Subject = x.Subject,
        Body = x.Body,
        IsHtml = x.IsHtml,
        Status = x.Status,
        Error = x.Error,
        Mode = x.Mode,
        SentTime = x.SentTime,
        CreateBy = x.CreateBy,
        CreateTime = x.CreateTime
    };
}
