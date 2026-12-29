-- V006 邮件模板与 IP 归属地表
CREATE TABLE IF NOT EXISTS sys_email_template (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    code VARCHAR(64) NOT NULL,
    name VARCHAR(128) NOT NULL,
    subject VARCHAR(256) NOT NULL,
    body VARCHAR(4000) NOT NULL,
    is_html INTEGER NOT NULL DEFAULT 0,
    status INTEGER NOT NULL DEFAULT 1,
    remark VARCHAR(256) NULL
);

CREATE TABLE IF NOT EXISTS sys_ip_location (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    cidr VARCHAR(64) NOT NULL,
    start_ip INTEGER NOT NULL,
    end_ip INTEGER NOT NULL,
    location VARCHAR(128) NOT NULL,
    isp VARCHAR(64) NULL,
    status INTEGER NOT NULL DEFAULT 1,
    remark VARCHAR(256) NULL
);
CREATE INDEX IF NOT EXISTS ix_sys_ip_location_range ON sys_ip_location (start_ip, end_ip);
