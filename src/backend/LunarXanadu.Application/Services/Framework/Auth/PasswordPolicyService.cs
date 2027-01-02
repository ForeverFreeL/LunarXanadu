// ------------------------------------------------------------
// 文件说明：密码策略服务（Application 应用服务层）。
// 主要职责：根据 Security:Password 安全配置统一校验密码复杂度、校验密码历史防复用并维护密码历史记录；
//           供用户创建、管理员重置密码、用户自行修改密码三条链路共用，保证策略口径一致。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Framework.Auth;

/// <summary>
/// 密码策略统一服务：集中实现密码复杂度校验、最近密码复用限制与密码历史维护。
/// 配置来源为运行时安全策略单例 SecuritySettings，运行配置中心修改 Security 配置后即时生效。
/// </summary>
public class PasswordPolicyService
{
    /// <summary>SqlSugar 数据库上下文，用于查询当前密码哈希与维护密码历史表。</summary>
    private readonly ISqlSugarClient _db;
    /// <summary>密码哈希器，用于将明文新密码与当前/历史哈希做不可逆比对。</summary>
    private readonly IPasswordHasher _passwordHasher;
    /// <summary>全局安全策略配置，密码规则读取 Password 子节。</summary>
    private readonly SecuritySettings _securitySettings;

    /// <summary>
    /// 构造函数：注入数据库上下文、密码哈希器与安全策略配置。
    /// </summary>
    /// <param name="db">数据库上下文</param>
    /// <param name="passwordHasher">密码哈希器</param>
    /// <param name="securitySettings">安全策略配置</param>
    public PasswordPolicyService(ISqlSugarClient db, IPasswordHasher passwordHasher, SecuritySettings securitySettings)
    {
        _db = db;
        _passwordHasher = passwordHasher;
        _securitySettings = securitySettings;
    }

    /// <summary>
    /// 当前生效的最小密码长度：配置小于 1 时按 1 处理，防止关闭长度限制后出现空密码。
    /// </summary>
    private int EffectiveMinLength => Math.Max(1, _securitySettings.Password.MinLength);

    /// <summary>
    /// 当前生效的密码历史保留条数：配置小于 0 时按 0 处理，0 表示关闭历史防复用与历史记录。
    /// </summary>
    private int EffectiveHistoryCount => Math.Max(0, _securitySettings.Password.HistoryCount);

    /// <summary>
    /// 按当前安全策略校验密码复杂度，不满足时抛出包含具体缺失规则的业务异常。
    /// 校验项：非空、最小长度、可选的大写字母/小写字母/数字/特殊字符要求。
    /// </summary>
    /// <param name="password">待校验的明文密码</param>
    public void ValidatePassword(string? password)
    {
        if (string.IsNullOrWhiteSpace(password))
        {
            throw new BusinessException("密码不能为空");
        }

        var errors = new List<string>();
        if (password.Length < EffectiveMinLength)
        {
            errors.Add($"长度不能少于 {EffectiveMinLength} 位");
        }
        if (_securitySettings.Password.RequireUppercase && !password.Any(char.IsUpper))
        {
            errors.Add("必须包含大写字母");
        }
        if (_securitySettings.Password.RequireLowercase && !password.Any(char.IsLower))
        {
            errors.Add("必须包含小写字母");
        }
        if (_securitySettings.Password.RequireDigit && !password.Any(char.IsDigit))
        {
            errors.Add("必须包含数字");
        }
        if (_securitySettings.Password.RequireSpecialChar && !password.Any(ch => !char.IsLetterOrDigit(ch)))
        {
            errors.Add("必须包含特殊字符");
        }
        if (errors.Count > 0)
        {
            throw new BusinessException($"密码不符合安全策略：{string.Join("、", errors)}");
        }
    }

    /// <summary>
    /// 校验新密码是否与当前密码或最近历史密码重复。
    /// 历史表按写入主键倒序取最近 HistoryCount 条（包含当前密码记录，若存在），并额外比对当前用户实体中的 PasswordHash，
    /// 以兼容升级前未写入历史表的存量用户；HistoryCount 为 0 时跳过校验。
    /// </summary>
    /// <param name="userId">目标用户主键</param>
    /// <param name="currentPasswordHash">目标用户当前密码哈希（可为空，空时仅比对历史表）</param>
    /// <param name="newPassword">待设置的新明文密码</param>
    public async Task EnsureNotReusedAsync(long userId, string? currentPasswordHash, string newPassword)
    {
        var historyCount = EffectiveHistoryCount;
        if (historyCount <= 0)
        {
            return;
        }
        if (!string.IsNullOrWhiteSpace(currentPasswordHash) && _passwordHasher.Verify(newPassword, currentPasswordHash))
        {
            throw new BusinessException($"新密码不能与最近 {historyCount} 次使用过的密码相同");
        }

        var recentHashes = await _db.Queryable<SysUserPasswordHistory>()
            .Where(x => x.UserId == userId && !x.IsDeleted)
            .OrderByDescending(x => x.Id)
            .Take(historyCount)
            .Select(x => x.PasswordHash)
            .ToListAsync();
        foreach (var historyHash in recentHashes)
        {
            if (!string.IsNullOrWhiteSpace(historyHash) && _passwordHasher.Verify(newPassword, historyHash))
            {
                throw new BusinessException($"新密码不能与最近 {historyCount} 次使用过的密码相同");
            }
        }
    }

    /// <summary>
    /// 记录一次新密码哈希并清理超出保留次数的历史记录。
    /// 在用户创建、重置密码、用户自行修改密码成功写入用户表后调用；HistoryCount 为 0 时记录与清理均跳过。
    /// </summary>
    /// <param name="userId">目标用户主键</param>
    /// <param name="passwordHash">新密码的 PBKDF2 哈希值</param>
    /// <param name="operatorAccount">本次操作人账号，写入历史记录审计字段</param>
    public async Task RecordHistoryAsync(long userId, string passwordHash, string operatorAccount)
    {
        var historyCount = EffectiveHistoryCount;
        if (historyCount <= 0 || string.IsNullOrWhiteSpace(passwordHash))
        {
            return;
        }

        await _db.Insertable(new SysUserPasswordHistory
        {
            UserId = userId,
            PasswordHash = passwordHash,
            CreateBy = string.IsNullOrWhiteSpace(operatorAccount) ? "system" : operatorAccount,
            CreateTime = DateTime.Now
        }).ExecuteCommandAsync();

        // 查询当前用户全部历史记录主键并删除超出保留数量的最旧记录，保持表体积与策略配置一致
        var ids = await _db.Queryable<SysUserPasswordHistory>()
            .Where(x => x.UserId == userId && !x.IsDeleted)
            .OrderByDescending(x => x.Id)
            .Select(x => x.Id)
            .ToListAsync();
        if (ids.Count > historyCount)
        {
            var expiredIds = ids.Skip(historyCount).ToList();
            await _db.Deleteable<SysUserPasswordHistory>()
                .In(expiredIds)
                .ExecuteCommandAsync();
        }
    }
}
