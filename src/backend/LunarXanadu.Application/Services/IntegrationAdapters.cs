using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Application.Services;

public class RabbitMqEventPublisher
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly RabbitMqSettings _settings;
    private readonly ILogger<RabbitMqEventPublisher> _logger;
    private readonly object _lock = new();
    private IConnection? _connection;
    private IModel? _channel;

    public RabbitMqEventPublisher(RabbitMqSettings settings, ILogger<RabbitMqEventPublisher> logger)
    {
        _settings = settings;
        _logger = logger;
    }

    public async Task PublishAsync(string eventName, string? payload)
    {
        if (!_settings.Enabled)
        {
            return;
        }

        try
        {
            await Task.Run(() =>
            {
                lock (_lock)
                {
                    EnsureChannel();
                    var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
                    {
                        eventName,
                        payload,
                        publishedAt = DateTime.Now
                    }, JsonOptions));
                    var props = _channel!.CreateBasicProperties();
                    props.Persistent = true;
                    props.ContentType = "application/json";
                    props.Type = eventName;
                    _channel.BasicPublish(exchange: _settings.Exchange, routingKey: _settings.Queue, basicProperties: props, body: body);
                }
            });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "RabbitMQ 事件发布失败 Event={EventName}", eventName);
            Reset();
        }
    }

    private void EnsureChannel()
    {
        if (_connection?.IsOpen == true && _channel?.IsOpen == true)
        {
            return;
        }

        var factory = new ConnectionFactory
        {
            HostName = _settings.Host,
            Port = _settings.Port,
            UserName = _settings.UserName,
            Password = _settings.Password,
            VirtualHost = _settings.VirtualHost
        };
        _connection = factory.CreateConnection();
        _channel = _connection.CreateModel();
        _channel.ExchangeDeclare(_settings.Exchange, ExchangeType.Topic, durable: true, autoDelete: false);
        _channel.QueueDeclare(_settings.Queue, durable: true, exclusive: false, autoDelete: false);
        _channel.QueueBind(_settings.Queue, _settings.Exchange, _settings.Queue);
    }

    private void Reset()
    {
        lock (_lock)
        {
            try { _channel?.Dispose(); } catch { }
            try { _connection?.Dispose(); } catch { }
            _channel = null;
            _connection = null;
        }
    }
}

public class ElasticsearchService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly ElasticsearchSettings _settings;
    private readonly HttpClient _httpClient;
    private readonly ILogger<ElasticsearchService> _logger;

    public ElasticsearchService(ElasticsearchSettings settings, ILogger<ElasticsearchService> logger)
    {
        _settings = settings;
        _logger = logger;
        _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        if (!string.IsNullOrWhiteSpace(settings.ApiKey))
        {
            _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("ApiKey", settings.ApiKey);
        }
        else if (!string.IsNullOrWhiteSpace(settings.UserName))
        {
            var token = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{settings.UserName}:{settings.Password}"));
            _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", token);
        }
    }

    public bool Enabled => _settings.Enabled;

    public async Task IndexAsync(string type, object document)
    {
        if (!_settings.Enabled)
        {
            return;
        }

        try
        {
            var url = $"{_settings.Url.TrimEnd('/')}/{_settings.Index}/_doc";
            var content = new StringContent(JsonSerializer.Serialize(new { type, document, timestamp = DateTime.Now }, JsonOptions), Encoding.UTF8, "application/json");
            using var response = await _httpClient.PostAsync(url, content);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Elasticsearch 写入失败 Status={Status}", (int)response.StatusCode);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Elasticsearch 写入异常 Type={Type}", type);
        }
    }

    public async Task<string> SearchAsync(string? query, int size = 20)
    {
        if (!_settings.Enabled)
        {
            return "{\"enabled\":false,\"items\":[]}";
        }

        var url = $"{_settings.Url.TrimEnd('/')}/{_settings.Index}/_search?size={Math.Clamp(size, 1, 100)}";
        if (!string.IsNullOrWhiteSpace(query))
        {
            url += $"&q={Uri.EscapeDataString(query)}";
        }

        using var response = await _httpClient.GetAsync(url);
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
        {
            throw new BusinessException($"Elasticsearch 查询失败：{(int)response.StatusCode}");
        }

        return body;
    }
}
