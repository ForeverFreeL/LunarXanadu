// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Modules/Integration/IntegrationAdapters.cs
// 主要职责：外部集成适配器。包含 RabbitMqEventPublisher（读取数据库激活的 mq 集成配置动态建立连接，
//           将领域事件发布到 RabbitMQ Topic 交换机并持久化消息）与 ElasticsearchService
//           （解析 elasticsearch 激活配置，以 ApiKey/Basic 认证写入与搜索文档）。
// ------------------------------------------------------------
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Application.Services.Modules.Integration;

/// <summary>
/// RabbitMQ 领域事件发布器（单例生命周期）：每次发布前从数据库读取状态为启用的 <c>mq</c> 集成配置，
/// 配置变化时自动关闭重建连接；将事件封装为 JSON（eventName、payload、publishedAt）并以持久化消息
/// 发布到配置的 Topic 交换机、以队列名作为 routingKey。未启用时静默跳过，发布失败记录告警并重置连接，
/// 不阻塞或中断业务流程。消费端由 RabbitMqConsumerHostedService 独立消费。
/// </summary>
[AutoService(AutoServiceLifetime.Singleton)]
public class RabbitMqEventPublisher
{
    /// <summary>JSON 序列化选项（Web 默认小驼峰），用于生成事件消息体和读取配置字段。</summary>
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    /// <summary>本地 appsettings 兜底 RabbitMQ 配置：数据库无激活配置或字段缺失时使用。</summary>
    private readonly RabbitMqSettings _fallback;
    /// <summary>作用域工厂：单例无法直接注入 Scoped 的 IntegrationConfigService，发布时按次创建作用域解析配置。</summary>
    private readonly IServiceScopeFactory _scopeFactory;
    /// <summary>日志记录器：发布失败时输出告警，便于观察消息队列可用性。</summary>
    private readonly ILogger<RabbitMqEventPublisher> _logger;
    /// <summary>连接与发布互斥锁：RabbitMQ IConnection/IModel 非线程安全，串行化发布和连接重置。</summary>
    private readonly object _lock = new();
    /// <summary>复用的 RabbitMQ 连接；断开或配置变更时置空并在下次发布时重建。</summary>
    private IConnection? _connection;
    /// <summary>复用的 RabbitMQ 信道；与连接一起按需创建、按配置变更或发送异常重置。</summary>
    private IModel? _channel;
    /// <summary>当前生效的 RabbitMQ 配置（由数据库激活配置与兜底配置合并而来）。</summary>
    private RabbitMqSettings _settings = new();
    /// <summary>上次加载配置的签名（Id 与 ConfigJson），用于检测配置是否发生变更。</summary>
    private string _settingsKey = string.Empty;

    /// <summary>
    /// 注入兜底 RabbitMQ 配置、作用域工厂和日志记录器；初始配置暂存兜底值，首次发布时会再加载数据库激活配置。
    /// </summary>
    public RabbitMqEventPublisher(RabbitMqSettings settings, IServiceScopeFactory scopeFactory, ILogger<RabbitMqEventPublisher> logger)
    {
        _fallback = settings;
        _scopeFactory = scopeFactory;
        _logger = logger;
        _settings = settings;
    }

