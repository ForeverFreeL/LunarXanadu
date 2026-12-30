// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/Auth/LoginTenantResolver.cs
// 主要职责：在不要求用户选择租户的前提下，根据登录账号与密码在全部租户中解析出本次登录所属租户，
//           供 TenantContextMiddleware 在构造请求级服务与数据库连接前设置正确的 TenantContext。
// ------------------------------------------------------------
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Application.Services.Framework.Auth;

/// <summary>
/// 登录租户解析器：按账号跨共享库与独立库检索未删除用户候选，过滤出租户启用且未过期的候选，
/// 再用明文密码逐一校验密码哈希，唯一匹配的候选租户即本次登录租户。
/// 匹配规则：恰好一个候选密码匹配时返回该租户；多个候选同时匹配相同密码时抛出业务异常（要求账号+密码组合全租户唯一）；
/// 若只有一个可用候选但密码未匹配，也返回该租户，交给 AuthService 按原流程累计登录失败次数与锁定状态。
/// </summary>
public class LoginTenantResolver
{
    /// <summary>租户目录：读取租户清单并跨主库/独立库检索同名账号候选。</summary>
    private readonly ITenantDirectory _tenantDirectory;

    /// <summary>密码哈希器：用于对候选用户记录的密码哈希执行恒定时间校验。</summary>
    private readonly IPasswordHasher _passwordHasher;

    /// <summary>
    /// 注入租户目录与密码哈希器；构造阶段不访问数据库，解析时按需检索候选账号。
    /// </summary>
    public LoginTenantResolver(ITenantDirectory tenantDirectory, IPasswordHasher passwordHasher)
    {
        _tenantDirectory = tenantDirectory;
        _passwordHasher = passwordHasher;
    }

    /// <summary>
    /// 根据账号与密码解析登录租户主键：账号为空时直接返回 null；检索全部未删除租户中的同名未删除用户，
    /// 仅保留租户状态为启用（Status=1）且未超过 ExpireTime 的候选；随后逐个校验密码哈希：
    /// 唯一匹配返回匹配租户编号，多个匹配抛 409 业务异常，无密码匹配且唯一候选时返回该候选租户以保留失败计数与锁定逻辑，
    /// 其余情况返回 null 由 AuthService 走默认租户的通用失败流程。
    /// </summary>
    /// <param name="account">用户输入的登录账号（内部会去除首尾空白）。</param>
    /// <param name="password">用户输入的明文密码。</param>
    /// <returns>解析出的租户主键；无法唯一确定时返回 null。</returns>
    public async Task<long?> ResolveTenantIdAsync(string? account, string? password)
    {
        var normalizedAccount = account?.Trim();
        if (string.IsNullOrWhiteSpace(normalizedAccount) || string.IsNullOrEmpty(password))
        {
            return null;
        }

        var now = DateTime.Now;
        var candidates = await _tenantDirectory.FindAccountsAsync(normalizedAccount);
        // 停用或已过期的租户不能登录，也不参与密码匹配，避免把请求路由到不可用租户数据库。
        var available = candidates
            .Where(x => x.Tenant.Status == 1 && (!x.Tenant.ExpireTime.HasValue || x.Tenant.ExpireTime.Value > now))
            .ToList();
        if (available.Count == 0)
        {
            return null;
        }

        var matched = available
            .Where(x => _passwordHasher.Verify(password, x.User.PasswordHash))
            .Select(x => x.Tenant.Id)
            .Distinct()
            .ToList();
        if (matched.Count == 1)
        {
            return matched[0];
        }
        if (matched.Count > 1)
        {
            // 账号+密码组合按规则在全租户范围内必须唯一；命中多个租户说明存在历史重复数据，拒绝登录避免登入错误租户。
            throw new BusinessException("该账号密码在多个租户下同时存在，请联系管理员处理", 409);
        }

        // 密码未命中时，如果同名账号在可用租户中只有一个，就路由到该租户让 AuthService 正常累计失败次数/锁定并返回统一错误提示。
        return available.Count == 1 ? available[0].Tenant.Id : null;
    }
}
