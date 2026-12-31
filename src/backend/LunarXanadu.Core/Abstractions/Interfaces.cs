// ------------------------------------------------------------
// 文件说明：认证与用户身份核心抽象接口（Core 抽象层）。
// 主要职责：定义当前登录用户信息、密码哈希校验与访问/刷新令牌服务契约；
//           业务层通过接口读取登录态并完成认证流程，具体实现位于基础设施安全层。
// ------------------------------------------------------------
using LunarXanadu.Core.Entities;
using SqlSugar;

namespace LunarXanadu.Core.Abstractions;

/// <summary>
/// 租户基础信息快照：用于账号登录时跨租户解析、用户创建时选择目标租户及超级管理员租户切换等场景。
/// 包含租户主键、名称、编码、是否独立库、启停状态与到期时间。
/// </summary>
/// <param name="Id">租户主键编号（平台默认租户固定为 1）。</param>
/// <param name="Name">租户显示名称。</param>
/// <param name="Code">租户业务编码。</param>
/// <param name="IndependentDatabase">是否启用独立数据库文件。</param>
/// <param name="Status">租户启用状态：1 启用，其他值停用。</param>
/// <param name="ExpireTime">租户到期时间，为空表示长期有效。</param>
public sealed record TenantDescriptor(
    long Id,
    string Name,
    string Code,
    bool IndependentDatabase,
    int Status,
    DateTime? ExpireTime);

/// <summary>
/// 跨租户按账号检索命中的用户候选：记录候选账号所属租户以及带密码哈希的用户实体，
/// 供登录时按密码唯一匹配租户与创建/改密时校验账号+密码组合全局唯一使用。
/// </summary>
/// <param name="Tenant">候选账号所属租户信息。</param>
/// <param name="User">候选账号实体，包含账号、密码哈希与用户主键。</param>
public sealed record TenantAccountCandidate(
    TenantDescriptor Tenant,
    SysUser User);

/// <summary>
/// 租户目录与跨库访问抽象：负责读取主库中的租户清单、跨共享库与独立库按账号检索用户，
/// 以及为指定租户创建对应的 SqlSugar 客户端，屏蔽独立库连接串解析细节。
/// </summary>
public interface ITenantDirectory
{
    /// <summary>
    /// 读取平台默认租户与主库 sys_tenant 中全部未删除租户（包含停用与已过期租户），按编号升序返回。
    /// 默认租户固定为 1，始终包含在结果中。
    /// </summary>
    Task<List<TenantDescriptor>> GetAllTenantsAsync();

    /// <summary>
    /// 按租户主键查询单个未删除租户信息，不存在时返回 null；平台默认租户 1 返回内置默认描述。
    /// </summary>
    /// <param name="tenantId">租户主键编号。</param>
    Task<TenantDescriptor?> GetTenantAsync(long tenantId);

    /// <summary>
    /// 跨平台默认租户、共享库租户与各独立库租户按登录账号检索未删除用户，返回候选列表；
    /// 独立库文件缺失或无法打开时记录日志并跳过该租户，不中断其他租户检索。
    /// </summary>
    /// <param name="account">登录账号（调用方已去除首尾空白）。</param>
    Task<List<TenantAccountCandidate>> FindAccountsAsync(string account);

    /// <summary>
    /// 为指定租户创建对应数据库连接的 SqlSugar 客户端（共享库或独立库），调用方负责释放，
    /// 并在需要时通过 TenantContext.BeginScope 切换到目标租户后使用。
    /// </summary>
    /// <param name="tenantId">目标租户主键编号。</param>
    Task<ISqlSugarClient> CreateClientAsync(long tenantId);
}

/// <summary>
/// 当前请求的登录用户信息抽象。
/// 默认实现从 HTTP 请求的 JWT Claims 中解析用户编号、账号、姓名、超级管理员标记与会话标识；
/// 未认证请求下 <see cref="UserId"/> 与 <see cref="SessionId"/> 为 null，<see cref="Account"/> 与 <see cref="Name"/> 为空字符串。
/// 业务层可用它记录操作人、做数据权限判断；需要强制登录时配合 <c>RequireUserId</c> 扩展方法使用。
/// </summary>
public interface ICurrentUser
{
    /// <summary>
    /// 当前登录用户的主键编号，来源于 JWT 的 sub 声明；未登录或声明无法解析为 long 时为 null。
    /// </summary>
    long? UserId { get; }

