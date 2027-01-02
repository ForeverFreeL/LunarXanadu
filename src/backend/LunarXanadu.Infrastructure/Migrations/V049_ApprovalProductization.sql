-- V049 审批流产品化增强（流程版本发布、分类可见范围、实例控制、评论附件）
-- 说明：为审批流程补充分类、表单类型、当前发布版本号与未发布修改标记；为审批实例补充固定流程版本号；
--       新增流程发布版本快照表 sys_approval_flow_version、流程分类表 sys_approval_category、审批评论表 sys_approval_comment；
--       并为存量未删除流程补齐 v1 发布快照、回填存量实例固定版本号，保证历史流程与在途审批继续可用。
ALTER TABLE sys_approval_flow ADD COLUMN category_id INTEGER NULL;
ALTER TABLE sys_approval_flow ADD COLUMN form_type VARCHAR(32) NOT NULL DEFAULT 'blank';
ALTER TABLE sys_approval_flow ADD COLUMN version_no INTEGER NOT NULL DEFAULT 0;
ALTER TABLE sys_approval_flow ADD COLUMN has_unpublished_changes INTEGER NOT NULL DEFAULT 0;

ALTER TABLE sys_approval_instance ADD COLUMN flow_version_no INTEGER NULL;

CREATE TABLE IF NOT EXISTS sys_approval_flow_version (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    tenant_id INTEGER NOT NULL DEFAULT 1,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    flow_id INTEGER NOT NULL,
    version_no INTEGER NOT NULL,
    name VARCHAR(128) NOT NULL DEFAULT '',
    code VARCHAR(64) NOT NULL DEFAULT '',
    description VARCHAR(500) NULL,
    nodes_json TEXT NOT NULL,
    graph_json TEXT NULL,
    variable_defs_json TEXT NULL,
    change_note VARCHAR(500) NULL,
    publish_by VARCHAR(64) NOT NULL DEFAULT 'system',
    publish_time DATETIME NOT NULL,
    is_current INTEGER NOT NULL DEFAULT 0
);
CREATE INDEX IF NOT EXISTS ix_sys_approval_flow_version_flow ON sys_approval_flow_version (flow_id, version_no);

CREATE TABLE IF NOT EXISTS sys_approval_category (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    tenant_id INTEGER NOT NULL DEFAULT 1,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    name VARCHAR(64) NOT NULL DEFAULT '',
    code VARCHAR(64) NOT NULL DEFAULT '',
    sort_no INTEGER NOT NULL DEFAULT 0,
    status INTEGER NOT NULL DEFAULT 1,
    role_codes_json TEXT NULL,
    remark VARCHAR(500) NULL
);
CREATE INDEX IF NOT EXISTS ix_sys_approval_category_code ON sys_approval_category (code);

CREATE TABLE IF NOT EXISTS sys_approval_comment (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    tenant_id INTEGER NOT NULL DEFAULT 1,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    instance_id INTEGER NOT NULL,
    node_index INTEGER NOT NULL DEFAULT 0,
    node_name VARCHAR(128) NULL,
    user_id INTEGER NOT NULL,
    user_name VARCHAR(64) NOT NULL DEFAULT '',
    content VARCHAR(2000) NOT NULL DEFAULT '',
    attachment_ids_json TEXT NULL
);
CREATE INDEX IF NOT EXISTS ix_sys_approval_comment_instance ON sys_approval_comment (instance_id, create_time);

INSERT INTO sys_approval_flow_version (tenant_id, create_by, create_time, update_by, update_time, is_deleted, flow_id, version_no, name, code, description, nodes_json, graph_json, variable_defs_json, change_note, publish_by, publish_time, is_current)
SELECT f.tenant_id, 'system', CURRENT_TIMESTAMP, NULL, NULL, 0, f.id, 1, f.name, f.code, f.description, f.nodes_json, f.graph_json, f.variable_defs_json, '历史流程发布版本迁移', 'system', CURRENT_TIMESTAMP, 1
FROM sys_approval_flow f
WHERE f.is_deleted = 0
  AND NOT EXISTS (
      SELECT 1 FROM sys_approval_flow_version v
      WHERE v.flow_id = f.id AND v.version_no = 1 AND v.is_deleted = 0
  );

UPDATE sys_approval_flow
SET version_no = 1, has_unpublished_changes = 0
WHERE is_deleted = 0
  AND version_no = 0
  AND EXISTS (
      SELECT 1 FROM sys_approval_flow_version v
      WHERE v.flow_id = sys_approval_flow.id AND v.version_no = 1 AND v.is_deleted = 0
  );

UPDATE sys_approval_instance
SET flow_version_no = 1
WHERE flow_version_no IS NULL
  AND EXISTS (
      SELECT 1 FROM sys_approval_flow_version v
      WHERE v.flow_id = sys_approval_instance.flow_id AND v.version_no = 1 AND v.is_deleted = 0
  );
