// ------------------------------------------------------------
// 文件说明：平台基础设施抽象接口（Core 抽象层）。
// 主要职责：定义缓存、受控远程 HTTP、雪花 ID、对象映射、实时通知、后台任务队列与处理器、
//           领域事件总线、文件存储提供方等平台能力契约，使业务层不依赖具体基础设施实现。
// ------------------------------------------------------------
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Core.Abstractions;

/// <summary>
/// 通用缓存抽象，提供字符串键值读写、TTL 过期、按前缀批量失效与存在性判断。
/// 实现通常为进程内内存缓存或 Redis 分布式缓存，并负责实例级键前缀隔离与序列化；
/// 读取未命中、已过期或反序列化失败时应降级返回默认值，避免缓存异常中断业务流程。
/// </summary>
public interface ICacheService
{
    /// <summary>
    /// 按键读取缓存值并反序列化为指定类型。
    /// 键不存在、条目过期或存储值类型不匹配时返回默认值；键为空白时由实现抛出参数异常。
    /// </summary>
    /// <typeparam name="T">期望的缓存值类型。</typeparam>
    /// <param name="key">业务缓存键，不含实例前缀（实现会自动拼接）。</param>
    /// <param name="cancellationToken">取消令牌，用于中止缓存读取。</param>
    /// <returns>缓存值；未命中或无效时返回 <c>default</c>。</returns>
    Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default);

    /// <summary>
    /// 将值写入或覆盖到指定缓存键。
    /// <paramref name="expiry"/> 为 null 时使用配置的默认过期秒数；
    /// 非正数 TTL 的具体处理由实现决定（Redis 视为永久键，内存实现视为立即删除）。
    /// </summary>
    /// <typeparam name="T">缓存值类型。</typeparam>
    /// <param name="key">业务缓存键，不含实例前缀。</param>
    /// <param name="value">要缓存的对象，写入时会按实现约定序列化。</param>
    /// <param name="expiry">显式过期时长；为 null 时采用默认过期时间。</param>
    /// <param name="cancellationToken">取消令牌，用于中止缓存写入。</param>
    Task SetAsync<T>(string key, T value, TimeSpan? expiry = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// 删除指定缓存键。
    /// 返回是否实际移除了条目；键不存在时返回 false，键为空白时由实现抛出参数异常。
    /// </summary>
    /// <param name="key">要删除的业务缓存键。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>成功删除至少一个条目返回 true，否则返回 false。</returns>
    Task<bool> RemoveAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>
    /// 批量删除所有以指定前缀开头的业务缓存键。
    /// 实现会自动拼接实例前缀后匹配并清理，常用于某个模块数据变更后的缓存整体失效。
    /// </summary>
    /// <param name="prefix">业务键前缀，不含实例前缀；为空时由实现抛出参数异常。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    Task RemoveByPrefixAsync(string prefix, CancellationToken cancellationToken = default);

    /// <summary>
    /// 判断指定缓存键是否存在且尚未过期，不反序列化缓存值。
    /// </summary>
    /// <param name="key">要检查的业务缓存键。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>键存在且有效返回 true，否则返回 false。</returns>
    Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default);
}

/// <summary>
/// 远程 HTTP 请求的统一结果包装。
/// 用成功标记、状态码、响应数据与错误信息表达调用结果，避免网络错误、超时或远端非 2xx 状态
/// 直接以异常形式打断业务；仅路径非法、主机不在白名单或基地址未配置等调用配置错误会另行抛出异常。
/// </summary>
/// <typeparam name="T">远端 JSON 响应反序列化后的数据类型。</typeparam>
public sealed class RemoteRequestResult<T>
{
    /// <summary>
    /// 本次远程调用是否成功：远端返回 2xx 且响应体成功解析时为 true；
    /// 远端非 2xx、客户端超时、网络异常或 JSON 解析失败时为 false。
    /// </summary>
    public bool Success { get; set; }

    /// <summary>
    /// 调用结果状态码：成功或远端错误时为实际 HTTP 状态码；
    /// 客户端超时转换为 504，连接/网络异常转换为 502，响应解析失败等也会给出对应错误码。
    /// </summary>
    public int StatusCode { get; set; }

    /// <summary>
    /// 远端响应反序列化后的数据；仅 <see cref="Success"/> 为 true 时有效，失败时通常为默认值。
    /// </summary>
    public T? Data { get; set; }

    /// <summary>
    /// 失败原因说明，通常为异常消息或截断后的远端错误响应正文；成功时为 null。
    /// </summary>
    public string? Error { get; set; }
}

