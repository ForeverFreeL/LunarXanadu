-- V019 数据库视图与外部插件包字段
CREATE TABLE IF NOT EXISTS sys_db_view (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    name VARCHAR(128) NOT NULL,
    code VARCHAR(64) NOT NULL,
    sql_definition TEXT NOT NULL,
    description VARCHAR(500) NULL,
    status INTEGER NOT NULL DEFAULT 1
);
CREATE INDEX IF NOT EXISTS ix_sys_db_view_code ON sys_db_view (code);

ALTER TABLE sys_plugin ADD COLUMN package_path VARCHAR(512) NULL;
ALTER TABLE sys_plugin ADD COLUMN entry_type VARCHAR(256) NULL;
ALTER TABLE sys_plugin ADD COLUMN source VARCHAR(32) NULL;
