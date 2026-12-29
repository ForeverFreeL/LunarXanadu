-- V013 审批流与在线表单
CREATE TABLE IF NOT EXISTS sys_approval_flow (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    tenant_id INTEGER NOT NULL DEFAULT 1,
    name VARCHAR(128) NOT NULL,
    code VARCHAR(64) NOT NULL,
    description VARCHAR(500) NULL,
    nodes_json TEXT NOT NULL,
    status INTEGER NOT NULL DEFAULT 1
);
CREATE INDEX IF NOT EXISTS ix_sys_approval_flow_code ON sys_approval_flow (code);

CREATE TABLE IF NOT EXISTS sys_approval_instance (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    tenant_id INTEGER NOT NULL DEFAULT 1,
    flow_id INTEGER NOT NULL,
    flow_name VARCHAR(128) NOT NULL,
    title VARCHAR(200) NOT NULL,
    content VARCHAR(4000) NULL,
    status INTEGER NOT NULL DEFAULT 0,
    current_node INTEGER NOT NULL DEFAULT 0,
    applicant_id INTEGER NOT NULL,
    applicant_name VARCHAR(64) NOT NULL
);
CREATE INDEX IF NOT EXISTS ix_sys_approval_instance_applicant ON sys_approval_instance (applicant_id, status);

CREATE TABLE IF NOT EXISTS sys_approval_task (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    tenant_id INTEGER NOT NULL DEFAULT 1,
    instance_id INTEGER NOT NULL,
    node_index INTEGER NOT NULL,
    node_name VARCHAR(128) NOT NULL,
    assignee_id INTEGER NOT NULL,
    assignee_name VARCHAR(64) NOT NULL,
    status INTEGER NOT NULL DEFAULT 0,
    mode VARCHAR(16) NOT NULL DEFAULT 'any',
    comment VARCHAR(1000) NULL,
    handle_time DATETIME NULL
);
CREATE INDEX IF NOT EXISTS ix_sys_approval_task_assignee ON sys_approval_task (assignee_id, status);
CREATE INDEX IF NOT EXISTS ix_sys_approval_task_instance ON sys_approval_task (instance_id);

CREATE TABLE IF NOT EXISTS sys_approval_record (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    tenant_id INTEGER NOT NULL DEFAULT 1,
    instance_id INTEGER NOT NULL,
    node_index INTEGER NOT NULL,
    node_name VARCHAR(128) NOT NULL,
    operator_id INTEGER NOT NULL,
    operator_name VARCHAR(64) NOT NULL,
    action VARCHAR(32) NOT NULL,
    comment VARCHAR(1000) NULL,
    action_time DATETIME NOT NULL
);
CREATE INDEX IF NOT EXISTS ix_sys_approval_record_instance ON sys_approval_record (instance_id);

CREATE TABLE IF NOT EXISTS sys_form_def (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    tenant_id INTEGER NOT NULL DEFAULT 1,
    name VARCHAR(128) NOT NULL,
    code VARCHAR(64) NOT NULL,
    description VARCHAR(500) NULL,
    schema_json TEXT NOT NULL,
    status INTEGER NOT NULL DEFAULT 1
);
CREATE INDEX IF NOT EXISTS ix_sys_form_def_code ON sys_form_def (code);

CREATE TABLE IF NOT EXISTS sys_form_data (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    tenant_id INTEGER NOT NULL DEFAULT 1,
    form_id INTEGER NOT NULL,
    form_code VARCHAR(64) NOT NULL,
    data_json TEXT NOT NULL,
    submit_by VARCHAR(64) NOT NULL,
    submit_time DATETIME NOT NULL
);
CREATE INDEX IF NOT EXISTS ix_sys_form_data_form ON sys_form_data (form_id);
