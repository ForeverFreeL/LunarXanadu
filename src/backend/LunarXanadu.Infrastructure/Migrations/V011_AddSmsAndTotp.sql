-- V011 短信日志与用户双因素认证
CREATE TABLE IF NOT EXISTS sys_sms_log (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    tenant_id INTEGER NOT NULL DEFAULT 1,
    phone VARCHAR(32) NOT NULL,
    template_code VARCHAR(64) NULL,
    content VARCHAR(512) NOT NULL,
    provider VARCHAR(32) NOT NULL,
    status INTEGER NOT NULL DEFAULT 0,
    error VARCHAR(1000) NULL,
    sent_time DATETIME NULL
);
CREATE TABLE IF NOT EXISTS sys_user_totp (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    tenant_id INTEGER NOT NULL DEFAULT 1,
    user_id INTEGER NOT NULL,
    secret VARCHAR(128) NOT NULL,
    enabled INTEGER NOT NULL DEFAULT 0
);
CREATE INDEX IF NOT EXISTS ix_sys_user_totp_user_id ON sys_user_totp (user_id);
