-- V005 领域事件、邮件日志与日志归档表
CREATE TABLE IF NOT EXISTS sys_domain_event (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    event_name VARCHAR(128) NOT NULL,
    payload VARCHAR(4000) NULL,
    status INTEGER NOT NULL DEFAULT 1,
    error VARCHAR(1000) NULL,
    occurred_at DATETIME NOT NULL
);
CREATE INDEX IF NOT EXISTS ix_sys_domain_event_name ON sys_domain_event (event_name);

CREATE TABLE IF NOT EXISTS sys_email_log (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    to_address VARCHAR(256) NOT NULL,
    subject VARCHAR(256) NOT NULL,
    body VARCHAR(4000) NOT NULL,
    is_html INTEGER NOT NULL DEFAULT 0,
    status INTEGER NOT NULL DEFAULT 0,
    error VARCHAR(2000) NULL,
    mode VARCHAR(16) NULL,
    sent_time DATETIME NULL
);

CREATE TABLE IF NOT EXISTS sys_log_archive (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    log_type VARCHAR(32) NOT NULL,
    file_name VARCHAR(256) NOT NULL,
    file_path VARCHAR(512) NOT NULL,
    record_count INTEGER NOT NULL DEFAULT 0,
    min_time DATETIME NULL,
    max_time DATETIME NULL
);
