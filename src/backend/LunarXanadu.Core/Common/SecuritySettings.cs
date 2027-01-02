// ------------------------------------------------------------
// 文件说明：安全策略配置模型（Core 通用层）。
// 主要职责：绑定 Security 配置节，集中定义密码有效期、登录失败锁定、登录限流与敏感数据脱敏开关；
//           由认证流程、限流组件与脱敏输出共同读取，变更会影响全局认证与安全行为。
// ------------------------------------------------------------
namespace LunarXanadu.Core.Common;

/// <summary>
/// 全局安全策略配置聚合根。
/// 包含密码有效期、登录防暴力破解、登录接口限流与敏感数据脱敏四组子配置，
/// 应用启动时从 Security 配置节绑定为单例，供认证服务、限流器与脱敏逻辑共享使用。
/// </summary>
public class SecuritySettings
{
    /// <summary>
    /// 密码策略配置（Password 子节），控制密码过期、复杂度、历史防复用与首次登录强制改密。
    /// </summary>
    public PasswordSecurityOptions Password { get; set; } = new();

    /// <summary>
    /// 登录防暴力破解配置（Login 子节），控制连续失败锁定阈值、锁定时长与图形验证码有效期。
    /// </summary>
    public LoginSecurityOptions Login { get; set; } = new();

    /// <summary>
    /// 登录接口限流配置（RateLimit 子节），由限流中间件按远程 IP 分区限制固定时间窗口内的登录请求次数，降低撞库与暴力尝试风险。
    /// </summary>
    public RateLimitSecurityOptions RateLimit { get; set; } = new();

    /// <summary>
    /// 敏感数据脱敏配置（Masking 子节），决定响应或日志中的手机号、邮箱、证件号等敏感字段是否掩码输出。
    /// </summary>
    public MaskingSecurityOptions Masking { get; set; } = new();

    /// <summary>
    /// 在线用户活跃判定配置（Online 子节），用于根据最近活跃时间区分当前在线与离线会话。
    /// </summary>
    public OnlineSecurityOptions Online { get; set; } = new();
}

/// <summary>
/// 在线用户活跃判定配置：会话在最近 IdleMinutes 分钟内仍有心跳/接口访问且未过期时视为当前在线，
/// 超过该时间未活跃或会话已过期则视为离线，用于在线用户列表的当前在线/离线/全部筛选。
/// </summary>
public class OnlineSecurityOptions
{
    /// <summary>
    /// 判定当前在线的最近活跃时间窗口，单位分钟，默认 30；有效值下限按 1 分钟处理。
    /// 前端布局定时发送心跳刷新会话 LastActiveTime，关闭页面后超过该窗口即判定为离线。
    /// </summary>
    public int IdleMinutes { get; set; } = 30;
}

/// <summary>
/// 敏感数据脱敏开关配置。
/// 启用时对手机号、邮箱、身份证号等敏感字段做掩码展示，关闭时原样输出；生产环境应保持启用。
/// </summary>
public class MaskingSecurityOptions
{
    /// <summary>
    /// 是否启用敏感数据脱敏，默认 true；设为 false 时敏感字段不做掩码，仅应在受控排障场景临时关闭。
    /// </summary>
    public bool Enabled { get; set; } = true;
}

/// <summary>
/// 密码策略配置（Security:Password 子节）：统一控制密码有效期、密码复杂度、密码历史防复用与首次登录强制改密。
/// 默认值采用常见企业安全基线（至少 8 位且包含大小写字母、数字、特殊字符，保留最近 5 次密码，首次登录/重置后强制改密），
/// 可在运行配置中心安全策略节中动态调整并立即生效。
/// </summary>
public class PasswordSecurityOptions
{
    /// <summary>
    /// 密码过期天数，0 表示永不过期（默认值）；大于 0 时超过该天数的密码需要在登录或后续操作中强制修改。
    /// </summary>
    public int ExpireDays { get; set; }

    /// <summary>
    /// 密码最小长度，默认 8；小于等于 0 时不限制最小长度。超出上限的配置按至少 1 位处理，避免关闭全部长度校验后允许空密码。
    /// </summary>
    public int MinLength { get; set; } = 8;

    /// <summary>
    /// 是否要求密码包含至少一个大写字母，默认 true。
    /// </summary>
    public bool RequireUppercase { get; set; } = true;

    /// <summary>
    /// 是否要求密码包含至少一个小写字母，默认 true。
    /// </summary>
    public bool RequireLowercase { get; set; } = true;

    /// <summary>
    /// 是否要求密码包含至少一个数字，默认 true。
    /// </summary>
    public bool RequireDigit { get; set; } = true;

    /// <summary>
    /// 是否要求密码包含至少一个特殊字符（非字母且非数字），默认 true。
    /// </summary>
    public bool RequireSpecialChar { get; set; } = true;

    /// <summary>
    /// 密码历史防重复次数，默认 5：新密码不能与当前密码及最近 HistoryCount-1 次历史密码相同；0 表示关闭历史校验与记录。
    /// </summary>
    public int HistoryCount { get; set; } = 5;

    /// <summary>
    /// 管理员创建用户或重置密码后，是否要求用户首次登录必须修改密码，默认 true；
    /// 开启时登录响应 PasswordExpired=true，前端自动弹出修改密码窗口，用户修改成功后该标记清除。
    /// </summary>
    public bool ForceChangeOnFirstLogin { get; set; } = true;
}

/// <summary>
/// 登录安全防护策略。
/// 连续登录失败达到上限后临时锁定账号，同时控制图形验证码的有效期，用于降低暴力破解风险。
/// </summary>
public class LoginSecurityOptions
{
    /// <summary>
    /// 连续登录失败允许的最大次数，默认 5；达到该次数后账号进入临时锁定状态。
    /// </summary>
    public int MaxFailedAttempts { get; set; } = 5;

    /// <summary>
    /// 账号登录失败后的锁定持续时间，单位分钟，默认 15；锁定期内即使密码正确也拒绝登录。
    /// </summary>
    public int LockoutMinutes { get; set; } = 15;

    /// <summary>
    /// 登录图形验证码有效期，单位秒，默认 300（5 分钟）；过期后验证码失效需刷新。
    /// </summary>
    public int CaptchaExpireSeconds { get; set; } = 300;
}

/// <summary>
/// 登录接口限流策略配置。
/// 限流中间件以远程 IP 为分区键创建固定窗口限流器，按本配置统计登录请求次数，超限时直接返回 429 提示。
/// </summary>
public class RateLimitSecurityOptions
{
    /// <summary>
    /// 单个远程 IP 在限流窗口内允许的登录请求次数上限，默认 20；实现会按至少 1 处理，超出后立即拒绝并返回 429。
    /// </summary>
    public int LoginPermitLimit { get; set; } = 20;

    /// <summary>
    /// 登录限流固定窗口长度，单位秒，默认 60（即默认每分钟最多 20 次登录请求）；实现会按至少 1 秒处理。
    /// </summary>
    public int WindowSeconds { get; set; } = 60;
}