    /// <summary>
    /// 当前登录用户的登录账号，用于审计日志、操作人记录与业务展示；未登录时返回空字符串。
    /// </summary>
    string Account { get; }

    /// <summary>
    /// 当前登录用户的显示姓名，用于审批、消息、操作日志等界面展示；未登录时返回空字符串。
    /// </summary>
    string Name { get; }

    /// <summary>
    /// 当前用户是否为超级管理员，来源于 JWT 的 super 声明；用于跨租户访问、跳过部分数据权限等判断，未登录时为 false。
    /// </summary>
    bool IsSuperAdmin { get; }

    /// <summary>
    /// 当前登录会话标识，来源于 JWT 的 sid 声明；用于在线会话列表、注销与强制下线定位，未登录时为 null。
    /// </summary>
    string? SessionId { get; }

    /// <summary>
    /// 当前登录用户所属机构主键（来源 JWT 的 org 声明），用于业务单据创建人机构快照自动填充与数据权限判断，未登录或未分配机构时为 null。
    /// </summary>
    long? OrgId { get; }
}

/// <summary>
/// 密码哈希与校验抽象。
/// 实现必须使用带随机盐的慢哈希算法保存密码（当前基础设施层使用 PBKDF2），
/// 禁止明文存储或可逆加密；哈希结果需包含算法参数与盐信息，便于后续升级校验策略。
/// </summary>
public interface IPasswordHasher
{
    /// <summary>
    /// 对明文密码生成可持久化保存的哈希字符串。
    /// 每次调用应使用新的随机盐，因此相同明文重复哈希会得到不同结果。
    /// </summary>
    /// <param name="password">用户提交的明文密码。</param>
    /// <returns>包含盐与派生结果的哈希字符串，用于写入用户表密码字段。</returns>
    string Hash(string password);

    /// <summary>
    /// 校验明文密码是否与已保存的哈希匹配。
    /// 实现应使用恒定时间比较降低时序攻击风险，校验失败返回 false 而不是抛出异常。
    /// </summary>
    /// <param name="password">待校验的明文密码。</param>
    /// <param name="hashedPassword">数据库中保存的密码哈希字符串。</param>
    /// <returns>密码匹配返回 true，否则返回 false。</returns>
    bool Verify(string password, string hashedPassword);
}

/// <summary>
/// 访问令牌与刷新令牌服务抽象。
/// 实现负责按 JWT 配置签发带用户、租户与会话声明的访问令牌；
/// 同时生成高熵随机刷新令牌原文，并计算其摘要供数据库持久化与比对。
/// 刷新令牌原文只返回给客户端，服务端只保存摘要，降低数据库泄露后的会话被冒用风险。
/// </summary>
public interface ITokenService
{
    /// <summary>
    /// 为已认证用户签发访问令牌并绑定到指定登录会话。
    /// 令牌声明包含用户 ID、账号、姓名、超级管理员标记、租户 ID、唯一 jti 与会话 ID，
    /// 有效期与返回的有效秒数均由配置中的访问令牌分钟数决定。
    /// </summary>
    /// <param name="user">已通过认证的用户实体，提供写入令牌的用户与租户信息。</param>
    /// <param name="sessionId">本次登录创建的会话标识，用于注销与强制下线关联。</param>
    /// <returns>访问令牌 JWT 字符串以及从当前时刻起的有效秒数。</returns>
    (string AccessToken, int ExpiresInSeconds) CreateAccessToken(SysUser user, string sessionId);

    /// <summary>
    /// 生成新的刷新令牌原文字符串。
    /// 使用密码学安全随机数生成并编码为可安全放入 JSON/请求头的文本，每次调用结果均不同。
    /// </summary>
    /// <returns>仅下发给客户端的刷新令牌原文，不直接作为数据库存储值。</returns>
    string CreateRefreshToken();

    /// <summary>
    /// 对刷新令牌原文计算不可逆摘要。
    /// 用于数据库保存与刷新请求时的查询比对；相同原文始终得到相同摘要，且无法从摘要还原原文。
    /// </summary>
    /// <param name="refreshToken">客户端提交或刚生成的刷新令牌原文。</param>
    /// <returns>刷新令牌的十六进制摘要字符串。</returns>
    string HashRefreshToken(string refreshToken);
}