    /// <summary>
    /// 发布领域事件到 RabbitMQ：先刷新数据库中的激活 mq 配置，未启用时直接返回；
    /// 启用后在后台线程并持有互斥锁确保连接/信道可用，将 eventName、payload 与发布时间序列化为 JSON，
    /// 以持久化、application/json、Type=eventName 的属性发送到配置的 Exchange 与 Queue 路由键。
    /// 任何连接或发送异常仅记录告警并重置连接（下次自动重连），不会向调用方抛出，保证业务事件总线降级可用。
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
            // 使用 Task.Run 将同步阻塞的 RabbitMQ 客户端调用移出调用线程，并在锁内串行化信道访问（客户端非线程安全）。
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
                    // 设置持久化投递模式，配合 durable 队列保证 Broker 重启后消息不因非持久化属性丢失。
                    props.Persistent = true;
                    props.ContentType = "application/json";
                    props.Type = eventName;
                    // 路由键使用队列名，与 EnsureChannel 中的 QueueBind 绑定键一致，Topic 交换机可直接路由到该队列。
                    _channel.BasicPublish(exchange: _settings.Exchange, routingKey: _settings.Queue, basicProperties: props, body: body);
                }
            });
        }
        catch (Exception ex)
        {
            // 发布失败属于集成辅助能力降级，仅记录告警并销毁可能损坏的连接，不向上抛出以免影响主业务事务。
            _logger.LogWarning(ex, "RabbitMQ 事件发布失败 Event={EventName}", eventName);
            Reset();
        }
    }

    /// <summary>
    /// 读取并合并 RabbitMQ 运行配置：通过独立 DI 作用域获取 Scoped 的 IntegrationConfigService，
    /// 查询 <c>mq</c> 分类最新启用配置；无激活配置时完全回退到本地兜底配置。
    /// 若配置 Id 或 ConfigJson 与上次不同则先重置连接，使新连接参数在下次发布生效；
    /// 各字段优先取配置 JSON（host/port/userName/password/virtualHost/exchange/queue），缺省字段回退兜底值。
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
        // 用配置 Id + 原始 JSON 作为签名：任一项变化都意味着连接参数可能改变，必须关闭旧连接重建。
        if (_settingsKey != key)
        {
            Reset();
            _settingsKey = key;
        }

        _settings = new RabbitMqSettings
        {
            // 配置记录状态为 1 才启用发布；GetActiveAsync 已只查启用行，这里再做防御性判断。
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
    /// 确保 RabbitMQ 连接与信道处于可用状态：已有打开连接且信道打开时直接复用；
    /// 否则按当前配置创建连接和信道，声明持久化、非自动删除的 Topic 交换机与持久化非独占队列，
    /// 并以队列名作为路由键将队列绑定到交换机。调用方必须已持有 <c>_lock</c>。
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
        // 声明持久化 Topic 交换机与队列，QueueBind 的 routingKey 使用队列名，与发布端保持一致。
        _channel.ExchangeDeclare(_settings.Exchange, ExchangeType.Topic, durable: true, autoDelete: false);
        _channel.QueueDeclare(_settings.Queue, durable: true, exclusive: false, autoDelete: false);
        _channel.QueueBind(_settings.Queue, _settings.Exchange, _settings.Queue);
    }

    /// <summary>
    /// 在互斥锁保护下释放并清空当前 RabbitMQ 信道与连接，忽略单个资源释放时的异常以确保两个引用都被重置，
    /// 供发布异常后自愈以及运行配置变化时关闭旧连接使用。
    /// </summary>
    private void Reset()
    {
        lock (_lock)
        {
            // 释放顺序先信道后连接；释放异常被吞掉仅用于清理阶段，不影响主流程继续重建。
            try { _channel?.Dispose(); } catch { }
            try { _connection?.Dispose(); } catch { }
            _channel = null;
            _connection = null;
        }
    }
}

/// <summary>
/// Elasticsearch 检索适配服务：每次操作解析当前生效配置，优先使用数据库中 <c>elasticsearch</c>
/// 分类的激活集成配置（url、index、userName、password、apiKey），无激活记录时回退到本地
/// ElasticsearchSettings。认证优先 ApiKey 头，其次 Basic；索引写入采用尽力而为策略（失败仅记日志），
/// 搜索查询失败则抛出业务异常。启用状态查询不校验远端连通性。
/// </summary>
public class ElasticsearchService
{
    /// <summary>JSON 序列化选项（Web 默认小驼峰），用于序列化写入文档与读取配置。</summary>
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    /// <summary>本地 appsettings 兜底 Elasticsearch 配置：数据库无激活配置时使用。</summary>
    private readonly ElasticsearchSettings _fallback;
    /// <summary>集成配置服务（Scoped）：按 elasticsearch 分类读取最新启用的动态连接配置。</summary>
    private readonly IntegrationConfigService _configService;
    /// <summary>HTTP 客户端：固定 5 秒超时，承载索引写入与搜索请求。</summary>
    private readonly HttpClient _httpClient;
    /// <summary>日志记录器：索引写入失败或异常时记录告警，查询失败则通过业务异常反馈调用方。</summary>
    private readonly ILogger<ElasticsearchService> _logger;

