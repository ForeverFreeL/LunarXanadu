// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Entities/BusinessEntityBase.cs
// 主要职责：定义业务单据实体基类与数据权限标记接口，为表单提交、审批实例、支付订单等业务数据
//           提供统一的创建人 ID、创建人机构快照字段，并复用 EntityBase 的租户隔离与审计字段；
//           不新增集中式单据主表，各业务模块仍保留独立业务表，通过 biz_type/biz_id 做多态关联。
// ------------------------------------------------------------
using SqlSugar;

namespace LunarXanadu.Core.Entities;

/// <summary>
/// 可参与行级数据权限过滤的业务实体接口：承载创建人用户 ID 与创建时机构 ID 快照，
/// 数据权限查询扩展与单条访问校验统一读取这两个字段，避免通过账号字符串关联导致权限判断不稳定。
/// </summary>
public interface IDataScopedEntity
{
    /// <summary>创建该业务记录的用户主键（SysUser.Id），由 SqlSugar AOP 在当前登录上下文自动写入。</summary>
    long CreatorId { get; set; }

    /// <summary>创建该记录时用户所属机构主键快照（SysOrg.Id），用户之后调动机构不改变历史数据归属。</summary>
    long CreatorOrgId { get; set; }
}

/// <summary>
/// 业务单据实体基类：继承 EntityBase 具备租户字段、创建人账号、创建/更新时间与逻辑删除字段，
/// 额外提供创建人用户 ID 与创建人机构快照并实现 IDataScopedEntity，供表单数据、审批实例、支付单等业务单据继承。
/// 各模块的关联关系通过各自表上的 biz_type + biz_id 字段维护，而不是建立统一单据表。
/// </summary>
public abstract class BusinessEntityBase : EntityBase, IDataScopedEntity
{
    /// <summary>
    /// 创建该业务记录的用户主键（SysUser.Id）；由 SqlSugar 数据审计 AOP 在 Insert 时按键自动写入，不信任前端传入值。
    /// </summary>
    [SugarColumn(ColumnName = "creator_id", IsNullable = false)]
    public long CreatorId { get; set; }

    /// <summary>
    /// 创建该记录时用户所属机构主键快照（SysOrg.Id）；由数据审计 AOP 自动写入，历史业务数据隔离依据该快照。
    /// </summary>
    [SugarColumn(ColumnName = "creator_org_id", IsNullable = false)]
    public long CreatorOrgId { get; set; }
}
