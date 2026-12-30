-- V023 自定义任务处理器表：支持在页面配置任务类型模板（基础执行器、参数字段、参数模板）
CREATE TABLE IF NOT EXISTS sys_job_handler (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    tenant_id INTEGER NOT NULL DEFAULT 1,
    code VARCHAR(64) NOT NULL,
    name VARCHAR(64) NOT NULL,
    description VARCHAR(256) NULL,
    category VARCHAR(32) NOT NULL DEFAULT '自定义',
    base_handler VARCHAR(64) NOT NULL,
    payload_template TEXT NULL,
    fields_json TEXT NULL,
    status INTEGER NOT NULL DEFAULT 1,
    sort INTEGER NOT NULL DEFAULT 0,
    remark VARCHAR(256) NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ux_sys_job_handler_code ON sys_job_handler (tenant_id, code);
CREATE INDEX IF NOT EXISTS ix_sys_job_handler_status ON sys_job_handler (status);
