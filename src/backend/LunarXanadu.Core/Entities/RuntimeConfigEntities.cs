// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Entities/RuntimeConfigEntities.cs
// 主要职责：定义运行配置中心持久化表 sys_runtime_config，按配置节保存覆盖 appsettings 的运行时配置 JSON（密文）。
// ------------------------------------------------------------
using SqlSugar;

namespace LunarXanadu.Core.Entities;

/// <summary>
/// 运行配置覆盖记录（sys_runtime_config）：每个配置节一条记录，config_json 保存加密后的完整配置 JSON。
/// </summary>
[SugarTable("sys_runtime_config")]
public class SysRuntimeConfig : GlobalEntityBase
{
    /// <summary>配置节唯一标识，如 Email、Sms、Payment、OAuth、Mqtt、Ldap、Security 等。</summary>
    [SugarColumn(ColumnName = "section_key", Length = 64, IsNullable = false)]
    public string SectionKey { get; set; } = string.Empty;

    /// <summary>加密后的该配置节完整 JSON 文本（包含敏感凭据，禁止明文落库）。</summary>
    [SugarColumn(ColumnName = "config_json", IsNullable = false)]
    public string ConfigJson { get; set; } = string.Empty;
}
