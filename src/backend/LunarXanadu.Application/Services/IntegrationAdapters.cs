// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/IntegrationAdapters.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Application.Services;

/// <summary>
/// RabbitMqEventPublisher：应用服务/处理器（src/backend/LunarXanadu.Application/Services/IntegrationAdapters.cs）
/// </summary>
public class RabbitMqEventPublisher
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly RabbitMqSettings _fallback;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<RabbitMqEventPublisher> _logger;
    private readonly object _lock = new();
    private IConnection? _connection;
    private IModel? _channel;
    private RabbitMqSettings _settings = new();
    private string _settingsKey = string.Empty;

    /// <summary>
    /// 构造函数：初始化 RabbitMqEventPublisher 实例及其依赖
    /// </summary>
    public RabbitMqEventPublisher(RabbitMqSettings settings, IServiceScopeFactory scopeFactory, ILogger<RabbitMqEventPublisher> logger)
    {
        _fallback = settings;
        _scopeFactory = scopeFactory;
        _logger = logger;
        _settings = settings;
    }

    /// <summary>
    /// 发布（RabbitMqEventPublisher.PublishAsync）
    /// </summary>
    public async Task PublishAsync(string eventName, string? payload)
    {
        await LoadSettingsAsync();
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

    /// <summary>
    /// 加载配置（RabbitMqEventPublisher.LoadSettingsAsync）
    /// </summary>
    private async Task LoadSettingsAsync()
    {
        using var scope = _scopeFactory.CreateScope();
        var config = scope.ServiceProvider.GetRequiredService<IntegrationConfigService>();
        var dto = await config.GetActiveAsync("mq");
        if (dto is null)
        {
            _settings = _fallback;
            return;
        }

        var json = IntegrationJson.Parse(dto.ConfigJson);
        var key = dto.Id + "|" + dto.ConfigJson;
        if (_settingsKey != key)
        {
            Reset();
            _settingsKey = key;
        }

        _settings = new RabbitMqSettings
        {
            Enabled = dto.Status == 1,
            Host = IntegrationJson.GetString(json, "host") ?? _fallback.Host,
            Port = IntegrationJson.GetInt(json, "port", _fallback.Port),
            UserName = IntegrationJson.GetString(json, "userName") ?? _fallback.UserName,
            Password = IntegrationJson.GetString(json, "password") ?? _fallback.Password,
            VirtualHost = IntegrationJson.GetString(json, "virtualHost") ?? _fallback.VirtualHost,
            Exchange = IntegrationJson.GetString(json, "exchange") ?? _fallback.Exchange,
            Queue = IntegrationJson.GetString(json, "queue") ?? _fallback.Queue
        };
    }

    /// <summary>
    /// 确保渠道（RabbitMqEventPublisher.EnsureChannel）
    /// </summary>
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

    /// <summary>
    /// 重置（RabbitMqEventPublisher.Reset）
    /// </summary>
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

/// <summary>
/// ElasticsearchService：应用服务/处理器（src/backend/LunarXanadu.Application/Services/IntegrationAdapters.cs）
/// </summary>
public class ElasticsearchService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly ElasticsearchSettings _fallback;
    private readonly IntegrationConfigService _configService;
    private readonly HttpClient _httpClient;
    private readonly ILogger<ElasticsearchService> _logger;

    /// <summary>
    /// 构造函数：初始化 ElasticsearchService 实例及其依赖
    /// </summary>
    public ElasticsearchService(ElasticsearchSettings settings, IntegrationConfigService configService, ILogger<ElasticsearchService> logger)
    {
        _fallback = settings;
        _configService = configService;
        _logger = logger;
        _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
    }

    /// <summary>
    /// Enabled 属性：已启用
    /// </summary>
    public bool Enabled => _fallback.Enabled || _configService.GetActiveAsync("elasticsearch").GetAwaiter().GetResult() is not null;

    private async Task<(bool Enabled, ElasticsearchSettings Settings)> ResolveAsync()
    {
        var dto = await _configService.GetActiveAsync("elasticsearch");
        if (dto is null)
        {
            return (_fallback.Enabled, _fallback);
        }

        var json = IntegrationJson.Parse(dto.ConfigJson);
        var settings = new ElasticsearchSettings
        {
            Enabled = dto.Status == 1,
            Url = IntegrationJson.GetString(json, "url") ?? _fallback.Url,
            Index = IntegrationJson.GetString(json, "index") ?? _fallback.Index,
            UserName = IntegrationJson.GetString(json, "userName"),
            Password = IntegrationJson.GetString(json, "password"),
            ApiKey = IntegrationJson.GetString(json, "apiKey")
        };
        return (settings.Enabled, settings);
    }

    /// <summary>
    /// 应用认证（ElasticsearchService.ApplyAuth）
    /// </summary>
    private void ApplyAuth(ElasticsearchSettings settings)
    {
        _httpClient.DefaultRequestHeaders.Authorization = null;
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

    /// <summary>
    /// 处理 IndexAsync 相关业务逻辑（ElasticsearchService.IndexAsync）
    /// </summary>
    public async Task IndexAsync(string type, object document)
    {
        var (enabled, settings) = await ResolveAsync();
        if (!enabled)
        {
            return;
        }

        try
        {
            ApplyAuth(settings);
            var url = $"{settings.Url.TrimEnd('/')}/{settings.Index}/_doc";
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

    /// <summary>
    /// 搜索（ElasticsearchService.SearchAsync）
    /// </summary>
    public async Task<string> SearchAsync(string? query, int size = 20)
    {
        var (enabled, settings) = await ResolveAsync();
        if (!enabled)
        {
            return "{\"enabled\":false,\"items\":[]}";
        }

        ApplyAuth(settings);
        var url = $"{settings.Url.TrimEnd('/')}/{settings.Index}/_search?size={Math.Clamp(size, 1, 100)}";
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