/// <summary>
/// 受控远程 HTTP 调用抽象。
/// 实现负责以配置的 <c>BaseAddress</c> 为根只接受相对路径，执行目标主机白名单校验以降低 SSRF 风险，
/// 统一进行 JSON 序列化/反序列化，并把非成功响应、超时与网络异常转换为 <see cref="RemoteRequestResult{T}"/>。
/// </summary>
public interface IHttpClientService
{
    /// <summary>
    /// 向基地址下的相对路径发起 GET 请求，并将 JSON 响应反序列化为指定类型。
    /// 网络错误、超时与非 2xx 响应通过结果对象返回，路径或主机白名单非法时可能抛出业务异常。
    /// </summary>
    /// <typeparam name="T">期望的响应数据类型。</typeparam>
    /// <param name="relativePath">相对于配置基地址的请求路径，不能是绝对 URL。</param>
    /// <param name="cancellationToken">取消令牌，调用方主动取消时异常向上传播。</param>
    /// <returns>远程调用结果，包含成功标记、状态码、数据或错误信息。</returns>
    Task<RemoteRequestResult<T>> GetAsync<T>(string relativePath, CancellationToken cancellationToken = default);

    /// <summary>
    /// 向基地址下的相对路径发起 POST 请求，并在提供请求体时按 JSON 提交。
    /// 错误处理与主机校验语义同 GET 请求。
    /// </summary>
    /// <typeparam name="T">期望的响应数据类型。</typeparam>
    /// <param name="relativePath">相对于配置基地址的请求路径。</param>
    /// <param name="body">可选请求体对象，为 null 时不发送请求体，否则序列化为 JSON。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>远程调用结果。</returns>
    Task<RemoteRequestResult<T>> PostJsonAsync<T>(string relativePath, object? body = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// 向基地址下的相对路径发起 PUT 请求，并在提供请求体时按 JSON 提交。
    /// 错误处理与主机校验语义同 GET 请求。
    /// </summary>
    /// <typeparam name="T">期望的响应数据类型。</typeparam>
    /// <param name="relativePath">相对于配置基地址的请求路径。</param>
    /// <param name="body">可选请求体对象，为 null 时不发送请求体，否则序列化为 JSON。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>远程调用结果。</returns>
    Task<RemoteRequestResult<T>> PutJsonAsync<T>(string relativePath, object? body = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// 向基地址下的相对路径发起 DELETE 请求，不携带请求体，并将 JSON 响应反序列化为指定类型。
    /// 错误处理与主机校验语义同 GET 请求。
    /// </summary>
    /// <typeparam name="T">期望的响应数据类型。</typeparam>
    /// <param name="relativePath">相对于配置基地址的请求路径。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>远程调用结果。</returns>
    Task<RemoteRequestResult<T>> DeleteAsync<T>(string relativePath, CancellationToken cancellationToken = default);
}

/// <summary>
/// 全局唯一雪花 ID 生成抽象。
/// 实现需保证单实例线程安全、同一节点内按时间趋势递增、不同数据中心与工作节点组合之间不冲突；
/// 生成的 64 位 long 型编号可直接作为系统各业务表的主键。
/// </summary>
public interface ISnowflakeIdGenerator
{
    /// <summary>
    /// 生成下一个全局唯一的雪花 ID。
    /// 同一毫秒内通过递增序列区分请求，序列耗尽时等待下一毫秒；若检测到系统时钟回拨，
    /// 实现应拒绝生成并抛出异常，防止重复 ID 破坏主键唯一性。
    /// </summary>
    /// <returns>新生成的 64 位雪花 ID。</returns>
    long NextId();
}

/// <summary>
/// 对象映射抽象，用于在实体、DTO、请求/响应模型之间按属性复制数据。
/// 实现按同名属性（通常忽略大小写）映射，并可处理常见值类型转换；
/// 映射实现应线程安全，适合作为单例在业务服务中复用。
/// </summary>
public interface IObjectMapper
{
    /// <summary>
    /// 将源对象按运行时类型映射为目标类型实例。
    /// 适用于源对象以 object 或基类形式持有的场景；目标类型需为可实例化类型。
    /// </summary>
    /// <typeparam name="TDestination">目标类型。</typeparam>
    /// <param name="source">非空的源对象。</param>
    /// <returns>映射得到的目标类型实例。</returns>
    TDestination Map<TDestination>(object source);

    /// <summary>
    /// 将指定源类型的对象映射为目标类型实例。
    /// 使用编译期声明的源类型读取公共可读属性，适合强类型 DTO/实体转换。
    /// </summary>
    /// <typeparam name="TSource">源类型。</typeparam>
    /// <typeparam name="TDestination">目标类型。</typeparam>
    /// <param name="source">非空的源对象。</param>
    /// <returns>映射得到的目标类型实例。</returns>
    TDestination Map<TSource, TDestination>(TSource source);

    /// <summary>
    /// 将源集合逐项映射为目标类型列表。
    /// 跳过集合中的 null 元素，返回新的列表实例且不修改源序列。
    /// </summary>
    /// <typeparam name="TSource">源元素类型。</typeparam>
    /// <typeparam name="TDestination">目标元素类型。</typeparam>
    /// <param name="source">非空的源序列。</param>
    /// <returns>按源顺序生成的目标类型列表。</returns>
    List<TDestination> MapList<TSource, TDestination>(IEnumerable<TSource> source);
}

/// <summary>
/// 实时通知推送抽象：业务层只负责触发事件，具体传输由 API 层基于 SignalR 实现。
/// 实现负责把公告发布、站内消息创建与会话强制下线事件推送到对应在线客户端；
/// 推送失败一般不回滚已完成的业务数据，但应记录日志便于排查。
/// </summary>
public interface IRealtimeNotifier
{
    /// <summary>
    /// 广播公告发布事件，向所有在线客户端推送新公告载荷，用于公告列表与未读提示实时刷新。
    /// </summary>
    /// <param name="payload">已发布公告的事件数据，由 SignalR 实现推送给全部连接。</param>
    Task NotifyNoticePublishedAsync(NoticePublishedEvent payload);

    /// <summary>
    /// 向指定接收人推送站内消息创建事件，仅该用户对应的在线连接会收到通知。
    /// </summary>
    /// <param name="receiverId">接收消息的用户主键编号。</param>
    /// <param name="payload">新消息的事件数据，用于前端增量展示与未读计数更新。</param>
    Task NotifyMessageCreatedAsync(long receiverId, MessageCreatedEvent payload);

    /// <summary>
    /// 强制指定登录会话下线，向该会话对应的连接组推送退出事件，并要求客户端清理本地登录态。
    /// </summary>
    /// <param name="sessionId">要强制下线的登录会话标识。</param>
    /// <param name="reason">可选下线原因提示文案，为空时由实现使用默认提示。</param>
    Task ForceLogoutAsync(string sessionId, string? reason = null);
}

/// <summary>
/// 后台任务队列抽象，持久化状态由服务层维护。
/// 队列只传递已落库后台任务的主键 ID，生产者登记任务后入队，后台工作线程出队执行；
/// 进程重启后内存队列内容会丢失，因此需要由工作线程从数据库恢复未完成任务。
/// </summary>
public interface IBackgroundTaskQueue
{
    /// <summary>
    /// 将已持久化的后台任务主键写入待执行队列，供后台工作线程稍后消费。
    /// </summary>
    /// <param name="taskId">后台任务记录的主键 ID。</param>
    /// <param name="cancellationToken">取消令牌，用于中止入队等待。</param>
    ValueTask EnqueueAsync(long taskId, CancellationToken cancellationToken = default);

    /// <summary>
    /// 异步取出下一个待执行的后台任务主键；队列为空时挂起等待新任务或取消信号。
    /// 该方法由后台工作线程调用，取消时抛出取消异常。
    /// </summary>
    /// <param name="cancellationToken">宿主停止或工作线程退出时使用的取消令牌。</param>
    /// <returns>下一个后台任务的主键 ID。</returns>
    ValueTask<long> DequeueAsync(CancellationToken cancellationToken);
}

/// <summary>
/// 后台任务处理器抽象。
/// 具体实现按稳定的处理器名称注册，后台工作线程根据任务记录中的处理器名选择对应实例执行；
/// 实现负责解析任务负载、执行实际业务并返回执行摘要，失败时抛出异常由工作线程标记任务失败。
/// </summary>
public interface ITaskHandler
{
    /// <summary>
    /// 处理器唯一名称，与后台任务记录中的处理器标识匹配以完成路由；同一应用内应唯一且保持稳定，避免历史任务无法找回处理器。
    /// </summary>
    string Name { get; }

    /// <summary>
    /// 处理器的人类可读说明，用于后台任务类型列表或管理界面展示，帮助管理员选择任务类型。
    /// </summary>
    string Description { get; }

    /// <summary>
    /// 执行一次后台任务。
    /// 负责解析持久化的任务参数并完成实际业务操作，返回的结果摘要会写回任务记录用于展示；
    /// 宿主停止时通过取消令牌通知协作式取消，业务失败应抛出异常而非静默吞掉。
    /// </summary>
    /// <param name="payload">任务创建时保存的可选参数文本，通常为 JSON 字符串，也可能为 null。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>任务执行结果摘要文本；无额外结果时可为 null。</returns>
    Task<string?> ExecuteAsync(string? payload, CancellationToken cancellationToken = default);
}

/// <summary>
/// 任务处理器参数元数据扩展接口（可选实现）：配置化处理器通过该接口声明分类、风险等级、参数示例与字段结构，
/// 管理端据此动态渲染任务参数表单，替代手写原始 JSON 文本，同时为风险分级权限校验提供依据。
/// </summary>
public interface ITaskHandlerSchemaProvider
{
    /// <summary>
    /// 处理器分类标签（如“网络”“数据库”“编排”“扩展”），用于管理端展示与分组。
    /// </summary>
    string Category { get; }

    /// <summary>
    /// 风险等级：low 表示安全只读或空操作，medium 表示可控扩展，high 表示可执行 HTTP/SQL/多步骤编排等高风险动作；
    /// 标记为 high 的处理器用于定时任务或后台任务时需要 system:job:advanced 权限。
    /// </summary>
    string RiskLevel { get; }

    /// <summary>
    /// 可直接填入表单的 JSON 参数示例，必须是合法 JSON 对象；新建任务选择该处理器时用于预填字段值。
    /// </summary>
    string PayloadExample { get; }

    /// <summary>
    /// 参数字段定义列表，管理端按字段类型（string、textarea、number、boolean、select、json）动态渲染输入控件。
    /// </summary>
    IReadOnlyList<TaskHandlerFieldDto> Fields { get; }
}

/// <summary>
/// 进程内领域事件总线。
/// 发布时负责持久化事件记录、把事件同步分发给当前作用域内所有匹配的 <see cref="IEventHandler{TEvent}"/> 实现，
/// 并可转发到外部消息队列；单个处理器失败不应中断其他处理器，事件状态与错误信息应可追踪。
/// </summary>
public interface IEventBus
{
    /// <summary>
    /// 发布一个领域事件。
    /// 实现按事件类型解析所有订阅处理器并依次调用，同时记录事件审计信息；
    /// 取消令牌会传递给处理器，用于在宿主停止或请求取消时中止处理。
    /// </summary>
    /// <typeparam name="TEvent">领域事件类型，其类型名通常作为事件名称落库。</typeparam>
    /// <param name="event">待发布的事件实例。</param>
    /// <param name="cancellationToken">传递给事件处理器的取消令牌。</param>
    Task PublishAsync<TEvent>(TEvent @event, CancellationToken cancellationToken = default);
}

/// <summary>
/// 领域事件处理器抽象，针对指定事件类型执行日志记录、通知发送、缓存失效等副作用。
/// 由事件总线在发布事件时调用，同一事件可有多个处理器；实现应保持幂等并尊重取消令牌。
/// </summary>
/// <typeparam name="TEvent">本处理器订阅的事件类型。</typeparam>
public interface IEventHandler<in TEvent>
{
    /// <summary>
    /// 处理一个已发布的领域事件。
    /// 处理器抛出异常时事件总线会记录失败信息并继续分发其余处理器，但实现仍应尽量保证自身幂等与可重试。
    /// </summary>
    /// <param name="event">事件载荷实例。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    Task HandleAsync(TEvent @event, CancellationToken cancellationToken = default);
}

/// <summary>
/// 文件存储提供方抽象，由本地磁盘或 MinIO 等实现落地。
/// 对上为文件服务提供按相对存储路径保存、读取、删除文件的能力；实现负责根目录/对象键边界校验，
/// 防止路径穿越，并在文件不存在时按业务约定返回 404 错误或幂等处理。
/// </summary>
public interface IFileStorageProvider
{
    /// <summary>
    /// 存储提供方标识（如 local、minio），会写入文件元数据用于区分文件实际存放位置。
    /// </summary>
    string Name { get; }

    /// <summary>
    /// 将文件内容流保存到指定的相对存储路径。
    /// <paramref name="contentType"/> 与 <paramref name="length"/> 用于对象存储记录 MIME 类型与对象长度，
    /// 本地磁盘实现可忽略两者；写入失败时应抛出异常，避免调用方误以为文件已可用。
    /// </summary>
    /// <param name="storagePath">由业务生成的相对存储路径，例如 yyyyMM/GUID.ext。</param>
    /// <param name="stream">待写入的文件内容流。</param>
    /// <param name="contentType">文件 MIME 类型；缺省时可回退为 application/octet-stream。</param>
    /// <param name="length">文件字节长度。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    Task SaveAsync(string storagePath, Stream stream, string contentType, long length, CancellationToken cancellationToken = default);

    /// <summary>
    /// 打开指定相对存储路径的只读内容流，供下载或后续处理读取。
    /// 文件不存在时通常抛出 404 业务异常；返回的流由调用方负责释放。
    /// </summary>
    /// <param name="storagePath">文件相对存储路径。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>可读取文件内容的流。</returns>
    Task<Stream> OpenReadAsync(string storagePath, CancellationToken cancellationToken = default);

    /// <summary>
    /// 删除指定相对存储路径对应的文件或对象。
    /// 目标不存在时应按幂等成功处理，其他存储访问错误向上抛出。
    /// </summary>
    /// <param name="storagePath">文件相对存储路径。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    Task DeleteAsync(string storagePath, CancellationToken cancellationToken = default);
}