    /// <summary>
    /// 注入兜底 Elasticsearch 配置、集成配置服务和日志记录器，并创建 5 秒超时的 HTTP 客户端。
    /// </summary>
    public ElasticsearchService(ElasticsearchSettings settings, IntegrationConfigService configService, ILogger<ElasticsearchService> logger)
    {
        _fallback = settings;
        _configService = configService;
        _logger = logger;
        _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
    }

    /// <summary>
    /// 只读 Enabled 属性：本地兜底配置已启用，或数据库中存在激活的 elasticsearch 集成配置时返回 true。
    /// 该属性通过同步阻塞方式调用异步查询（供控制器状态接口使用），仅表示配置启用，不探测 Elasticsearch 是否可达。
    /// </summary>
    public bool Enabled => _fallback.Enabled || _configService.GetActiveAsync("elasticsearch").GetAwaiter().GetResult() is not null;

    /// <summary>
    /// 解析当前生效的 Elasticsearch 启用状态与连接设置：查询 <c>elasticsearch</c> 分类最新启用配置，
    /// 不存在时整体回退到本地兜底配置；存在时 Enabled 取配置行 Status 是否等于 1，
    /// Url/Index 缺失时回退兜底值，认证字段 UserName/Password/ApiKey 直接取配置 JSON（不再回退本地值）。
    /// </summary>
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
    /// 为共享 HttpClient 设置认证请求头：每次先清空旧 Authorization，避免动态切换配置后残留上一凭据；
    /// 优先使用配置的 ApiKey 生成 <c>ApiKey</c> 头，否则当 UserName 非空时以“用户名:密码”Base64 编码生成 Basic 头。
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
    /// 将业务文档尽力写入 Elasticsearch 指定索引：解析当前配置，未启用时静默跳过；
    /// 启用时应用认证并向 <c>{Url}/{Index}/_doc</c> POST 包含 type、document 与 timestamp 的 JSON。
    /// 该方法是辅助检索写入，非 2xx 响应仅记录状态码告警，网络或序列化异常同样只记告警并吞掉，不中断主业务。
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
                // 索引写入失败不影响业务主流程，仅记录状态码供运维排查。
                _logger.LogWarning("Elasticsearch 写入失败 Status={Status}", (int)response.StatusCode);
            }
        }
        catch (Exception ex)
        {
            // 网络超时、DNS 失败、配置 URL 非法等异常统一降级为告警日志，保证日志/事件落库等调用方不被检索故障拖垮。
            _logger.LogWarning(ex, "Elasticsearch 写入异常 Type={Type}", type);
        }
    }

    /// <summary>
    /// 在 Elasticsearch 当前索引中执行关键字搜索并返回原始响应 JSON：配置未启用时返回固定 JSON
    /// <c>{"enabled":false,"items":[]}</c> 作为降级占位；启用时将 size 限制在 1 到 100 之间，
    /// 非空查询词经 URL 转义后作为 q 查询参数拼接，发起 GET 请求。HTTP 非成功状态码时抛出业务异常，
    /// 成功则原样返回响应体供前端/控制器展示。
    /// </summary>
    public async Task<string> SearchAsync(string? query, int size = 20)
    {
        var (enabled, settings) = await ResolveAsync();
        if (!enabled)
        {
            return "{\"enabled\":false,\"items\":[]}";
        }

        ApplyAuth(settings);
        // 将返回条数限制在 1..100，防止调用方传入过大 size 压垮 Elasticsearch 或泄漏过量数据。
        var url = $"{settings.Url.TrimEnd('/')}/{settings.Index}/_search?size={Math.Clamp(size, 1, 100)}";
        if (!string.IsNullOrWhiteSpace(query))
        {
            url += $"&q={Uri.EscapeDataString(query)}";
        }

        using var response = await _httpClient.GetAsync(url);
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
        {
            // 搜索是显式用户操作，失败直接抛出业务异常让调用方感知，不返回误导性的空成功结果。
            throw new BusinessException($"Elasticsearch 查询失败：{(int)response.StatusCode}");
        }

        return body;
    }
}
