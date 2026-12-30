-- V028 角色绑定机构：为 sys_role 增加所属机构 org_id 并回填历史角色所属机构为租户根机构
-- 说明：新增角色/编辑角色时必须绑定当前租户内未删除机构，角色列表与详情通过 org_id 关联机构名称展示；
--       历史角色统一回填到所属租户最早创建的根机构（parent_id=0 且未删除），并纳入 (tenant_id, org_id) 索引便于按机构筛选。
-- 回滚注意：需先确认业务不再依赖角色所属机构字段，再删除 idx_sys_role_org_id 与 org_id 列；历史数据无法自动还原为空值。
ALTER TABLE sys_role ADD COLUMN org_id INTEGER NOT NULL DEFAULT 0;
UPDATE sys_role
SET org_id = COALESCE(
    (
        SELECT o.id
        FROM sys_org o
        WHERE o.parent_id = 0
          AND o.is_deleted = 0
          AND o.tenant_id = sys_role.tenant_id
        ORDER BY o.id
        LIMIT 1
    ),
    (
        SELECT o.id
        FROM sys_org o
        WHERE o.is_deleted = 0
          AND o.tenant_id = sys_role.tenant_id
        ORDER BY o.id
        LIMIT 1
    ),
    0
)
WHERE org_id = 0;
CREATE INDEX IF NOT EXISTS idx_sys_role_org_id ON sys_role (tenant_id, org_id);
