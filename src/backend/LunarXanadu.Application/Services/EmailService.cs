using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Logging;
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

public class EmailService
{
    private readonly ISqlSugarClient _db;
    private readonly EmailSettings _settings;
    private readonly IEventBus _eventBus;
    private readonly ILogger<EmailService> _logger;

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

    public async Task<EmailLogDto> GetAsync(long id) => ToDto(await FindAsync(id));

    public async Task<EmailLogDto> SendAsync(SendEmailRequest request, string account)
    {
        var to = request.To.Trim();
        if (!MailAddress.TryCreate(to, out _))
        {
            throw new BusinessException("收件人邮箱格式不正确");
        }

        var now = DateTime.Now;
        var mode = string.Equals(_settings.Mode, "Smtp", StringComparison.OrdinalIgnoreCase) ? "Smtp" : "Log";
        var entity = new SysEmailLog
        {
            ToAddress = to,
            Subject = request.Subject.Trim(),
            Body = request.Body,
            IsHtml = request.IsHtml,
            Status = 0,
            Mode = mode,
            CreateBy = account,
            CreateTime = now
        };
        entity.Id = await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();

        Exception? sendError = null;
        try
        {
            if (mode == "Smtp")
            {
                await SendViaSmtpAsync(to, entity.Subject, entity.Body, request.IsHtml);
            }
        }
        catch (Exception ex)
        {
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
            entity.Status = 0;
            entity.Error = Truncate(sendError.Message, 2000);
            _logger.LogWarning(sendError, "邮件发送失败 EmailId={EmailId} To={To}", entity.Id, to);
        }

        entity.UpdateBy = account;
        entity.UpdateTime = sentTime;
        await _db.Updateable(entity).ExecuteCommandAsync();

        await _eventBus.PublishAsync(new EmailSentEvent
        {
            EmailId = entity.Id,
            ToAddress = entity.ToAddress,
            Subject = entity.Subject,
            Success = entity.Status == 1,
            Error = entity.Error,
            SentTime = sentTime
        });

        if (sendError is not null)
        {
            throw new BusinessException($"邮件发送失败：{sendError.Message}");
        }

        return ToDto(entity);
    }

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
            Timeout = Math.Clamp(_settings.TimeoutSeconds, 1, 120) * 1000
        };
        if (!string.IsNullOrWhiteSpace(_settings.UserName))
        {
            client.Credentials = new NetworkCredential(_settings.UserName, _settings.Password ?? string.Empty);
        }

        await client.SendMailAsync(message);
    }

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

    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        return value.Length <= maxLength ? value : value[..maxLength];
    }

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
