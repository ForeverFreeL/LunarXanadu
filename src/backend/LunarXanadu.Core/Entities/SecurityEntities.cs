// ------------------------------------------------------------
// 文件说明：安全策略实体（Core 通用层）。
// 主要职责：映射 sys_user_password_history 表，记录用户最近使用的密码哈希，用于安全策略中心的密码历史防复用校验；
//           实体继承 EntityBase，自动参与租户隔离、逻辑删除与审计字段维护。
// ------------------------------------------------------------
using SqlSugar;

namespace LunarXanadu.Core.Entities;

/// <summary>
/// 用户密码历史记录（sys_user_password_history）。
/// 每次成功设置新密码（创建用户、重置密码、用户自行修改密码）时写入一条哈希记录，
/// 并按安全策略配置保留最近若干条；修改密码时逐条哈希比对，阻止复用最近使用过的密码。
/// </summary>
[SugarTable("sys_user_password_history")]
[SugarIndex("ix_sys_user_password_history_user", nameof(UserId), OrderByType.Asc, nameof(CreateTime), OrderByType.Asc)]
public class SysUserPasswordHistory : EntityBase
{
    /// <summary>
    /// 所属用户主键（sys_user.id），用于查询某个用户的最近密码历史集合。
    /// </summary>
    [SugarColumn(ColumnName = "user_id", IsNullable = false)]
    public long UserId { get; set; }

    /// <summary>
    /// 使用 PBKDF2 算法生成的历史密码哈希；只保存不可逆哈希，不保存任何明文密码。
    /// </summary>
    [SugarColumn(ColumnName = "password_hash", Length = 256, IsNullable = false)]
    public string PasswordHash { get; set; } = string.Empty;
}
