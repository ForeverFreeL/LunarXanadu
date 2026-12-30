-- V024 调度增强与接口级数据范围：支持秒级固定间隔调度、角色按接口覆盖数据范围
ALTER TABLE sys_job ADD COLUMN schedule_type VARCHAR(16) NOT NULL DEFAULT 'cron';
ALTER TABLE sys_job ADD COLUMN interval_seconds INTEGER NULL;

CREATE TABLE IF NOT EXISTS sys_role_api_scope (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    tenant_id INTEGER NOT NULL DEFAULT 1,
    role_id INTEGER NOT NULL,
    api_code VARCHAR(128) NOT NULL,
    data_scope INTEGER NOT NULL,
    org_ids_json VARCHAR(2000) NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_sys_role_api_scope_role_api ON sys_role_api_scope (tenant_id, role_id, api_code);
