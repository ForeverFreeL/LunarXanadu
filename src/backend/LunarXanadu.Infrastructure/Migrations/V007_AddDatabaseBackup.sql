-- V007 数据库备份记录表
CREATE TABLE IF NOT EXISTS sys_db_backup (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    create_by VARCHAR(64) NOT NULL DEFAULT 'system',
    create_time DATETIME NOT NULL,
    update_by VARCHAR(64) NULL,
    update_time DATETIME NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0,
    file_name VARCHAR(256) NOT NULL,
    file_path VARCHAR(512) NOT NULL,
    size_bytes INTEGER NOT NULL DEFAULT 0,
    remark VARCHAR(256) NULL
);
