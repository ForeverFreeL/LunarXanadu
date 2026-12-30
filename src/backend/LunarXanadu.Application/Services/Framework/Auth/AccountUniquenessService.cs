// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/Auth/AccountUniquenessService.cs
// 主要职责：校验“同一账号 + 同一明文密码”的组合在所有租户（共享库租户与独立库租户）中全局唯一。
//           账号本身允许跨租户重复，但相同账号不能在多个租户使用相同密码，否则不选租户登录时无法区分目标租户。
// ------------------------------------------------------------
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Application.Services.Framework.Auth;

/// <summary>
/// 账号密码组合全局唯一性校验服务：通过租户目录读取主库与各独立库中同一账号的全部未删除用户，
/// 使用密码哈希器将待保存的明文密码与已有密码哈希逐一比对，只要其他租户存在相同账号且密码匹配即拒绝保存。
/// 密码使用随机盐哈希存储，无法通过数据库唯一索引约束组合唯一，因此必须在新增用户、重置密码、修改密码等写入前调用本服务。
/// </summary>
public class AccountUniquenessService
{
    /// <summary>租户目录：跨共享库与独立库按账号检索候选用户。</summary>
    private readonly ITenantDirectory _tenantDirectory;

    /// <summary>密码哈希器：校验明文密码是否与候选用户已保存的密码哈希匹配。</summary>
    private readonly IPasswordHasher _passwordHasher;

    /// <summary>
    /// 注入租户目录与密码哈希器；构造阶段不访问数据库，实际校验发生在每次保存密码前。
    /// </summary>
    public AccountUniquenessService(ITenantDirectory tenantDirectory, IPasswordHasher passwordHasher)
    {
        _tenantDirectory = tenantDirectory;
        _passwordHasher = passwordHasher;
    }

    /// <summary>
    /// 校验待保存的账号+密码组合在所有租户中唯一：先按账号跨租户检索全部未删除用户候选，
    /// 跳过调用方指定的自身记录（用于修改密码/重置密码时排除当前用户），再对剩余候选执行密码哈希校验；
    /// 任一候选的密码与待保存密码匹配时抛出业务异常阻止写入，保证“账号可重复、账号+密码组合全租户唯一”。
    /// </summary>
    /// <param name="account">待保存账号（内部会去除首尾空白）。</param>
    /// <param name="plainPassword">待保存的明文密码，仅用于与已有哈希比对，不会被记录到日志或异常信息。</param>
    /// <param name="excludeTenantId">需要跳过的账号所属租户主键（修改/重置自身密码时传入）。</param>
    /// <param name="excludeUserId">需要跳过的用户主键（修改/重置自身密码时传入）。</param>
    public async Task EnsureUniqueAsync(string account, string plainPassword, long? excludeTenantId = null, long? excludeUserId = null)
    {
        var normalizedAccount = account.Trim();
        if (string.IsNullOrEmpty(normalizedAccount) || string.IsNullOrEmpty(plainPassword))
        {
            return;
        }

        var candidates = await _tenantDirectory.FindAccountsAsync(normalizedAccount);
        foreach (var candidate in candidates)
        {
            // 修改密码或重置密码时排除当前用户自身，避免“新密码与旧密码相同”以外的自身比较误判重复。
            if (excludeTenantId.HasValue && excludeUserId.HasValue
                && candidate.Tenant.Id == excludeTenantId.Value
                && candidate.User.Id == excludeUserId.Value)
            {
                continue;
            }

            if (_passwordHasher.Verify(plainPassword, candidate.User.PasswordHash))
            {
                throw new BusinessException("该账号在当前密码下已存在，请更换密码", 409);
            }
        }
    }
}
