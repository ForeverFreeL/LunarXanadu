-- V038 审批流程图形化与租户单据流程配置
-- 说明：为流程定义补充图形拓扑 graph_json 与固定申请变量 variable_defs_json；
-- 为审批任务与流转记录补充图节点标识 node_id，新增图执行令牌表 sys_approval_token 支撑条件网关、并行分支汇聚；
-- 新增租户级单据流程配置表 sys_doc_approval_flow（同一租户、同一单据仅允许一条启用配置），
-- 并将历史在线表单绑定的审批流程迁移为对应租户的单据流程配置，保持原有自动发起能力。
ALTER TABLE sys_approval_flow ADD COLUMN graph_json TEXT NULL;
ALTER TABLE sys_approval_flow ADD COLUMN variable_defs_json TEXT NULL;

ALTER TABLE sys_approval_task ADD COLUMN node_id VARCHAR(64) NULL;
ALTER TABLE sys_approval_record ADD COLUMN node_id VARCHAR(64) NULL;

CREATE TABLE IF NOT EXISTS sys_approval_token (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    tenant_id INTEGER NOT NULL DEFAULT 1,
    instance_id INTEGER NOT NULL,
    node_id VARCHAR(64) NOT NULL,
    from_edge VARCHAR(64) NULL,
    status INTEGER NOT NULL DEFAULT 0,
    node_name VARCHAR(128) NOT NULL DEFAULT ''
);
CREATE INDEX IF NOT EXISTS ix_sys_approval_token_instance ON sys_approval_token (instance_id, status);

CREATE TABLE IF NOT EXISTS sys_doc_approval_flow (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    tenant_id INTEGER NOT NULL DEFAULT 1,
    doc_type VARCHAR(64) NOT NULL,
    doc_key VARCHAR(128) NOT NULL DEFAULT '*',
    doc_name VARCHAR(128) NOT NULL DEFAULT '',
    flow_id INTEGER NOT NULL,
    enabled INTEGER NOT NULL DEFAULT 1,
    menu_id INTEGER NULL,
    condition_json TEXT NULL,
    remark VARCHAR(500) NULL
);
CREATE INDEX IF NOT EXISTS ix_sys_doc_approval_flow_scope ON sys_doc_approval_flow (tenant_id, doc_type, doc_key, enabled);

INSERT INTO sys_doc_approval_flow (create_by, create_time, is_deleted, tenant_id, doc_type, doc_key, doc_name, flow_id, enabled, menu_id, condition_json, remark)
SELECT 'system', CURRENT_TIMESTAMP, 0, f.tenant_id, 'form_data', CAST(f.id AS VARCHAR(64)), f.name, f.approval_flow_id, 1, NULL, NULL, '历史在线表单审批流程迁移'
FROM sys_form_def f
WHERE f.is_deleted = 0
  AND f.approval_flow_id IS NOT NULL
  AND NOT EXISTS (
      SELECT 1 FROM sys_doc_approval_flow d
      WHERE d.tenant_id = f.tenant_id AND d.doc_type = 'form_data' AND d.doc_key = CAST(f.id AS VARCHAR(64)) AND d.is_deleted = 0
  );
