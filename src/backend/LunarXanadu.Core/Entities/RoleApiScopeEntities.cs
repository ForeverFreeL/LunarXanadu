// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Entities/RoleApiScopeEntities.cs
// 主要职责：定义角色接口级数据范围覆盖实体，允许对指定角色在某个业务接口上覆盖默认数据范围，
//           实现类似 SimpleAdmin 的接口级数据权限控制。
// ------------------------------------------------------------
using SqlSugar;

namespace LunarXanadu.Core.Entities;

/// <summary>
/// 角色接口级数据范围覆盖（sys_role_api_scope）：同一角色可在特定接口编码（ApiCode）上拥有独立的数据范围，
/// 未配置时沿用角色基础数据范围；合并多角色权限时各角色分别按覆盖后范围取并集。
/// </summary>
[SugarTable("sys_role_api_scope")]
[SugarIndex("ux_sys_role_api_scope_role_api", nameof(TenantId), OrderByType.Asc, nameof(RoleId), OrderByType.Asc, nameof(ApiCode), OrderByType.Asc, true)]
public class SysRoleApiScope : EntityBase
{
    /// <summary>所属角色主键（SysRole.Id）。</summary>
    [SugarColumn(ColumnName = "role_id", IsNullable = false)]
    public long RoleId { get; set; }

    /// <summary>接口编码，如 system:user:list、system:org:list，与实际业务查询传入的数据范围标识一致。</summary>
    [SugarColumn(ColumnName = "api_code", Length = 128, IsNullable = false)]
    public string ApiCode { get; set; } = string.Empty;

    /// <summary>该接口的数据范围：1 全部、2 本机构及下级、3 本机构、4 仅本人、5 自定义机构。</summary>
    [SugarColumn(ColumnName = "data_scope", IsNullable = false)]
    public int DataScope { get; set; } = 1;

    /// <summary>自定义机构 ID 集合 JSON 数组，仅 DataScope=5 时使用，例如 [1,2,3]。</summary>
    [SugarColumn(ColumnName = "org_ids_json", Length = 2000, IsNullable = true)]
    public string? OrgIdsJson { get; set; }
}
